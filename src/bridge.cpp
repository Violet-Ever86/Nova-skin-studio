#include "nova_studio.h"
#include "core/layout.hpp"
#include "studio.hpp"

#include <algorithm>
#include <cstring>
#include <utility>

struct ns_project {
    studio::Project model;
    std::string json;

    explicit ns_project(studio::Project project)
        : model(std::move(project)), json(studio::encode_validated(model)) {}
};

struct ns_display { std::string json; };
#ifdef STUDIO_WITH_NOVA_UI
std::string preview_layout(const studio::Project&, int, ns_measure, void*);
#endif

struct ns_image {
    studio::Image pixels;
};

namespace {
using namespace studio;

// Reporting a failed allocation must itself be allocation-free.
thread_local char diagnostic[512];

ns_status failure(ns_status code, const char* message) noexcept {
    if (std::strlen(message) >= sizeof diagnostic) message = "Studio error (diagnostic too long)";
    std::memcpy(diagnostic, message, std::strlen(message) + 1);
    return code;
}

template<class F>
ns_status invoke(F fn) noexcept {
    diagnostic[0] = 0;
    try {
        fn();
        return NS_OK;
    } catch (const Error& e) {
        switch (e.code) {
            case Code::argument: return failure(NS_ARGUMENT, e.what());
            case Code::format: return failure(NS_FORMAT, e.what());
            case Code::limit: return failure(NS_LIMIT, e.what());
            case Code::io: return failure(NS_IO, e.what());
            case Code::unsupported: return failure(NS_UNSUPPORTED, e.what());
            case Code::integrity: return failure(NS_INTEGRITY, e.what());
            default: return failure(NS_INTERNAL, e.what());
        }
    } catch (const std::bad_alloc&) {
        return failure(NS_LIMIT, "Insufficient memory");
    } catch (const std::filesystem::filesystem_error&) {
        return failure(NS_IO, "File operation failed");
    } catch (...) {
        return failure(NS_INTERNAL, "Unexpected studio error");
    }
}

template<class Input, class Output>
ns_status plan(const double* input, double* output, Output (*compute)(const Input&)) {
    Output result{};
    const auto status = invoke([&] {
        if (!input || !output) throw Error(Code::argument, "Expected layout input and output");
        Input values;
        std::copy_n(input, values.size(), values.begin());
        result = compute(values);
    });
    if (output) std::copy(result.begin(), result.end(), output);
    return status;
}

Image pixels_of(const uint8_t* data, uint64_t size) {
    if (!data || !size) throw Error(Code::argument, "Expected PNG bytes");
    if (size > max_asset_bytes) throw Error(Code::limit, "Asset too large");
    return decode_png(Bytes(data, data + size));
}

Rect region_of(const uint32_t* region) {
    if (!region) throw Error(Code::argument, "Expected sample region");
    return {region[0], region[1], region[2], region[3]};
}

Sampling sampling_of(int32_t side, int32_t radius, uint32_t mirror) {
    if (side < 0 || side > 7 || radius < 0 || mirror > 1)
        throw Error(Code::argument, "Invalid sample side, radius or mirror flag");
    return {side, radius, mirror != 0};
}

// A POSIX path can contain arbitrary bytes. Apply the same UTF-8 rules on every host.
bool valid_path(std::string_view s) {
    while (!s.empty()) {
        const auto c = static_cast<unsigned char>(s.front());
        s.remove_prefix(1);
        if (!c) return false;
        if (c < 0x80) continue;
        if (c < 0xc2 || c > 0xf4) return false;
        const unsigned count = c < 0xe0 ? 1 : c < 0xf0 ? 2 : 3;
        if (s.size() < count) return false;
        const auto next = static_cast<unsigned char>(s.front());
        if ((c == 0xe0 && next < 0xa0) || (c == 0xed && next >= 0xa0) ||
            (c == 0xf0 && next < 0x90) || (c == 0xf4 && next >= 0x90)) return false;
        for (unsigned i = 0; i < count; ++i)
            if ((s[i] & 0xc0) != 0x80) return false;
        s.remove_prefix(count);
    }
    return true;
}

std::filesystem::path path_of(const char* path, uint64_t size) {
    if (!path || !size) throw Error(Code::argument, "Path required");
    if (size > 128 * 1024) throw Error(Code::limit, "Path too long");
    const std::string_view view(path, static_cast<std::size_t>(size));
    if (!valid_path(view)) throw Error(Code::argument, "Invalid UTF-8 path");
    return std::filesystem::u8path(view.begin(), view.end());
}
} // namespace

