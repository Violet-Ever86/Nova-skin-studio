#include "studio.hpp"

#include <zip.h>
#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#endif

#include <algorithm>
#include <memory>
#include <random>
#include <set>
#include <utility>

namespace studio {
namespace {

namespace fs = std::filesystem;
using Archive = std::unique_ptr<zip_t, decltype(&zip_discard)>;
using EntryFile = std::unique_ptr<zip_file_t, decltype(&zip_fclose)>;
constexpr auto max_archive_bytes = max_total_bytes + max_json_bytes + (1 << 20);
constexpr std::string_view asset_prefix = "assets/";
constexpr char manifest[] = "project.json";

struct Entry {
    std::string name;
    std::size_t size;
};

// Only regular files are part of an editable project. No entry is extracted.
void check_attributes(zip_t* zip, zip_uint64_t index) {
    zip_uint8_t system = 0;
    zip_uint32_t attrs = 0;
    if (zip_file_get_external_attributes(zip, index, 0, &system, &attrs) != 0)
        throw Error(Code::format, "Unreadable ZIP attributes");
    const auto unix_type = (attrs >> 16) & 0170000u;
    constexpr auto directory_or_reparse = 0x10u | 0x400u;
    if ((system == ZIP_OPSYS_UNIX && unix_type != 0 && unix_type != 0100000u) ||
        (attrs & directory_or_reparse) != 0)
        throw Error(Code::format, "Project entries must be regular files");
}

std::vector<Entry> inspect(zip_t* zip) {
    const auto count = zip_get_num_entries(zip, 0);
    if (count <= 0)
        throw Error(Code::format, "Missing project.json");
    if (count > static_cast<zip_int64_t>(max_assets + 1))
        throw Error(Code::limit, "Too many project entries");

    std::vector<Entry> entries;
    std::set<std::string> names;
    std::size_t remaining = max_total_bytes;
    for (zip_uint64_t i = 0; i < static_cast<zip_uint64_t>(count); ++i) {
        zip_stat_t stat{};
        constexpr auto required = ZIP_STAT_NAME | ZIP_STAT_SIZE | ZIP_STAT_COMP_METHOD |
                                  ZIP_STAT_ENCRYPTION_METHOD;
        if (zip_stat_index(zip, i, ZIP_FL_ENC_RAW, &stat) != 0 || (stat.valid & required) != required)
            throw Error(Code::format, "Incomplete ZIP entry metadata");
        if (stat.encryption_method != ZIP_EM_NONE ||
            (stat.comp_method != ZIP_CM_STORE && stat.comp_method != ZIP_CM_DEFLATE))
            throw Error(Code::unsupported, "Unsupported ZIP encryption or compression");
        check_attributes(zip, i);
        std::string_view name(stat.name);
        const bool json = name == manifest;
        if (!json && (name.substr(0, asset_prefix.size()) != asset_prefix ||
                      !is_digest(name.substr(asset_prefix.size()))))
            throw Error(Code::format, "Unexpected project entry path");
        if (!names.emplace(name).second)
            throw Error(Code::format, "Duplicate project entry");
        if (!stat.size)
            throw Error(Code::format, "Empty project entry");
        if (stat.size > (json ? max_json_bytes : std::min(remaining, max_asset_bytes)))
            throw Error(Code::limit, "Project entry exceeds the byte budget");
        const auto size = static_cast<std::size_t>(stat.size);
        if (!json)
            remaining -= size;
        entries.push_back({std::string(name), size});
    }
    if (!names.count(manifest))
        throw Error(Code::format, "Missing project.json");
    return entries;
}

Bytes read_entry(zip_t* zip, zip_uint64_t index, std::size_t size) {
    EntryFile file(zip_fopen_index(zip, index, 0), zip_fclose);
    if (!file)
        throw Error(Code::format, "Cannot open project entry");
    Bytes bytes(size);
    std::size_t offset = 0;
    while (offset < size) {
        const auto chunk = std::min<std::size_t>(size - offset, 64 * 1024);
        const auto n = zip_fread(file.get(), bytes.data() + offset, chunk);
        if (n <= 0)
            throw Error(Code::integrity, "Incomplete or corrupt project entry");
        offset += static_cast<std::size_t>(n);
    }
    // Require EOF (including the CRC check) at exactly the preflighted size.
    std::uint8_t extra;
    if (zip_fread(file.get(), &extra, 1) != 0 || zip_fclose(file.release()) != 0)
        throw Error(Code::integrity, "Project entry size or checksum mismatch");
    return bytes;
}

void add_entry(zip_t* zip, const char* name, const void* data, std::size_t size, zip_int32_t method) {
    // The caller keeps the JSON string and asset buffers alive through zip_close.
    auto* source = zip_source_buffer(zip, data, size, 0);
    if (!source)
        throw Error(Code::io, "Cannot prepare project entry");
    const auto index = zip_file_add(zip, name, source, ZIP_FL_ENC_UTF_8);
    if (index < 0) {
        zip_source_free(source);
        throw Error(Code::io, "Cannot add project entry");
    }
    if (zip_set_file_compression(zip, static_cast<zip_uint64_t>(index), method, 0) != 0)
        throw Error(Code::io, "Cannot set project compression");
}

struct TemporaryFile {
    fs::path path;
    ~TemporaryFile() {
        if (!path.empty()) {
            std::error_code ignored;
            fs::remove(path, ignored);
        }
    }
};

} // namespace

Project open_project(const fs::path& path) {
    std::error_code ec;
    const auto size = fs::file_size(path, ec);
    if (ec)
        throw Error(Code::io, "Cannot inspect project file");
    if (size > max_archive_bytes)
        throw Error(Code::limit, "Project archive exceeds the byte budget");
    int error = 0;
    Archive zip(zip_open(path.u8string().c_str(), ZIP_RDONLY | ZIP_CHECKCONS, &error), zip_discard);
    if (!zip)
        throw Error(error == ZIP_ER_OPEN || error == ZIP_ER_READ ? Code::io : Code::format,
                    "Cannot open project archive");

    const auto entries = inspect(zip.get());
    Assets assets;
    std::string json;
    for (std::size_t i = 0; i < entries.size(); ++i) {
        const auto& entry = entries[i];
        auto bytes = read_entry(zip.get(), i, entry.size);
        if (entry.name == manifest)
            json.assign(reinterpret_cast<const char*>(bytes.data()), bytes.size());
        else
            assets.emplace(entry.name.substr(asset_prefix.size()), std::move(bytes));
    }
    return deserialize(json, std::move(assets));
}

void save_project(const fs::path& path, const Project& project) {
    if (!path.has_filename())
        throw Error(Code::argument, "Missing project filename");
    const auto json = serialize(project);
    std::random_device random;
    auto sibling = path.parent_path() / (".novaskin-" + std::to_string(random()) + "-" +
                                        std::to_string(random()) + ".tmp");
    Archive zip(zip_open(sibling.u8string().c_str(), ZIP_CREATE | ZIP_EXCL, nullptr), zip_discard);
    if (!zip)
        throw Error(Code::io, "Cannot create temporary project");
    add_entry(zip.get(), manifest, json.data(), json.size(), ZIP_CM_DEFLATE);
    for (const auto& [digest, bytes] : project.assets) {
        const auto name = "assets/" + digest;
        add_entry(zip.get(), name.c_str(), bytes.data(), bytes.size(), ZIP_CM_STORE);
    }
    if (zip_close(zip.get()) != 0)
        throw Error(Code::io, "Cannot finish writing project");
    zip.release(); // zip_close frees the archive on success only.
    TemporaryFile temp{std::move(sibling)};
    {
        const auto verified = open_project(temp.path);
        if (verified.assets != project.assets || encode_validated(verified) != json)
            throw Error(Code::integrity, "Project failed round-trip verification");
    }

    // Even Save As must not overwrite a project from a newer editor.
    std::error_code ec;
    const auto status = fs::symlink_status(path, ec);
    if (status.type() != fs::file_type::not_found) {
        if (ec || !fs::is_regular_file(status))
            throw Error(Code::io, "Cannot replace project destination");
        open_project(path);
    }
    fs::rename(temp.path, path, ec);
    if (ec)
        throw Error(Code::io, "Cannot replace saved project");
    temp.path.clear();
}

// Exported packages never contain editable project entries. Read back the
// complete, exact file set including the generated manifest before publishing.
void write_plugin(const fs::path& path, const Project& project, bool images, bool publish) {
    if (path.extension() != ".novaplugin" || !path.has_stem())
        throw Error(Code::argument, "Expected a .novaplugin destination");
    const auto files = export_files(project, images, publish);
    std::random_device random;
    const auto sibling = path.parent_path() / (".studio-export-" + std::to_string(random()) + "-" +
                                               std::to_string(random()) + ".tmp");
    Archive zip(zip_open(sibling.u8string().c_str(), ZIP_CREATE | ZIP_EXCL, nullptr), zip_discard);
    if (!zip) throw Error(Code::io, "Cannot create temporary plugin");
    for (const auto& [name, bytes] : files)
        add_entry(zip.get(), name.c_str(), bytes.data(), bytes.size(), ZIP_CM_DEFLATE);
    if (zip_close(zip.get()) != 0) throw Error(Code::io, "Cannot finish writing plugin");
    zip.release();
    TemporaryFile temp{sibling};
    constexpr auto budget = 12u << 20;
    if (fs::file_size(sibling) > budget) throw Error(Code::limit, "Plugin exceeds 12 MiB");
    Archive check(zip_open(sibling.u8string().c_str(), ZIP_RDONLY | ZIP_CHECKCONS, nullptr), zip_discard);
    if (!check || zip_get_num_entries(check.get(), 0) != static_cast<zip_int64_t>(files.size()))
        throw Error(Code::integrity, "Unexpected plugin entry count");
    for (const auto& [name, bytes] : files) {
        zip_stat_t stat{};
        if (zip_stat(check.get(), name.c_str(), 0, &stat) != 0 || stat.size != bytes.size() ||
            read_entry(check.get(), stat.index, bytes.size()) != bytes)
            throw Error(Code::integrity, "Plugin content failed verification");
    }
    check.reset();
    // Publish the verified file in the same directory without ever exposing
    // a partially copied archive or replacing an existing destination.
#ifdef _WIN32
    const bool published = MoveFileW(sibling.c_str(), path.c_str()) != 0;
    if (published) temp.path.clear();
#else
    std::error_code ec;
    fs::create_hard_link(sibling, path, ec);
    const bool published = !ec;
#endif
    if (!published)
        throw Error(Code::io, "Cannot write plugin. Choose a new filename in a writable folder.");
}

} // namespace studio
