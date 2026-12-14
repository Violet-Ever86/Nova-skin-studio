#include "studio.hpp"

#include <zip.h>

#include <fstream>
#include <iostream>
#include <iterator>
#include <memory>
#include <random>
#include <utility>

namespace {
namespace fs = std::filesystem;
using namespace studio;

void require(bool ok, const char* message) {
    if (!ok)
        throw std::runtime_error(message);
}

template <class Operation>
void reject(Operation op, Code code, const char* message) {
    try {
        op();
    } catch (const Error& e) {
        if (e.code == code)
            return;
        throw std::runtime_error(std::string(message) + " unexpected error: " + e.what());
    }
    throw std::runtime_error(message);
}

struct Sandbox {
    fs::path path = fs::temp_directory_path() / ("nova-archive-" + std::to_string(std::random_device{}()));
    Sandbox() { require(fs::create_directory(path), "Cannot create test directory"); }
    ~Sandbox() {
        std::error_code ignored;
        fs::remove_all(path, ignored);
    }
};

std::string read_all(const fs::path& path) {
    std::ifstream file(path, std::ios::binary);
    require(file.good(), "Cannot read ZIP fixture");
    return {std::istreambuf_iterator<char>(file), std::istreambuf_iterator<char>()};
}

using Entries = std::vector<std::pair<std::string, std::string>>;
void fixture(const fs::path& path, const Entries& entries, bool link = false) {
    std::unique_ptr<zip_t, decltype(&zip_discard)> zip(
        zip_open(path.u8string().c_str(), ZIP_CREATE | ZIP_TRUNCATE, nullptr), zip_discard);
    require(zip != nullptr, "Cannot create ZIP fixture");
    for (const auto& [name, bytes] : entries) {
        auto* source = zip_source_buffer(zip.get(), bytes.data(), bytes.size(), 0);
        require(source != nullptr, "Cannot create ZIP entry");
        if (zip_file_add(zip.get(), name.c_str(), source, ZIP_FL_ENC_UTF_8) < 0) {
            zip_source_free(source);
            throw std::runtime_error("Cannot add ZIP entry");
        }
    }
    if (link) {
        require(zip_file_set_external_attributes(zip.get(), 0, 0, ZIP_OPSYS_UNIX, 0120777u << 16) == 0,
                "Cannot mark entry as a link");
    }
    require(zip_close(zip.get()) == 0, "Cannot finalize ZIP fixture");
    zip.release();
}

void check_entries(const fs::path& path, const Project& project) {
    const auto json = serialize(project);
    const std::pair<std::string, std::string> header{"project.json", json};
    auto check = [&](Code code, const char* message) {
        reject([&] { open_project(path); }, code, message);
    };
    fixture(path, {header, {"assets/../extra", "x"}});
    check(Code::format, "Path traversal accepted");
    fixture(path, {header, {"thumbnail.png", "x"}});
    check(Code::format, "Extra file accepted");
    fixture(path, {header}, true);
    check(Code::format, "Symbolic link accepted");
    fixture(path, {{"project.json", std::string(max_json_bytes + 1, ' ')}});
    check(Code::limit, "Oversized JSON accepted");
    Entries many{header};
    for (std::size_t i = 0; i <= max_assets; ++i) {
        const auto suffix = std::to_string(i);
        many.emplace_back("assets/" + std::string(64 - suffix.size(), '0') + suffix, "x");
    }
    fixture(path, many);
    check(Code::limit, "Too many entries accepted");

    // libzip won't add a duplicate. Rename a same-length entry in both headers.
    fixture(path, {header, {"project.jsox", json}});
    auto data = read_all(path);
    for (int i = 0; i < 2; ++i) {
        const auto pos = data.find("project.jsox");
        require(pos != std::string::npos, "Missing name in ZIP fixture");
        data.replace(pos, 12, "project.json");
    }
    std::ofstream(path, std::ios::binary).write(data.data(), static_cast<std::streamsize>(data.size()));
    check(Code::format, "Duplicate project.json accepted");

    Project with_image = project;
    const auto png = encode_png({1, 1, {0, 0, 0, 255}});
    const auto digest = sha256(png);
    with_image.assets.emplace(digest, png);
    Layer layer;
    layer.id = "lamp";
    layer.asset = digest;
    with_image.layers.push_back(layer);
    const auto with_ref = serialize(with_image);
    fixture(path, {{"project.json", with_ref}});
    check(Code::integrity, "Missing referenced asset accepted");
    const auto other = encode_png({1, 1, {255, 255, 255, 255}});
    fixture(path, {{"project.json", with_ref}, {"assets/" + digest, std::string(other.begin(), other.end())}});
    check(Code::integrity, "Changed asset accepted");
}

void check_replacement(const fs::path& path, Project project) {
    save_project(path, project);
    const auto initial = read_all(path);
    auto invalid = project;
    invalid.id.clear();
    reject([&] { save_project(path, invalid); }, Code::format, "Invalid draft saved");
    require(read_all(path) == initial, "Invalid draft disturbed the previous file");

    ++project.revision;
    save_project(path, project);
    require(open_project(path).revision == project.revision, "Valid replacement was not published");

    auto newer = serialize(project);
    const auto key = newer.find("\"schemaVersion\"");
    require(key != std::string::npos, "No schemaVersion in serialized project");
    newer.replace(newer.find('1', key), 1, "999");
    fixture(path, {{"project.json", newer}});
    const auto before = read_all(path);
    reject([&] { save_project(path, project); }, Code::unsupported, "Newer project overwritten");
    require(read_all(path) == before, "Failed save changed a newer project");
    const auto directory = path.parent_path() / "folder";
    require(fs::create_directory(directory), "Cannot create directory fixture");
    reject([&] { save_project(directory, project); }, Code::io, "Replaced a directory");
    require(fs::is_directory(directory) && fs::remove(directory), "Destination directory changed");
    reject([&] { save_project(path / "missing.novaskinproj", project); }, Code::io,
           "Saved into a path that is not a directory");
    require(read_all(path) == before, "I/O failure disturbed an existing file");
    fs::resize_file(path, 8);
    const auto damaged = read_all(path);
    reject([&] { save_project(path, project); }, Code::format, "Truncated archive overwritten");
    require(read_all(path) == damaged, "Failed save changed a damaged project");
    require(std::distance(fs::directory_iterator(path.parent_path()), fs::directory_iterator{}) == 1,
            "Temporary files left behind");
}
} // namespace

int main() try {
    Sandbox sandbox;
    Project project;
    project.id = "project-1";
    project.title = "Test";
    const auto path = sandbox.path / fs::u8path(u8"方格灯.novaskinproj");
    check_entries(path, project);
    fs::remove(path);
    check_replacement(path, project);
    return 0;
} catch (const std::exception& e) {
    std::cerr << e.what() << '\n';
    return 1;
}
