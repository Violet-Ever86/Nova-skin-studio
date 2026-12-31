#include "nova_studio.h"
#include "core/layout.hpp"
#include "studio.hpp"
#include "core/motion.hpp"
#ifdef STUDIO_WITH_NOVA_FX
#include <nova_fx.h>
#endif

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
struct ns_effect {
#ifdef STUDIO_WITH_NOVA_FX
    std::unique_ptr<NovaFx, decltype(&nova_fx_free)> spec{nullptr, nova_fx_free};
#ifdef NOVA_FX_FOCUS_VERSION
    NovaFxFocus focus{};
#endif
#endif
};
#ifdef STUDIO_WITH_NOVA_UI
std::string preview_layout(const studio::Project&, int, int, int, bool,
    const ns_preview_component*, uint32_t, ns_measure, void*);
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
    return ns_focus_preview(project, scene, -1, measure, user, out, json);
}

ns_status ns_focus_preview(const ns_project* project, int32_t scene, int32_t selected,
                           ns_measure measure, void* user, ns_display** out, ns_bytes* json) {
    return ns_panel_preview(project, scene, selected, 0, 0, nullptr, 0, measure, user, out, json);
}

ns_status ns_panel_preview(const ns_project* project, int32_t scene, int32_t selected,
                           int32_t alternative, uint32_t enhanced, const ns_preview_component* components,
                           uint32_t count, ns_measure measure, void* user, ns_display** out, ns_bytes* json) {
    if (out) *out = nullptr;
    if (json) *json = {};
    return invoke([&] {
        if (!project || !out || !json || !measure || scene < 0 || scene > 13 || selected < -1 || selected > 4 ||
            alternative < 0 || alternative > 4 || enhanced > 1 || count > 8 || (count && !components))
            throw Error(Code::argument, "Invalid preview request");
#ifdef STUDIO_WITH_NOVA_UI
        *out = new ns_display{preview_layout(project->model, scene, selected, alternative,
                                             enhanced != 0, components, count, measure, user)};
        const auto& result = (*out)->json;
        *json = {reinterpret_cast<const uint8_t*>(result.data()), result.size()};
#else
        (void)user;
        throw Error(Code::unsupported, "Built without nova-ui");
#endif
    });
}

void ns_display_release(ns_display* display) { delete display; }

uint32_t ns_fx_version(void) {
#ifdef STUDIO_WITH_NOVA_FX
    return NOVA_FX_VERSION;
#else
    return 0;
#endif
}

ns_status ns_fx_open(const uint8_t* data, uint64_t size, ns_effect** out, int32_t info[5]) {
    if (out) *out = nullptr;
    return invoke([&] {
        if (!data || !size || !out || !info) throw Error(Code::argument, "Invalid effect data");
#ifdef STUDIO_WITH_NOVA_FX
        if (size > NOVA_FX_MAX_BYTES) throw Error(Code::limit, "Effect exceeds 4 MiB");
        NovaFxInfo meta{};
        auto effect = std::make_unique<ns_effect>();
        effect->spec.reset(nova_fx_open(data, size, &meta));
        if (!effect->spec) throw Error(Code::format, "Invalid NOVAFX 1 header or atlas");
        info[0] = meta.anchor;
        info[1] = meta.frame_count;
        info[2] = meta.png_offset;
        info[3] = meta.png_width;
        info[4] = meta.png_height;
        *out = effect.release();
#else
        throw Error(Code::unsupported, "Built without nova-ui effects");
#endif
    });
}

uint32_t ns_fx_target_version(void) {
#ifdef NOVA_FX_TARGET_VERSION
    return NOVA_FX_TARGET_VERSION;
#else
    return 0;
#endif
}

uint32_t ns_fx_target(const ns_effect* effect) {
#ifdef NOVA_FX_TARGET_VERSION
    return effect ? static_cast<uint32_t>(nova_fx_target(effect->spec.get())) : 0;
#else
    (void)effect;
    return 0;
#endif
}

