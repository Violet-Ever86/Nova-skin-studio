#include "studio.hpp"
#include "core/layout.hpp"
#include "formats/preview.hpp"

#include <algorithm>
#include <charconv>
#include <cmath>
#include <iterator>
#include <utility>

namespace studio {
namespace {

// This is the Windows v1 target. The project format has its own, larger limits.
constexpr std::size_t image_budget = 8u << 20;
constexpr std::size_t pixel_budget = 4u << 20;
constexpr std::string_view colors[] = {
    "blue", "purple", "orange", "green", "chip_text", "focus", "focus_text",
    "alt_fill", "alt_hover", "card", "text", "dim", "share", "branch"
};

void limit(bool ok, const std::string& message) {
    if (!ok) throw Error(Code::limit, message);
}

// serialize() has verified UTF-8. Nova's manifest parser strips matching
// delimiters without unescaping, whereas nova-ui unescapes quoted strings.
// Choose a spelling that both interpret identically, or reject the field.
std::string scalar(const std::string& s, const std::string& field) {
    if (s.find_first_not_of(' ') == std::string::npos)
        throw Error(Code::format, field + " cannot be blank");
    for (std::size_t i = 0; i < s.size();) {
        auto c = static_cast<unsigned char>(s[i++]);
        unsigned cp = c;
        if (c >= 0xc0) {
            cp &= c < 0xe0 ? 31u : c < 0xf0 ? 15u : 7u;
            while (i < s.size() && (s[i] & 0xc0) == 0x80)
                cp = (cp << 6) | (s[i++] & 63);
        }
        if (cp < 32 || (cp >= 127 && cp <= 160) || cp == 0x1680 ||
            (cp >= 0x2000 && cp <= 0x200a) || cp == 0x2028 || cp == 0x2029 ||
            cp == 0x202f || cp == 0x205f || cp == 0x3000)
            throw Error(Code::unsupported, field + " contains a control or non-ASCII space");
    }
    if (s.find_first_of("\"\\") == std::string::npos) return '"' + s + '"';
    if (s.find('\'') == std::string::npos) return '\'' + s + '\'';
    throw Error(Code::unsupported, field + " cannot be quoted losslessly for Nova");
}

// Only an explicitly shared source reaches the exporter. Avoid copying a local
// file path or an account-bearing URL into a public plugin by mistake.
std::string source_field(const std::string& s) {
    if (s.empty()) return {};
    auto lower = s;
    for (auto& c : lower)
        if (c >= 'A' && c <= 'Z') c = static_cast<char>(c - 'A' + 'a');
    const auto url = lower.find("https://") == 0 || lower.find("http://") == 0;
    bool safe = s.find('\\') == std::string::npos && lower.find("file:") == std::string::npos;
    if (url) {
        const auto start = s.find("://") + 3;
        const auto host = s.substr(start, s.find_first_of("/?#", start) - start);
        safe = safe && !host.empty() && host.find('@') == std::string::npos && s.find(' ') == std::string::npos;
    } else {
        safe = safe && s.find('/') == std::string::npos;
        if (s.size() > 1 && lower[0] >= 'a' && lower[0] <= 'z' && s[1] == ':') safe = false;
    }
    if (!safe) throw Error(Code::unsupported, "Use a source credit or public HTTP(S) link without local paths");
    return "source: " + scalar(s, "source") + "\n";
}

std::string theme(const Project& p, const std::string& title, const std::string& author) {
    // Outside these intervals nova-ui silently clamps shape values on load.
    limit(p.edge >= 2 && p.edge <= 30, "Theme edge must be 2 to 30");
    limit(p.chip_padding >= 2 && p.chip_padding <= 24, "Theme chip padding must be 2 to 24");
    auto text = "version: 1\nname: " + title + "\nauthor: " + author + "\nappearance: " + p.appearance;
    if (p.font) {
        auto family = [](const std::string& name) {
            return name.empty() ? std::string("\"\"") : scalar(name, "Font family");
        };
        char size[32];
        auto end = std::to_chars(size, size + sizeof(size), p.font->size);
        if (end.ec != std::errc{}) throw Error(Code::format, "Invalid font size");
        text += "\nfont:\n  face: " + family(p.font->face) + "\n  mono: " + family(p.font->mono) +
                "\n  size: " + std::string(size, end.ptr);
    }
    text += "\nshape:\n  edge: " + std::to_string(p.edge) + "\n  chip_padding: " + std::to_string(p.chip_padding) + "\n";
    if (!p.colors.empty()) text += "colors:\n";
    for (const auto& [key, color] : p.colors) {
        if (std::find(std::begin(colors), std::end(colors), key) == std::end(colors))
            throw Error(Code::unsupported, "Unknown Nova theme color: " + key);
        text += "  " + key + ": \"" + color + "\"\n";
    }
    return text;
}

std::string insets(const Insets& values) {
    return "[" + std::to_string(values[0]) + ", " + std::to_string(values[1]) + ", " +
           std::to_string(values[2]) + ", " + std::to_string(values[3]) + "]\n";
}

struct Posters {
    Files& files;
    std::size_t bytes = image_budget, pixels = pixel_budget;

