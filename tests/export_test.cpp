#include "studio.hpp"

#include <fstream>
#include <iostream>
#include <iterator>
#include <limits>
#include <utility>

namespace {
using namespace studio;

void require(bool ok, const char* message) {
    if (!ok) throw std::runtime_error(message);
}

void rejects(const Project& p, Code expected, const char* message, bool images = true) {
    try {
        export_files(p, images);
    } catch (const Error& e) {
        if (e.code == expected) return;
        throw std::runtime_error(std::string(message) + " (" + e.what() + ")");
    }
    throw std::runtime_error(message);
}

Bytes fixture(const char* path) {
    std::ifstream input(std::filesystem::u8path(STUDIO_FIXTURES) / path, std::ios::binary);
    require(input.good(), path);
    return {std::istreambuf_iterator<char>(input), std::istreambuf_iterator<char>()};
}

Project sample() {
    Project p;
    p.id = "Grid-Lamp";
    p.title = u8"方格灯 #1: \"星\"";
    p.author = "Art's Studio";
    p.source = "https://example.org/artist#works";
    p.license = "NOASSERTION";
    p.revision = 42;
    p.colors = {{"card", "#15263D"}, {"text", "#F2FAFF"}};
    auto add = [&](const char* path) {
        auto data = fixture(path);
        const auto digest = sha256(data);
        p.assets.emplace(digest, std::move(data));
        return digest;
    };
    p.frame = Frame{add("source/corner.png"), {0, 0, 9, 9}, {8, 8, 8, 8}, 120};
    p.layers = {{"lamp", add("source/lamp.png"), "foreground", "right", "center", 12, 0, 90, 2},
                {"glow", add("grid-lamp-static/glow.png"), "background", "right", "center", 12}};
    return p;
}

std::string text(const Files& files, const char* name) {
    const auto& bytes = files.at(name);
    return {bytes.begin(), bytes.end()};
}

void check_hashes(const Files& files) {
    const auto manifest = text(files, "manifest.yaml");
    std::string hashes = "\nfiles:\n";
    for (const auto& [path, bytes] : files)
        if (path != "manifest.yaml") hashes += "  " + path + ": " + sha256(bytes) + "\n";
    require(manifest.substr(manifest.find("\nfiles:\n")) == hashes, "Unexpected manifest hashes");
}

void compare(const Files& files, const char* name, const char* expected) {
    auto image = decode_png(files.at(name)), reference = decode_png(fixture(expected));
    require(image.width == reference.width && image.height == reference.height &&
            image.rgba == reference.rgba, name);
}

void publish_layers() {
    auto p = sample();
    for (auto& l : p.layers) p.assets.erase(l.asset);
    // A one-pixel line on a transparent background, at a fractional ratio.
    Image line{5, 5, Bytes(100)};
    for (unsigned row = 0; row < 5; ++row) {
        line.rgba[20 * row] = 255;
        line.rgba[20 * row + 3] = 255;
    }
    const auto png = encode_png(line);
    const auto key = sha256(png);
    p.assets.emplace(key, png);
    Layer l{"line", key};
    l.scale = 0.2;
    l.original_width = 1;
    p.layers = {l};
    const auto full = export_files(p, true, true);
    const auto small = decode_png(full.at("layer-1.png"));
    require(small.width == 2 && small.height == 2 && small.rgba == Bytes({
        255, 0, 0, 102, 0, 0, 0, 0, 255, 0, 0, 102, 0, 0, 0, 0}), "Lost edge or dark fringe");
    require(text(full, "skin.yaml").find("width: 1, x: 0, y: 0") != std::string::npos,
            "Pixel density changed the declared width");
    check_hashes(full);
    require(export_files(p, true).at("layer-1.png") == png, "Save discarded original");
    p.layers[0].scale = 0.6;
    p.layers[0].original_width = 3;
    require(export_files(p, true, true).at("layer-1.png") == png, "Small source was re-encoded");
    require(export_files(p, true, true).at("frame.png") == full.at("frame.png"), "Changed slices");

    p.layers[0].original_width = 0;
    p.layers[0].scale = 0.2;
    require(export_files(p, true).at("layer-1.png") == png, "Freshly imported pixels lost on save");
    p.layers[0].opacity = 0.5;
    for (bool publish : {false, true}) {
        const auto faded = decode_png(export_files(p, true, publish).at("layer-1.png"));
        require(faded.width == 2 && faded.rgba[3] == 51, "Opacity bypassed filtering");
    }
    p.layers[0].angle = 90;
    const auto rotated = export_files(p, true, true);
    const auto image = decode_png(rotated.at("layer-1.png"));
    require(image.width == 2 && image.height == 2 && image.rgba[3] == 51 && image.rgba[7] == 51 &&
            text(rotated, "skin.yaml").find("width: 1,") != std::string::npos,
            "Quarter turn changed density or logical width");

    // At 0.5x a 3x1024 PNG rounds up to width 2. Keeping that PNG would
    // imply a height of 683, which the host refuses to open.
    const auto tall = encode_png({3, 1024, Bytes(3 * 1024 * 4, 255)});
    const auto tall_key = sha256(tall);
    p.assets.erase(key);
    p.assets.emplace(tall_key, tall);
    p.layers = {{"tall", tall_key}};
    p.layers[0].scale = 0.5;
    const auto bounded = export_files(p, true);
    const auto fitted = decode_png(bounded.at("layer-1.png"));
    require(fitted.width == 4 && fitted.height == 1024 &&
            text(bounded, "skin.yaml").find("width: 2,") != std::string::npos,
            "Integer width must not exceed the host height limit");
}

void round_trip() {
    auto p = sample();
    const auto before = serialize(p);
    const auto basic = export_files(p, false), full = export_files(p, true);
    require(basic.size() == 4 && full.size() == 8 && basic.at("theme.yaml") == full.at("theme.yaml"),
            "Incorrect fallback payload");
    require(full == export_files(p, true) && serialize(p) == before, "Export changed the input or was unstable");
    check_hashes(basic);
    check_hashes(full);
    const auto manifest = text(full, "manifest.yaml");
    require(manifest.find("id: studio-") == 0 && manifest.find("-static\ntype: theme\n") != std::string::npos &&
            manifest.find("\nversion: 1.0.42\n") != std::string::npos &&
            manifest.find("\nsource: \"https://example.org/artist#works\"\n") != std::string::npos &&
            manifest.find("capabilities:") == std::string::npos, "Unexpected identity or metadata");
    const auto theme = text(basic, "theme.yaml");
    require(theme.find(u8"name: '方格灯 #1: \"星\"'\nauthor: \"Art's Studio\"\n") != std::string::npos &&
            theme.find("  card: \"#15263D\"\n") != std::string::npos, "Quoted title, credit or color changed");
    const auto skin = text(full, "skin.yaml");
    require(skin == "version: 1\nwrap: panel\nframe: frame.png\nslice: [8, 8, 8, 8]\n"
                    "frame_padding: [8, 8, 8, 8]\nmin_width: 120\ndecorations:\n"
                    "  - {image: layer-1.png, layer: foreground, side: right, mode: center, width: 16, x: 12, y: 0}\n"
                    "  - {image: layer-2.png, layer: background, side: right, mode: center, width: 16, x: 12, y: 0}\n",
            "Wrong slice, layout, sequence or layer positions");
    compare(full, "frame.png", "grid-lamp-static/frame.png");
    compare(full, "layer-1.png", "grid-lamp-static/lamp.png");
    compare(full, "layer-2.png", "grid-lamp-static/glow.png");

    auto edge = p;
    edge.frame->corner = {0, 0, 9, 4};
    edge.frame->sampling = {0, 6, false};
    const auto sampled = export_files(edge, true);
    const auto rebuilt = decode_png(sampled.at("frame.png"));
    require(rebuilt.width == 21 && rebuilt.height == 21 && rebuilt.rgba[3] == 0 &&
            text(sampled, "skin.yaml").find("slice: [6, 6, 6, 6]") != std::string::npos &&
            text(sampled, "skin.yaml").find("sampling") == std::string::npos, "Baked edge and corner radius");
    check_hashes(sampled);

    auto tiny = p;
    tiny.frame->corner = {2, 1, 1, 1};
    const auto small = export_files(tiny, true);
    require(text(small, "skin.yaml").find("slice: [0, 0, 0, 0]") != std::string::npos &&
            decode_png(small.at("frame.png")).width == 1, "Single-pixel stretch region");

    p.frame->height = 64;
    p.frame->layout = "layered";
    p.layers[0].x = -4.5;
    p.layers[0].y = 1.75;
    p.layers[1].opacity = 0.5;
    auto copy = p.layers[1];
    copy.id = "second";
    copy.side = "top";
    p.layers.push_back(copy);
    const auto changed = export_files(p, true);
    const auto spec = text(changed, "skin.yaml");
    require(changed.size() == 8 && spec.find("wrap: main_row\n") != std::string::npos &&
            spec.find("frame_height: 64\n") != std::string::npos &&
            spec.find("image: layer-2.png, layer: background, side: top") != std::string::npos &&
            spec.find("x: -5, y: 2}") != std::string::npos, "Layer reuse or reference quantization");
    auto glow = decode_png(changed.at("layer-2.png"));
    require(glow.rgba[(8 * 16 + 8) * 4 + 3] == 70, "Opacity was not baked exactly once");

    p.author.clear();
    p.license.clear();
    p.source.clear();
    p.colors.clear();
    p.revision = std::numeric_limits<std::uint64_t>::max();
    const auto plain = text(export_files(p, false), "manifest.yaml");
    require(plain.find("-base\n") != std::string::npos && plain.find("source:") == std::string::npos &&
            plain.find(u8"author: \"未署名\"\nlicense: \"NOASSERTION\"\n") != std::string::npos &&
            plain.find("version: 1.0.18446744073709551615\n") != std::string::npos, "Fallback attribution or version");
}

void preview() {
    auto p = sample();
    auto credited = p;
    credited.source = u8"B站 @ZipZipPipe";
    const auto package = export_files(credited, true, true);
    require(text(package, "README.md").find(credited.source) != std::string::npos &&
            text(package, "manifest.yaml").find(credited.source) != std::string::npos, "Missing text credit");
    check_hashes(package);
    p.title = u8"星雨 ![link](https://example.org) <img>";
    p.appearance = "light";
    p.colors["blue"] = "#642189";
    p.colors["focus"] = "#F16151";
    p.colors["chip_text"] = "#FCF6AA";
    const auto basic = export_files(p, false), full = export_files(p, true);
    for (auto* files : {&basic, &full}) {
        const auto doc = text(*files, "README.md");
        require(doc.find(u8"# 星雨") == 0 && doc.find(u8"浅色主题") != std::string::npos &&
                doc.find("\n\n![候选窗预览](preview.png)\n") != std::string::npos &&
                doc.find("![link]") == std::string::npos && doc.find("<img>") == std::string::npos &&
                doc.find(p.source) == std::string::npos, "Missing description or unescaped title");
        require((doc.find(u8"无需图片组件") != std::string::npos) == (files == &basic),
                "Misleading component requirements");
        check_hashes(*files);
    }
    // This scene fits at 3x. Inspect the centre of selected logical pixels.
    auto pixel = [](const Image& image, unsigned x, unsigned y) {
        const auto offset = ((3 * y + 1) * image.width + 3 * x + 1) * 4;
        const auto& b = image.rgba;
        return std::uint32_t(b.at(offset)) << 24 | b.at(offset + 1) << 16 |
               b.at(offset + 2) << 8 | b.at(offset + 3);
    };
    const auto base = decode_png(basic.at("preview.png")), skin = decode_png(full.at("preview.png"));
    require(base.width == 624 && base.height == 246 && pixel(base, 0, 0) == 0 &&
            pixel(base, 100, 3) == 0x15263dff && pixel(base, 10, 50) == 0x642189ff,
            "Base card, corner or candidate highlight");
    require(pixel(base, 20, 21) == 0xf2faffff && pixel(base, 82, 21) == 0xf16151ff &&
            pixel(base, 29, 52) == 0xfcf6aaff && pixel(base, 93, 52) == 0xf2faffff,
            "Preedit, caret, highlighted and ordinary text colors");
    require(skin.width == 708 && skin.height == 294 && pixel(skin, 4, 4) == 0xfff5c2ff &&
            pixel(skin, 100, 0) == 0x47d7c1ff && pixel(skin, 18, 58) == 0x642189ff &&
            pixel(skin, 222, 49) == 0xdb8627ff && pixel(skin, 227, 42) == 0x47d7c114,
            "Frame, padding, foreground overlap or translucent overhang");
    p.layers[0].x = 12.49;
    require(full.at("preview.png") == export_files(p, true).at("preview.png"), "Offset was not rounded");
    p.layers[0].plane = "background";
    const auto behind = decode_png(export_files(p, true).at("preview.png"));
    require(pixel(behind, 222, 49) != pixel(skin, 222, 49), "Layer drawn over the frame");
    p.layers[0].x = -512;
    p.layers[0].side = "left";
    p.frame->min_width = 2048;
    p.frame->height = 2048;
    const auto large = export_files(p, true);
    const auto scaled = decode_png(large.at("preview.png"));
    require(scaled.width == 643 && scaled.height == 512 && large.at("preview.png").size() <= (2u << 20),
            "Large preview was cropped or exceeded client limits");
    require(export_files(p, false).at("preview.png") == basic.at("preview.png"),
            "Private artwork affected the base preview");
}

void invisible_layers() {
    auto p = sample();
    p.layers[0].opacity = 0;
    p.layers[0].x = 512;
    const auto partial = export_files(p, true);
    require(partial.size() == 7 && text(partial, "skin.yaml").find("x: 512") == std::string::npos,
            "Hidden decoration would extend the candidate window");
    compare(partial, "layer-1.png", "grid-lamp-static/glow.png");
    check_hashes(partial);

    p.layers[0].x = 1024;
    p.layers[0].scale = 500;
    p.layers[1].opacity = 0.001;
    const auto transparent = encode_png({2, 2, Bytes(16, 0)});
    const auto key = sha256(transparent);
    p.assets.emplace(key, transparent);
    for (int i = 0; i < 16; ++i) p.layers.push_back({"empty" + std::to_string(i), key});
    const auto original = serialize(p);
    const auto frame = export_files(p, true);
    require(frame.size() == 6 && text(frame, "skin.yaml").find("decorations") == std::string::npos &&
            serialize(p) == original, "Invisible layers must stay in the project only");
    check_hashes(frame);
    p.layers[1].opacity = 0.01;
    require(export_files(p, true).size() == 7, "Faint but visible layer dropped");
}

void validation() {
    for (auto value : {"name\nfiles: {}", "name\r", "tab\t", "both'\"", "\x7f", u8"名字\u3000全角空格", u8"\u0085"}) {
        auto p = sample();
        p.title = value;
        rejects(p, Code::unsupported, "Unrepresentable scalar accepted", false);
    }
    for (auto value : {"H:\\work\\x.png", "../x", "/home/user", "file:///x", "https://user@example.org/a"}) {
        auto p = sample();
        p.source = value;
        rejects(p, Code::unsupported, "Local source path or user info accepted", false);
    }
    auto p = sample();
    p.author = "\xc0\x80";
    rejects(p, Code::format, "Malformed UTF-8 accepted");
    p = sample();
    p.colors["unknown"] = "#FF0000";
    rejects(p, Code::unsupported, "Unknown color accepted", false);
    p = sample();
    p.chip_padding = 25;
    rejects(p, Code::limit, "Clamped shape exported", false);
    p = sample();
    p.assets.at(p.frame->asset).back() ^= 1;
    rejects(p, Code::integrity, "Corrupt PNG accepted");
    p = sample();
    p.assets.erase(p.frame->asset);
    p.frame.reset();
    rejects(p, Code::unsupported, "Missing frame accepted");
    require(export_files(p, false).size() == 4, "Base export rejected a layer-only project");
    p = sample();
    p.frame->padding[3] = 257;
    rejects(p, Code::limit, "Padding above target limit accepted");
    p = sample();
    p.frame->height = 2049;
    rejects(p, Code::limit, "Frame height above target limit accepted");
    p = sample();
    p.layers[0].x = -512.1;
    rejects(p, Code::limit, "Out-of-range offset accepted");
    p.layers[0].x = 512;
    p.layers[0].scale = 64.1;
    rejects(p, Code::limit, "Oversized transformed layer accepted");
    p.layers[0].scale = 64;
    while (p.layers.size() < 16) {
        auto layer = p.layers.front();
        layer.id = std::to_string(p.layers.size());
        p.layers.push_back(layer);
    }
    require(export_files(p, true).size() == 8, "16 decorations should share repeated images");
    p.layers.push_back({"extra", p.layers[0].asset});
    rejects(p, Code::limit, "Too many layers accepted");
    require(export_files(p, false).size() == 4, "Image-specific limits affected base output");
}

void typography() {
    auto p = sample();
    p.font = ThemeFont{u8"测试字体", "Example Sans", 17.5};
    const auto restored = deserialize(serialize(p), p.assets);
    for (bool images : {false, true}) {
        auto theme = text(export_files(restored, images), "theme.yaml");
        require(theme.find("preedit_face") == std::string::npos, "Legacy theme gained a new font key");
        require(theme.find(u8"\nfont:\n  face: \"测试字体\"\n  mono: \"Example Sans\"\n  size: 17.5\n") !=
                    std::string::npos, "Font roles or size lost");
    }
    p.font->preedit_face = u8"华文行楷";
    const auto custom = deserialize(serialize(p), p.assets);
    require(custom.font->preedit_face == p.font->preedit_face && custom.font->latin.empty(),
            "Preedit face must not require an explicit Latin face");
    p.font->latin = "Latin Test";
    p.options.preedit_size = 14;
    p.options.divider = "line";
    p.colors["preedit"] = "#123456CC";
    p.layers.back().avoid = "right";
    const auto full = export_files(deserialize(serialize(p), p.assets), true);
    constexpr auto expected = "min_nova: \"1.0.6.3\"";
    require(text(export_files(p, false), "manifest.yaml").find(expected) != std::string::npos, "base metadata");
    require(text(full, "theme.yaml").find("latin: \"Latin Test\"") != std::string::npos &&
            text(full, "theme.yaml").find(u8"preedit_face: \"华文行楷\"") != std::string::npos &&
            text(full, "theme.yaml").find("mono: \"Example Sans\"") != std::string::npos &&
            text(full, "theme.yaml").find("preedit_size: 14") != std::string::npos &&
            text(full, "theme.yaml").find("divider: line") != std::string::npos &&
            text(full, "skin.yaml").find("avoid: right") != std::string::npos &&
            text(full, "manifest.yaml").find(expected) != std::string::npos, "v1 metadata");
    p.layers.back().avoid = "middle";
    rejects(p, Code::format, "Invalid avoidance");
    p.layers.back().avoid = "none";
    p.font->size = 41;
    rejects(p, Code::format, "Invalid font size");
    p.font = ThemeFont{"Example\nFamily", "", 10};
    rejects(p, Code::unsupported, "Multiline family");
    p.font = ThemeFont{"", "", 12, "", "Bad\nFamily"};
    rejects(p, Code::unsupported, "Multiline preedit face");
}

void component_export() {
    auto p = sample();
    p.skin_version = 2;
    require(text(export_files(p, true), "skin.yaml").find("version: 2\n") == 0,
            "Reverted frame-only v2 paint order");
    p.skin_version = 1; // Assigning a slot upgrades the output without changing the source draft.
    p.layers.clear();
    p.assets = {{p.frame->asset, p.assets.at(p.frame->asset)}};
    const auto asset = p.frame->asset;
    p.frame.reset();
    p.frameless = Frame{"", {}, {1, 2, 3, 4}, 240, 80, "layered"};
    p.components["chip_skin"] = {asset, {4, 4, 4, 4}, {2, 3, 4, 5}, 80};
    p.components["preedit_skin"] = {asset, {1, 3, 5, 4}, {}, 0};
    p.colors["card_border"] = "#11335544";
    p.colors["chip_border"] = "#778899";
    p.options.mode = "classic";
    p.options.candidate_direction = "horizontal";
    p.options.item_gap = 0;
    p.options.candidate_container = "card";
    p.options.label_format = "none";
    p.options.highlight = "border";
    p.options.chip_fill = "none";
    p.options.chip_border = 1.5;
    p.options.card_border = 0.5;
    auto base = export_files(p, false);
    auto full = export_files(p, true, true);
    require(base.size() == 4 && full.size() == 6 && !full.count("frame.png") &&
            full.at("chip_skin.png") == p.assets.at(asset) && full.at("theme.yaml") == base.at("theme.yaml"),
            "Re-encoded a component, generated a synthetic frame or lost the image-free fallback");
    check_hashes(full);
    require(text(full, "README.md").find("beta.15") != std::string::npos,
            "Missing panel compatibility note");
    auto theme = text(full, "theme.yaml");
    for (auto line : {"mode: classic", "candidate_direction: horizontal", "item_gap: 0",
                      "candidate_container: card", "label_format: none", "highlight: border", "chip_fill: none",
                      "chip_border: 1.5", "card_border: 0.5", "chip_border: \"#778899\"", "card_border: \"#11335544\""})
        require(theme.find(std::string("\n  ") + line + "\n") != std::string::npos, line);
    require(text(full, "skin.yaml") ==
        "version: 2\nwrap: main_row\nframe_padding: [1, 2, 3, 4]\n"
        "chip_skin: {image: chip_skin.png, slice: [4, 4, 4, 4], padding: [2, 3, 4, 5], opacity: 80}\n"
        "preedit_skin: {image: chip_skin.png, slice: [1, 3, 5, 4], padding: [0, 0, 0, 0], opacity: 0}\n"
        "min_width: 240\nframe_height: 80\n", "Component-only skin metadata or asset deduplication");
    p.options.item_gap.reset();
    require(text(export_files(p, false), "theme.yaml").find("item_gap:") == std::string::npos,
            "Changed implicit legacy spacing");
    p.frameless.reset();
    p.frame = Frame{asset, {0, 0, 9, 9}};
    require(text(export_files(p, true), "skin.yaml").find("version: 2\nwrap: panel\nframe: frame.png\n") == 0,
            "Omitted the optional frame when slots were present");
}

void combined_budget() {
    auto p = sample();
    p.assets.erase(p.frame->asset);
    auto corner = encode_png({1024, 1024, Bytes(1024 * 1024 * 4, 255)});
    p.frame->asset = sha256(corner);
    p.assets.emplace(p.frame->asset, std::move(corner));
    p.frame->corner = {0, 0, 1024, 1024};
    // 2047² uses all but 4095 pixels. A 96 x 72 decoration exceeds the rest.
    p.layers[0].scale = 12;
    rejects(p, Code::limit, "Combined decoded image budget exceeded");

    // The frame leaves room for 40x40, but neither 80x80 nor the original.
    p.layers.clear();
    auto tile = encode_png({160, 160, Bytes(160 * 160 * 4, 255)});
    auto key = sha256(tile);
    p.assets = {{p.frame->asset, p.assets.at(p.frame->asset)}, {key, tile}};
    p.layers.push_back({"small", key});
    p.layers[0].scale = 0.25;
    auto bounded = export_files(p, true);
    require(decode_png(bounded.at("layer-1.png")).width == 40 &&
            text(bounded, "skin.yaml").find("width: 40,") != std::string::npos,
            "Save should retry at logical size when high density exhausts the budget");
    check_hashes(bounded);

    p = sample();
    p.assets.erase(p.layers[0].asset);
    Image noise{512, 512, Bytes(512 * 512 * 4)};
    std::uint32_t state = 42;
    for (auto& byte : noise.rgba) {
        state = state * 1664525u + 1013904223u;
        byte = static_cast<std::uint8_t>(state >> 24);
    }
    const auto png = encode_png(noise);
    const auto digest = sha256(png);
    p.assets.emplace(digest, png);
    p.layers.erase(p.layers.begin());
    // Distinct alpha values force separate PNGs while keeping pixels under 4 Mi.
    for (int i = 0; i < 10; ++i) {
        Layer layer{std::to_string(i), digest};
        layer.opacity = 1.0 - 0.01 * i;
        p.layers.push_back(layer);
    }
    rejects(p, Code::limit, "Combined encoded PNG budget exceeded");
}
} // namespace

int main() try {
    publish_layers();
    round_trip();
    preview();
    invisible_layers();
    validation();
    typography();
    component_export();
    combined_budget();
    return 0;
} catch (const std::exception& e) {
    std::cerr << e.what() << '\n';
    return 1;
}