void ns_fx_release(ns_effect* effect) { delete effect; }

static ns_status sample_effect(const ns_effect* effect, const double panel[4], uint64_t elapsed,
                               uint64_t quiet, uint32_t upward, bool use_layout, double output[8], uint32_t* next_ms) {
#ifndef NOVA_FX_LAYOUT_VERSION
    (void)use_layout;
#endif
    return invoke([&] {
        if (!effect || !panel || !output || !next_ms || upward > 1) throw Error(Code::argument, "Invalid scene");
#ifdef STUDIO_WITH_NOVA_FX
        NovaFxScene scene{};
        scene.panel = {panel[0], panel[1], panel[2], panel[3]};
        scene.elapsed_ms = elapsed;
        scene.quiet_ms = quiet;
        NovaFxFrame frame{};
#ifdef NOVA_FX_LAYOUT_VERSION
        const int ok = use_layout ? nova_fx_sample_layout(effect->spec.get(), &scene, static_cast<int>(upward), &frame)
                                  : nova_fx_sample(effect->spec.get(), &scene, &frame);
#else
        const int ok = nova_fx_sample(effect->spec.get(), &scene, &frame);
#endif
        if (!ok) throw Error(Code::argument, "Invalid panel");
        const auto& a = frame.src;
        const auto& b = frame.dst;
        const double values[] = {a.x, a.y, a.width, a.height, b.x, b.y, b.width, b.height};
        std::copy_n(values, 8, output);
        *next_ms = frame.next_ms;
#else
        (void)elapsed; (void)quiet;
        throw Error(Code::unsupported, "Built without nova-ui effects");
#endif
    });
}

ns_status ns_fx_sample(const ns_effect* effect, const double panel[4], uint64_t elapsed,
                       uint64_t quiet, double output[8], uint32_t* next_ms) {
    return sample_effect(effect, panel, elapsed, quiet, 0, false, output, next_ms);
}

ns_status ns_fx_sample_layout(const ns_effect* effect, const double panel[4], uint64_t elapsed,
                              uint64_t quiet, uint32_t upward, double output[8], uint32_t* next_ms) {
    return sample_effect(effect, panel, elapsed, quiet, upward, true, output, next_ms);
}

uint32_t ns_focus_version(void) {
#ifdef NOVA_FX_FOCUS_VERSION
    return NOVA_FX_FOCUS_VERSION;
#else
    return 0;
#endif
}

ns_status ns_focus_sample(ns_effect* player, const double input[8], uint64_t elapsed,
                          uint32_t reduced, double output[8], uint32_t* next_ms) {
    return invoke([&] {
        if (!player || !input || !output || !next_ms) throw Error(Code::argument, "Invalid focus scene");
#ifdef NOVA_FX_FOCUS_VERSION
        NovaFxScene scene{{input[0], input[1], input[2], input[3]}, elapsed, 0};
        const NovaUIRect box{input[4], input[5], input[6], input[7]};
        NovaFxFrame frame{};
        if (!nova_fx_focus_sample(player->spec.get(), &player->focus, &scene, &box, reduced != 0, &frame))
            throw Error(Code::argument, "Invalid focus decoration");
        const auto& a = frame.src;
        const auto& b = frame.dst;
        const double values[] = {a.x, a.y, a.width, a.height, b.x, b.y, b.width, b.height};
        std::copy_n(values, 8, output);
        *next_ms = frame.next_ms;
#else
        (void)elapsed; (void)reduced;
        throw Error(Code::unsupported, "Built without focus decorations");
#endif
    });
}