    std::string add(const std::string& name, const Image& image, const Bytes* original = nullptr) {
        auto png = original ? *original : encode_png(image);
        // Identical baked pictures share a reference. Order and anchors remain per layer.
        for (const auto& [previous, data] : files)
            if (data == png) return previous;
        const auto count = std::size_t(image.width) * image.height;
        limit(count <= pixels, name + " exceeds the combined 4194304 pixel budget");
        limit(png.size() <= bytes, name + " exceeds the combined 8 MiB PNG budget");
        pixels -= count;
        bytes -= png.size();
        files.emplace(name, std::move(png));
        return name;
    }
};

std::uint8_t max_alpha(const Image& image) {
    std::uint8_t maximum = 0;
    for (std::size_t i = 3; i < image.rgba.size() && maximum != 255; i += 4)
        maximum = std::max(maximum, image.rgba[i]);
    return maximum;
}

std::string skin(const Project& p, Files& files, PreviewArtwork& artwork, bool publish) {
    if (!p.frame) throw Error(Code::unsupported, "Static export needs a frame. Use the base theme for colors only.");
    const auto& f = *p.frame;
    limit(f.min_width <= 2048 && f.height <= 2048, "Frame minimum width and target height cannot exceed 2048");
    for (auto pad : f.padding) limit(pad <= 256, "Frame padding cannot exceed 256");
    const auto size = f.slice ? FrameSize{f.corner.width, f.corner.height, 0, 0} : frame_size(f.corner, f.sampling);
    limit(size.width <= 2048 && size.height <= 2048, "Frame cannot exceed 2048 on either side");
    Posters posters{files};
    artwork.frame = f.slice ? decode_png(p.assets.at(f.asset)) : sample_frame(decode_png(p.assets.at(f.asset)), f.corner, f.sampling);
    posters.add("frame.png", artwork.frame, f.slice ? &p.assets.at(f.asset) : nullptr);
    const int dx = static_cast<int>(size.dx), dy = static_cast<int>(size.dy);
    auto text = "version: 1\nlayout: " + f.layout + "\nframe: frame.png\nslice: " + insets(f.slice.value_or(Insets{dx, dy, dx, dy})) +
                "padding: " + insets(f.padding);
    if (f.min_width) text += "min_width: " + std::to_string(f.min_width) + "\n";
    if (f.height) text += "frame_height: " + std::to_string(f.height) + "\n";
    struct Source { Image image; std::uint8_t alpha; };
    std::map<std::string, Source> sources;
    unsigned emitted = 0;
    for (std::size_t i = 0; i < p.layers.size(); ++i) {
        const auto& layer = p.layers[i];
        // An empty PNG can still expand the host window. Keep hidden layers
        // editable without spending the client's rendering or resource budget.
        if (layer.opacity == 0) continue;
        auto [it, inserted] = sources.try_emplace(layer.asset);
        auto& source = it->second.image;
        if (inserted) {
            source = decode_png(p.assets.at(layer.asset));
            it->second.alpha = max_alpha(source);
        }
        if (it->second.alpha * layer.opacity < 0.5) continue;
        const auto label = "Layer " + std::to_string(i + 1) + " (" + layer.id + ")";
        limit(std::abs(layer.x) <= 512 && std::abs(layer.y) <= 512, label + " offsets must be within +/-512");
        // Check transformed bounds before any potentially large allocation.
        const auto box = layer_plan({0, 0, 1, 1, double(source.width), double(source.height),
                                     layer.angle, layer.scale, 0, 0, 0, 0});
        limit(box[2] <= 512 && box[3] <= 512, label + " exceeds 512 after rotation and scaling");
        // The manifest uses logical pixels. For publication filter large
        // decorations directly from the source at up to 200% display scale.
        const auto width = static_cast<std::uint32_t>(std::ceil(box[2]));
        const auto target = 2 * width;
        const bool plain = layer.angle == 0 && layer.opacity == 1;
        const bool shrink = publish && plain && source.width > target &&
                            source.height * target <= 1024u * source.width;
        const bool reuse = !shrink && plain && layer.original_width &&
            std::abs(source.width * layer.scale - layer.original_width) < 1e-8 &&
            source.width <= 2048 && source.height <= 2048;
        Image reduced;
        if (shrink) reduced = shrink_layer(source, target);
        auto baked = shrink ? shrink_layer(reduced, width)
                            : bake_layer(source, layer.angle, layer.scale, layer.opacity);
        const Image& output = reuse ? source : shrink ? reduced : baked;
        if (!max_alpha(output)) continue;
        limit(emitted < 16, "Static export supports at most 16 visible layers");
        if (emitted == 0) text += "decorations:\n";
        const auto file = posters.add("layer-" + std::to_string(++emitted) + ".png",
                                      output, reuse ? &p.assets.at(layer.asset) : nullptr);
        text += "  - {image: " + file + ", layer: " + layer.plane + ", side: " + layer.side +
                ", mode: " + layer.align + ", width: " + std::to_string(baked.width) +
                ", x: " + std::to_string(std::lround(layer.x)) + ", y: " + std::to_string(std::lround(layer.y)) + "}\n";
        artwork.layers.emplace_back(i, std::move(baked));
    }
    return text;
}

std::string readme(const Project& p, bool images) {
    std::string text = "# ";
    // A title is plain text, even if it contains a Markdown image or HTML.
    for (char c : p.title) {
        if (std::string_view("\\`*_{}[]<>#!~|").find(c) != std::string_view::npos) text += '\\';
        text += c;
    }
    text += p.appearance == "dark" ? u8"\n\nNova 深色主题。" : u8"\n\nNova 浅色主题。";
    text += images ? u8"显示图片框体和装饰需要静态图片组件。缺少组件时可使用基础配色。"
                   : u8"使用基础配色和间距，无需图片组件。";
    return text + u8"\n\n![候选窗预览](preview.png)\n\n示例文字仅供预览，实际字体和排版由输入法决定。\n";
}

} // namespace

Files export_files(const Project& p, bool images, bool publish) {
    // Also enforces valid UTF-8 for callers constructing a Project directly.
    serialize(p);
    auto title = scalar(p.title, "name");
    auto author = scalar(p.author.empty() ? u8"未署名" : p.author, "author");
    auto license = scalar(p.license.empty() ? "NOASSERTION" : p.license, "license");
    const auto id = "studio-" + sha256(reinterpret_cast<const std::uint8_t*>(p.id.data()), p.id.size()).substr(0, 32) +
                    (images ? "-static" : "-base");
    auto manifest = "id: " + id + "\ntype: theme\nname: " + title + "\nversion: 1.0." + std::to_string(p.revision) +
                    "\napi_version: 1\nauthor: " + author + "\nlicense: " + license + "\n" + source_field(p.source) +
                    "appearance: " + p.appearance + "\nfiles:\n";
    Files files;
    const auto add = [&](const std::string& name, const std::string& text, std::size_t max_size) {
        limit(text.size() <= max_size, name + " exceeds the target size limit");
        files.emplace(name, Bytes(text.begin(), text.end()));
    };
    add("theme.yaml", theme(p, title, author), 16384);
    PreviewArtwork artwork;
    if (images) add("skin.yaml", skin(p, files, artwork, publish), 16384);
    add("README.md", readme(p, images), 256u << 10);
    auto preview = encode_png(plugin_preview(p, artwork));
    limit(preview.size() <= (2u << 20), "Plugin preview exceeds 2 MiB");
    files.emplace("preview.png", std::move(preview));
    for (const auto& [name, data] : files)
        manifest += "  " + name + ": " + sha256(data) + "\n";
    add("manifest.yaml", manifest, 65536);
    return files;
}

} // namespace studio