extern "C" {
uint32_t ns_abi_version(void) { return NS_ABI_VERSION; }

const char* ns_last_error(uint64_t* size) {
    if (size) *size = std::strlen(diagnostic);
    return diagnostic;
}

ns_status ns_sha256(const uint8_t* data, uint64_t size, char out[NS_SHA256_LENGTH]) {
    return invoke([&] {
        if (!out || (!data && size)) throw Error(Code::argument, "Expected data and digest output");
        if (size > max_asset_bytes) throw Error(Code::limit, "Asset too large");
        const auto digest = sha256(data, static_cast<std::size_t>(size));
        std::memcpy(out, digest.data(), NS_SHA256_LENGTH);
    });
}

ns_status ns_create(const char* json, uint64_t size, const ns_bytes* assets,
                    uint32_t count, ns_project** out) {
    if (out) *out = nullptr;
    return invoke([&] {
        if (!out || !json || !size || (!assets && count))
            throw Error(Code::argument, "Expected project JSON, assets and output handle");
        if (size > max_json_bytes || count > max_assets)
            throw Error(Code::limit, "Project input too large");
        Assets originals;
        uint64_t remaining = max_total_bytes;
        for (uint32_t i = 0; i < count; ++i) {
            const auto& a = assets[i];
            if (!a.data || !a.size) throw Error(Code::argument, "Empty asset");
            if (a.size > max_asset_bytes || a.size > remaining)
                throw Error(Code::limit, "Asset budget exceeded");
            remaining -= a.size;
            Bytes bytes(a.data, a.data + a.size);
            auto digest = sha256(bytes);
            originals.try_emplace(std::move(digest), std::move(bytes));
        }
        const std::string_view document(json, static_cast<std::size_t>(size));
        *out = new ns_project(deserialize(document, std::move(originals)));
    });
}

ns_status ns_export(const ns_project* project, const char* path, uint64_t size, uint32_t images) {
    return invoke([&] {
        if (!project || images > 2) throw Error(Code::argument, "Expected project and export mode");
        write_plugin(path_of(path, size), project->model, images != 0, images == 2);
    });
}

void ns_release(ns_project* project) { delete project; }

ns_status ns_json(const ns_project* project, ns_bytes* out) {
    if (out) *out = {};
    return invoke([&] {
        if (!project || !out) throw Error(Code::argument, "Expected project and output view");
        *out = {reinterpret_cast<const uint8_t*>(project->json.data()), project->json.size()};
    });
}

ns_status ns_asset(const ns_project* project, const char* digest, uint64_t size, ns_bytes* out) {
    if (out) *out = {};
    return invoke([&] {
        if (!project || !out || !digest || size != NS_SHA256_LENGTH)
            throw Error(Code::argument, "Expected project, SHA-256 and output view");
        const std::string key(digest, NS_SHA256_LENGTH);
        if (!is_digest(key)) throw Error(Code::argument, "Invalid SHA-256");
        const auto it = project->model.assets.find(key);
        if (it == project->model.assets.end()) throw Error(Code::argument, "Unknown asset");
        *out = {it->second.data(), it->second.size()};
    });
}
ns_status ns_pixels(const uint8_t* data, uint64_t size, const uint32_t corner[4], ns_image** out) {
    if (out) *out = nullptr;
    return invoke([&] {
        if (!out) throw Error(Code::argument, "Expected image output handle");
        auto image = pixels_of(data, size);
        if (corner) image = mirror_corner(image, region_of(corner));
        *out = new ns_image{std::move(image)};
    });
}

ns_status ns_sample_size(const uint32_t region[4], int32_t side, int32_t radius,
                         uint32_t mirror, uint32_t output[4]) {
    FrameSize result{};
    const auto status = invoke([&] {
        if (!output) throw Error(Code::argument, "Expected frame dimensions");
        result = frame_size(region_of(region), sampling_of(side, radius, mirror));
    });
    if (output) {
        output[0] = result.width;
        output[1] = result.height;
        output[2] = result.dx;
        output[3] = result.dy;
    }
    return status;
}

ns_status ns_sample(const uint8_t* data, uint64_t size, const uint32_t region[4],
                    int32_t side, int32_t radius, uint32_t mirror, ns_image** out) {
    if (out) *out = nullptr;
    return invoke([&] {
        if (!out) throw Error(Code::argument, "Expected image output handle");
        const auto rect = region_of(region);
        const auto sampling = sampling_of(side, radius, mirror);
        *out = new ns_image{sample_frame(pixels_of(data, size), rect, sampling)};
    });
}

ns_status ns_image_view(const ns_image* image, uint32_t* width, uint32_t* height, ns_bytes* rgba) {
    if (width) *width = 0;
    if (height) *height = 0;
    if (rgba) *rgba = {};
    return invoke([&] {
        if (!image || !width || !height || !rgba)
            throw Error(Code::argument, "Expected image, dimensions and RGBA view");
        const auto& pixels = image->pixels;
        *width = pixels.width;
        *height = pixels.height;
        *rgba = {pixels.rgba.data(), pixels.rgba.size()};
    });
}

void ns_image_release(ns_image* image) { delete image; }

ns_status ns_preview(const ns_project* project, int32_t scene, ns_measure measure,
                     void* user, ns_display** out, ns_bytes* json) {
    if (out) *out = nullptr;
    if (json) *json = {};
    return invoke([&] {
        if (!project || !out || !json || !measure || scene < 0 || scene > 8)
            throw Error(Code::argument, "Invalid preview request");
#ifdef STUDIO_WITH_NOVA_UI
        *out = new ns_display{preview_layout(project->model, scene, measure, user)};
        const auto& result = (*out)->json;
        *json = {reinterpret_cast<const uint8_t*>(result.data()), result.size()};
#else
        (void)user;
        throw Error(Code::unsupported, "Built without nova-ui");
#endif
    });
}

void ns_display_release(ns_display* display) { delete display; }

ns_status ns_decoration_plan(const double input[14], double output[6]) {
    return plan(input, output, decoration_plan);
}

ns_status ns_frame_plan(const double input[14], double output[8]) {
    return plan(input, output, frame_plan);
}

ns_status ns_layer_plan(const double input[12], double output[4]) {
    return plan(input, output, layer_plan);
}
} // extern "C"
