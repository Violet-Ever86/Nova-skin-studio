#include "studio.hpp"

#include <zip.h>

#include <fstream>
#include <iostream>
#include <iterator>
#include <memory>
#include <random>
#include <vector>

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

void check_plugin(const fs::path& path, const Project& project) {
    const auto files = export_files(project, false);
    write_plugin(path, project, false);
    std::unique_ptr<zip_t, decltype(&zip_discard)> zip(
        zip_open(path.u8string().c_str(), ZIP_RDONLY | ZIP_CHECKCONS, nullptr), zip_discard);
    require(zip && zip_get_num_entries(zip.get(), 0) == static_cast<zip_int64_t>(files.size()),
            "Unexpected plugin file set");
    require(zip_name_locate(zip.get(), "manifest.yaml", 0) >= 0 &&
            zip_name_locate(zip.get(), "theme.yaml", 0) >= 0 &&
            zip_name_locate(zip.get(), "project.json", 0) < 0, "Expected a standalone theme");
    for (const auto& [name, bytes] : files) {
        std::unique_ptr<zip_file_t, decltype(&zip_fclose)> file(
            zip_fopen(zip.get(), name.c_str(), 0), zip_fclose);
        Bytes data(bytes.size() + 1);
        require(file && zip_fread(file.get(), data.data(), data.size()) == static_cast<zip_int64_t>(bytes.size()),
                "Unexpected plugin entry length");
        data.resize(bytes.size());
        require(data == bytes, "Plugin content changed");
    }
}

void check_destination(const fs::path& path, const Project& project) {
    const auto before = read_all(path);
    auto changed = project;
    changed.title = "Edited";
    reject([&] { write_plugin(path, changed, false); }, Code::io, "Replaced an existing plugin");
    require(read_all(path) == before, "Failed export disturbed an existing plugin");
    reject([&] { write_plugin(path / "missing.novaplugin", project, false); }, Code::io,
           "Wrote into a path that is not a directory");
    auto invalid = path;
    invalid.replace_extension(".zip");
    reject([&] { write_plugin(invalid, project, false); }, Code::argument, "Accepted a non-plugin path");
    require(std::distance(fs::directory_iterator(path.parent_path()), fs::directory_iterator{}) == 1,
            "Temporary files left behind");
}
} // namespace

int main() try {
    Sandbox sandbox;
    Project project;
    project.id = "grid-lamp";
    project.title = "Test";
    const auto path = sandbox.path / fs::u8path(u8"方格灯.novaplugin");
    check_plugin(path, project);
    check_destination(path, project);
    return 0;
} catch (const std::exception& e) {
    std::cerr << e.what() << '\n';
    return 1;
}
