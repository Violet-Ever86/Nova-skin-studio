#include "studio.hpp"

#include <fstream>
#include <iostream>
#include <iterator>
#include <limits>
#include <utility>

namespace {
namespace fs = std::filesystem;
using namespace studio;

void require(bool ok, const char* message) {
    if (!ok) throw std::runtime_error(message);
}

template<class F>
void rejects(Code code, F operation, const char* message) {
    try {
        operation();
    } catch (const Error& error) {
        if (error.code == code) return;
        throw std::runtime_error(std::string(message) + " (" + error.what() + ")");
    }
    throw std::runtime_error(message);
}

std::string add_image(Project& p, const char* name) {
    std::ifstream input(fs::u8path(STUDIO_FIXTURES) / name, std::ios::binary);
    require(input.good(), name);
    Bytes bytes{std::istreambuf_iterator<char>(input), std::istreambuf_iterator<char>()};
    return p.assets.emplace(sha256(bytes), bytes).first->first;
}

Project base_theme() {
    Project p;
    p.id = "grid-lamp";
    p.title = u8"方格灯";
    p.author = u8"作者甲 与 作者乙";
    p.source = u8"原创样例";
    p.license = "NOASSERTION";
    p.revision = 7;
    p.colors = {{"blue", "#3260A0"}, {"purple", "#784C96"}, {"orange", "#95431F"},
                {"green", "#226955"}, {"chip_text", "#F2FAFF"}, {"focus", "#FFCE54"},
                {"focus_text", "#15263D"}, {"alt_fill", "#203853"}, {"alt_hover", "#2C4C64"},
                {"card", "#15263D"}, {"text", "#F2FAFF"}, {"dim", "#A4C3DA"},
                {"share", "#47D7C1"}, {"branch", "#6994B1"}};
    return p;
}

Project grid_lamp() {
    auto p = base_theme();
    p.frame = Frame{add_image(p, "source/corner.png"), {0, 0, 9, 9}, {8, 8, 8, 8}, 120};
    p.layers = {{"lamp", add_image(p, "source/lamp.png"), "foreground", "right", "center", 12, 0, 90, 2},
                {"glow", add_image(p, "grid-lamp-static/glow.png"), "background", "right", "center", 12}};
    return p;
}

void round_trip() {
    auto base = base_theme();
    base.appearance = "light";
    base.edge = 9;
    base.chip_padding = 4;
    const auto plain = deserialize(serialize(base), base.assets);
    require(!plain.frame && plain.layers.empty() && plain.assets.empty() && plain.colors == base.colors &&
            plain.appearance == "light" && plain.edge == 9 && plain.chip_padding == 4, "Plain theme changed");

    const auto a = grid_lamp();
    const auto snapshot = serialize(a);
    auto b = deserialize(snapshot, a.assets);
    require(b.id == a.id && b.title == a.title && b.revision == 7 && b.author == a.author &&
            b.source == a.source && b.license == a.license, "Identity or credits changed");
    require(b.assets.size() == 3 && b.assets == a.assets && b.frame && b.frame->asset == a.frame->asset &&
            b.frame->min_width == 120 && b.frame->padding == a.frame->padding, "Frame or original lost");
    const auto frame = mirror_corner(decode_png(b.assets.at(b.frame->asset)), b.frame->corner);
    require(frame.width == 17 && frame.height == 17, "Sample changed");
    require(b.layers.size() == 2 && b.layers[0].id == "lamp" && b.layers[1].id == "glow" &&
            b.layers[1].plane == "background" && b.layers[0].angle == 90 && b.layers[0].scale == 2 &&
            b.layers[1].x == 12, "Layer order or placement lost");
    require(serialize(b) == serialize(a), "Static project changed");
    require(serialize(b).find("sampling") == std::string::npos, "Legacy corner format changed");

    ++b.revision;
    b.frame->layout = "layered";
    b.frame->height = 64;
    b.frame->corner = {1, 2, 8, 7};
    b.frame->sampling = {3, 12, false};
    b.frame->padding = {2, 3, 4, 5};
    b.layers.push_back({"second-lamp", b.layers[0].asset, "background", "top", "end",
                        -12.5, 3.125, -13.75, 1.625, 0.375});
    require(serialize(a) == snapshot, "Draft mutated original snapshot");
    const auto c = deserialize(serialize(b), b.assets);
    require(c.frame && c.frame->sampling.side == 3 && c.frame->sampling.radius == 12 &&
            !c.frame->sampling.mirror, "Edge parameters lost");
    require(c.revision == 8 && c.assets == a.assets && c.frame && c.frame->layout == "layered" &&
            c.frame->height == 64 && c.frame->padding == b.frame->padding && c.frame->corner.x == 1 &&
            c.frame->corner.y == 2 && c.frame->corner.width == 8 && c.frame->corner.height == 7,
            "Edited frame or deduplicated original changed");
    require(c.layers.size() == 3 && c.layers[2].asset == c.layers[0].asset && c.layers[2].x == -12.5 &&
            c.layers[2].y == 3.125 && c.layers[2].angle == -13.75 && c.layers[2].scale == 1.625 &&
            c.layers[2].opacity == 0.375 && c.layers[2].side == "top" && c.layers[2].align == "end",
            "Fractional edit lost");
}

void component_round_trip() {
    auto p = base_theme();
    auto original = serialize(p);
    require(original.find("\"panel\"") == std::string::npos &&
            original.find("\"components\"") == std::string::npos &&
            original.find("\"skinVersion\"") == std::string::npos, "Changed legacy document format");
    p.skin_version = 2;
    p.frameless = Frame{"", {}, {1, 2, 3, 4}, 300, 98, "layered"};
    p.options.mode = "input_box";
    p.options.candidate_direction = "horizontal";
    p.options.candidate_container = "card";
    p.options.highlight = "indicator";
    p.options.label_format = "dot";
    p.options.chip_border = 0.5;
    p.options.card_border = 4;
    p.options.chip_fill = "tint";
    const auto asset = add_image(p, "source/corner.png");
    for (auto key : {"preedit_skin", "candidates_skin", "chip_skin", "chip_blue_skin",
                     "chip_purple_skin", "chip_orange_skin", "chip_green_skin", "chip_focus_skin"})
        p.components[key] = Component{asset, {4, 3, 4, 5}, {1, 2, 3, 256}, 45};
    p.components.at("chip_focus_skin").opacity = 0;
    for (int gap : {-1, 0, 3, 24}) {
        if (gap >= 0) p.options.item_gap = gap;
        const auto snapshot = serialize(p);
        const auto copy = deserialize(snapshot, p.assets);
        require(!copy.frame && copy.frameless && copy.frameless->padding == p.frameless->padding &&
                copy.frameless->layout == "layered" && copy.components.size() == 8 &&
                copy.components.at("chip_focus_skin").opacity == 0 && copy.assets.size() == 1 &&
                copy.options.item_gap == p.options.item_gap && copy.options.mode == "input_box" &&
                copy.options.chip_border == 0.5 && copy.skin_version == 2 &&
                serialize(copy) == snapshot, "Lost component data or explicit item spacing");
    }
    const auto bad = [](Project invalid) {
        rejects(Code::format, [&] { serialize(invalid); }, "Invalid component project accepted");
    };
    auto invalid = p;
    invalid.components["chip_unknown_skin"] = Component{asset};
    bad(invalid);
    invalid = p;
    invalid.components.at("chip_green_skin").slice[0] = 5;
    bad(invalid);
    invalid = p;
    invalid.components.at("preedit_skin").opacity = 101;
    bad(invalid);
    invalid = p;
    invalid.components.at("chip_skin").padding[0] = -1;
    bad(invalid);
    invalid = p;
    invalid.frame = Frame{asset, {0, 0, 9, 9}};
    bad(invalid);
    invalid = p;
    invalid.components.clear();
    bad(invalid);
    invalid = p;
    invalid.options.highlight = "glow";
    bad(invalid);
    invalid = p;
    invalid.options.item_gap = 25;
    bad(invalid);
    invalid = p;
    invalid.options.card_border = 5;
    bad(invalid);
    invalid = p;
    invalid.skin_version = 3;
    bad(invalid);
    p.assets.clear();
    rejects(Code::integrity, [&] { serialize(p); }, "Missing component source");
}

void invalid_documents() {
    auto p = grid_lamp();
    const auto doc = serialize(p);
    auto change = [&](const char* key, const char* value, Code code = Code::format) {
        auto copy = doc;
        const auto pos = copy.find(key);
        require(pos != std::string::npos, key);
        copy.replace(pos, std::string_view(key).size(), value);
        rejects(code, [&] { deserialize(copy, p.assets); }, value);
    };
    change(R"("schemaVersion":1)", R"("schemaVersion":2,"new":1)", Code::unsupported);
    change(R"("revision":7)", R"("revision":18446744073709551616)");
    change(R"("revision":7)", R"("revision":0)");
    change(R"("revision":7)", R"("revision":7.0)");
    change(R"("edge":8)", R"("edge":-1)");
    change(R"("edge":8)", R"("edge":8,"ed\u0067e":8)");
    change(R"("edge":8)", R"("edge":8,"unknown":0)");
    change(R"("x":12.0)", R"("x":true)");
    change(R"("angle":90.0)", R"("angle":1e999)");
    change(R"("scale":2.0)", R"("scale":0)");
    change(R"("corner":[0,0,9,9])", R"("corner":[1,0,9,9])");
    change(R"("corner":[0,0,9,9])", R"("corner":[4294967296,0,9,9])");
    change(R"("padding":[8,8,8,8])", R"("padding":[8,8,8,8,8])");
    change(R"("minWidth":120)", R"("minWidth":120,"sampling":null)");
    change(R"("minWidth":120)", R"("minWidth":120,"sampling":{"side":1,"radius":2,"mirror":1})");
    change(R"("minWidth":120)", R"("minWidth":120,"sampling":{"side":2,"radius":257,"mirror":true})");
    change(R"("minWidth":120)", R"("minWidth":120,"sampling":{"side":4,"radius":1,"mirror":true})");
    change(R"("minWidth":120)", R"("minWidth":120,"sampling":{"side":0,"radius":0,"extra":1})");
    change(R"("id":"glow")", R"("id":"lamp")");
    change("#F2FAFF", "#FFFFFF0");
    p.colors["text"] = "#FFFFFF00";
    require(deserialize(serialize(p), p.assets).colors == p.colors, "RGBA lost");
    change("NOASSERTION", "bad\\u0000end");
    change("NOASSERTION", "bad\xff");
    rejects(Code::format, [&] { deserialize(doc + '\0' + "x", p.assets); }, "Trailing bytes");
    rejects(Code::limit, [] { deserialize(std::string(50, '[') + std::string(50, ']'), {}); }, "Nesting");
    rejects(Code::limit, [] { deserialize(std::string(max_json_bytes + 1, ' '), {}); }, "JSON size");
    rejects(Code::integrity, [&] { deserialize(serialize(base_theme()), p.assets); }, "Unused originals");
    p.layers.front().opacity = std::numeric_limits<double>::quiet_NaN();
    rejects(Code::format, [&] { serialize(p); }, "Nonfinite opacity");
    p = grid_lamp();
    p.assets.begin()->second.front() ^= 1;
    rejects(Code::integrity, [&] { serialize(p); }, "Incorrect digest");
    p = base_theme();
    const Bytes invalid{1, 2, 3};
    p.assets.emplace(sha256(invalid), invalid);
    p.layers.push_back({"broken", sha256(invalid)});
    rejects(Code::format, [&] { serialize(p); }, "Invalid PNG with matching digest");
}
} // namespace

int main() try {
    require(sha256({}) == "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", "Empty digest");
    require(sha256({'a', 'b', 'c'}) == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            "SHA-256 vector");
    round_trip();
    component_round_trip();
    invalid_documents();
    return 0;
} catch (const std::exception& e) {
    std::cerr << e.what() << '\n';
    return 1;
}
