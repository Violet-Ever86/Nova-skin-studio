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

namespace studio {
namespace {

namespace fs = std::filesystem;
using Archive = std::unique_ptr<zip_t, decltype(&zip_discard)>;
using EntryFile = std::unique_ptr<zip_file_t, decltype(&zip_fclose)>;

Bytes read_entry(zip_t* zip, zip_uint64_t index, std::size_t size) {
    EntryFile file(zip_fopen_index(zip, index, 0), zip_fclose);
    if (!file)
        throw Error(Code::format, "Cannot open plugin entry");
    Bytes bytes(size);
    std::size_t offset = 0;
    while (offset < size) {
        const auto chunk = std::min<std::size_t>(size - offset, 64 * 1024);
        const auto n = zip_fread(file.get(), bytes.data() + offset, chunk);
        if (n <= 0)
            throw Error(Code::integrity, "Incomplete or corrupt plugin entry");
        offset += static_cast<std::size_t>(n);
    }
    // Require EOF (including the CRC check) at exactly the preflighted size.
    std::uint8_t extra;
    if (zip_fread(file.get(), &extra, 1) != 0 || zip_fclose(file.release()) != 0)
        throw Error(Code::integrity, "Project entry size or checksum mismatch");
    return bytes;
}

void add_entry(zip_t* zip, const char* name, const void* data, std::size_t size) {
    // The caller keeps the exported file buffers alive through zip_close.
    auto* source = zip_source_buffer(zip, data, size, 0);
    if (!source)
        throw Error(Code::io, "Cannot prepare plugin entry");
    const auto index = zip_file_add(zip, name, source, ZIP_FL_ENC_UTF_8);
    if (index < 0) {
        zip_source_free(source);
        throw Error(Code::io, "Cannot add plugin entry");
    }
    if (zip_set_file_compression(zip, static_cast<zip_uint64_t>(index), ZIP_CM_DEFLATE, 0) != 0)
        throw Error(Code::io, "Cannot set plugin compression");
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

// Verify every packaged file against its original bytes before publishing.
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
        add_entry(zip.get(), name.c_str(), bytes.data(), bytes.size());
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