ns_status ns_focus_png(const uint8_t* data, uint64_t size, ns_display** owner, ns_bytes* encoded) {
    if (owner) *owner = nullptr;
    if (encoded) *encoded = {};
    return invoke([&] {
        if (!data || !size || !owner || !encoded) throw Error(Code::argument, "Invalid focus PNG");
#ifdef NOVA_FX_FOCUS_VERSION
        if (size > NOVA_FX_MAX_BYTES) throw Error(Code::limit, "Decoration exceeds 4 MiB");
        const auto image = decode_png(Bytes(data, data + size), NOVA_FX_MAX_PIXELS);
        if (image.width > NOVA_FX_MAX_EDGE || image.height > NOVA_FX_MAX_EDGE)
            throw Error(Code::limit, "Decoration exceeds 4096 pixels");
        auto png = encode_png(image);
        std::string header = "NOVAFX 1\nanchor=stamp\ncolumns=1\ndurations=100\nplays=1\n\n";
        if (header.size() + png.size() > NOVA_FX_MAX_BYTES)
            throw Error(Code::limit, "Encoded decoration exceeds 4 MiB");
        header.append(reinterpret_cast<const char*>(png.data()), png.size());
        *owner = new ns_display{std::move(header)};
        const auto& bytes = (*owner)->json;
        *encoded = {reinterpret_cast<const uint8_t*>(bytes.data()), bytes.size()};
#else
        throw Error(Code::unsupported, "Built without focus decorations");
#endif
    });
}

ns_status ns_gif_import(uint32_t w, uint32_t h, int32_t repeats, const uint32_t* descriptors,
                        uint32_t count, ns_decode_patch decode, void* user,
                        ns_display** owner, ns_bytes* encoded) {
    if (owner) *owner = nullptr;
    if (encoded) *encoded = {};
    return invoke([&] {
        if (!owner || !encoded || !descriptors || !count || count > 2048 ||
            !decode || repeats < -1 || repeats > 65535) throw Error(Code::argument, "Invalid GIF");
#ifdef STUDIO_WITH_NOVA_FX
        std::vector<motion::Patch> patches;
        for (uint32_t i = 0; i < count; ++i) {
            const auto* r = descriptors + 6 * i;
            if (r[4] > 65535 || r[5] > 2) throw Error(Code::format, "Invalid GIF control");
            patches.push_back({{r[0], r[1], r[2], r[3]}, uint16_t(r[4]), motion::Disposal(r[5])});
        }
        std::optional<uint16_t> loops;
        if (repeats >= 0) loops = uint16_t(repeats);
        const auto animation = motion::compose(w, h, patches, loops, [&](size_t i) {
            const auto& area = patches[i].area;
            Image im{area.width, area.height, Bytes(rgba_size(area.width, area.height))};
            if (!decode(uint32_t(i), im.rgba.data(), im.rgba.size(), user))
                throw Error(Code::format, "GIF patch decode failed");
            return im;
        }, NOVA_FX_MAX_EDGE, NOVA_FX_MAX_PIXELS);
        const auto& samples = animation.timeline.samples();
        const auto& atlas = samples.size() > 1 ? animation.atlas : animation.first;
        std::string header = "NOVAFX 1\nanchor=right\nwidth=" + std::to_string(std::min(w, 72u)) +
            "\ncolumns=" + std::to_string(atlas.width / w) + "\nplays=" +
            std::to_string(animation.timeline.plays()) + "\ndurations=";
        uint32_t prev = 0;
        for (auto sample : samples) {
            if (prev) header += ',';
            header += std::to_string(sample.end_ms - prev);
            prev = sample.end_ms;
        }
        header += "\n\n";
        const auto png = encode_png(atlas);
        if (header.size() + png.size() > NOVA_FX_MAX_BYTES)
            throw Error(Code::limit, "Encoded effect exceeds 4 MiB");
        header.append(reinterpret_cast<const char*>(png.data()), png.size());
        *owner = new ns_display{std::move(header)};
        const auto& bytes = (*owner)->json;
        *encoded = {reinterpret_cast<const uint8_t*>(bytes.data()), bytes.size()};
#else
        (void)w; (void)h; (void)user;
        throw Error(Code::unsupported, "Built without nova-ui effects");
#endif
    });
}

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
