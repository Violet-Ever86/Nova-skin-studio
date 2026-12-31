#include "studio.hpp"

#include <nlohmann/json.hpp>
#include <picosha2.h>

#include <algorithm>
#include <cmath>
#include <initializer_list>
#include <limits>
#include <set>
#include <utility>

namespace studio {
namespace {
using Json = nlohmann::json;
constexpr std::size_t max_layers = 256;
constexpr std::size_t max_colors = 64;
constexpr int max_distance = 65536;

void require(bool ok, const char* message) {
    if (!ok) throw Error(Code::format, message);
}

void limit(bool ok, const char* message) {
    if (!ok) throw Error(Code::limit, message);
}

bool lower_hex(char c) { return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'); }

void identifier(std::string_view value) {
    limit(value.size() <= 128, "Identifier too long");
    require(!value.empty() && std::all_of(value.begin(), value.end(), [](char c) {
        return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
               (c >= '0' && c <= '9') || c == '-' || c == '_';
    }), "Invalid identifier");
}

void text_field(const std::string& value) {
    limit(value.size() <= 4096, "Project text too long");
    require(value.find('\0') == std::string::npos, "NUL in project text");
}

void distance(int n) {
    require(n >= 0 && n <= max_distance, "Invalid layout distance");
}

void check_model(const Project& p) {
    identifier(p.id);
    require(p.revision != 0, "Invalid revision");
    require(!p.title.empty(), "Missing title");
    for (const auto* value : {&p.title, &p.author, &p.source, &p.license}) text_field(*value);
    require(p.appearance == "dark" || p.appearance == "light", "Invalid appearance");
    distance(p.edge);
    distance(p.chip_padding);
    if (p.font) {
        text_field(p.font->face);
        text_field(p.font->mono);
        text_field(p.font->latin);
        text_field(p.font->preedit_face);
        require(p.font->size >= 10 && p.font->size <= 40, "Font size must be 10 to 40 points");
    }
    const auto& a = p.options;
    require((a.preedit_size == 0 || (a.preedit_size >= 8 && a.preedit_size <= 40)) &&
            a.preedit_gap >= 0 && a.preedit_gap <= 64 && a.column_gap >= 0 && a.column_gap <= 40 &&
            a.row_height >= 1.1 && a.row_height <= 2.5 && a.chip_height >= 1.1 && a.chip_height <= 2.5 &&
            a.card_radius >= 0 && a.card_radius <= 24 && a.chip_radius >= 0 && a.chip_radius <= 16,
            "Invalid appearance metrics");
    require((a.preedit_position == "top" || a.preedit_position == "auto") &&
            (a.backdrop == "auto" || a.backdrop == "panel" || a.backdrop == "main_row") &&
            (a.connector == "bar" || a.connector == "line" || a.connector == "dot" || a.connector == "none") &&
            (a.branch == "rounded" || a.branch == "square" || a.branch == "none") &&
            (a.divider == "none" || a.divider == "line") &&
            (a.separator == "space" || a.separator == "apostrophe" || a.separator == "dot" || a.separator == "none") &&
            (a.selected_char == "invert" || a.selected_char == "underline") &&
            (a.preview_alt == "dashed" || a.preview_alt == "solid"), "Invalid appearance style");
    const auto valid_border = [](double v) {
        return v >= 0 && v <= 4 && std::floor(2 * v) == 2 * v;
    };
    require((a.mode == "segmented" || a.mode == "classic" ||
             a.mode == "horizontal" || a.mode == "input_box") &&
            (a.candidate_direction == "vertical" || a.candidate_direction == "horizontal") &&
            (!a.item_gap || (*a.item_gap >= 0 && *a.item_gap <= 24)) &&
            (a.candidate_container == "pills" || a.candidate_container == "card") &&
            (a.highlight == "fill" || a.highlight == "indicator" ||
             a.highlight == "border" || a.highlight == "text") &&
            (a.label_format == "plain" || a.label_format == "dot" || a.label_format == "none") &&
            valid_border(a.chip_border) && valid_border(a.card_border) &&
            (a.chip_fill == "solid" || a.chip_fill == "none" || a.chip_fill == "tint"),
            "Invalid panel mode, style or metrics");
    limit(p.colors.size() <= max_colors, "Too many colors");
    for (const auto& [name, color] : p.colors) {
        identifier(name);
        require((color.size() == 7 || color.size() == 9) && color.front() == '#' &&
                std::all_of(color.begin() + 1, color.end(), [](char c) {
                    return lower_hex(c) || (c >= 'A' && c <= 'F');
                }), "Expected #RRGGBB or #RRGGBBAA");
    }

    limit(p.layers.size() <= max_layers && p.assets.size() <= max_assets, "Too many layers or assets");
    std::set<std::string_view> ids, referenced;
    auto reference = [&](const std::string& key) {
        require(is_digest(key), "Invalid asset reference");
        if (!p.assets.count(key)) throw Error(Code::integrity, "Missing original asset");
        referenced.insert(key);
    };
    require(p.skin_version == 1 || p.skin_version == 2, "Unsupported skin version");
    if (p.frameless) {
        const auto& f = *p.frameless;
        require(!p.frame && !p.components.empty() && f.asset.empty() && !f.slice &&
                !f.corner.x && !f.corner.y && !f.corner.width && !f.corner.height &&
                f.sampling.side == Sampling{}.side, "Conflicting frame geometry");
    }
    if (p.frame || p.frameless) {
        const auto& f = p.frame ? *p.frame : *p.frameless;
        if (p.frame) reference(f.asset);
        require(f.layout == "classic" || f.layout == "layered", "Invalid frame layout");
        distance(f.min_width);
        distance(f.height);
        for (int n : f.padding) distance(n);
    }
    static const std::set<std::string_view> slots{
        "preedit_skin", "candidates_skin", "chip_skin", "chip_blue_skin",
        "chip_purple_skin", "chip_orange_skin", "chip_green_skin", "chip_focus_skin"
    };
    for (const auto& [name, part] : p.components) {
        require(slots.count(name), "Invalid component slot");
        reference(part.asset);
        for (int n : part.slice) require(n >= 0 && n <= 2048, "Invalid component slice");
        for (int n : part.padding) require(n >= 0 && n <= 256, "Invalid component padding");
        require(part.opacity >= 0 && part.opacity <= 100, "Invalid component opacity");
    }
    for (const auto& layer : p.layers) {
        identifier(layer.id);
        require(layer.avoid == "none" || layer.avoid == "left" || layer.avoid == "right" ||
                layer.avoid == "top" || layer.avoid == "bottom", "Invalid decoration avoidance");
        require(layer.original_width >= 0 && layer.original_width <= 512, "Invalid plugin layer width");
        require(ids.insert(layer.id).second, "Duplicate layer id");
        reference(layer.asset);
        require(layer.plane == "foreground" || layer.plane == "background", "Invalid plane");
        require(layer.side == "left" || layer.side == "right" || layer.side == "top" ||
                layer.side == "bottom", "Invalid side");
        require(layer.align == "start" || layer.align == "center" || layer.align == "end" ||
                ((layer.side == "top" || layer.side == "bottom") &&
                 (layer.align == "repeat" || layer.align == "space-between" || layer.align == "stretch")),
                "Invalid alignment");
        require(layer.spacing >= 4 && layer.spacing <= 2048 && layer.count >= 2 && layer.count <= 64,
                "Invalid decoration spacing or count");
        require(std::abs(layer.x) <= max_distance && std::abs(layer.y) <= max_distance &&
                std::isfinite(layer.angle) && layer.scale > 0 && layer.scale <= max_edge &&
                layer.opacity >= 0 && layer.opacity <= 1, "Invalid layer transform or opacity");
    }
    if (referenced.size() != p.assets.size()) throw Error(Code::integrity, "Unused original asset");
}

// Reject ambiguous or excessively deep documents while the parser builds the DOM.
Json parse_document(std::string_view bytes) {
    limit(bytes.size() <= max_json_bytes, "Project JSON too large");
    require(!bytes.empty() && bytes.find('\0') == std::string_view::npos, "Invalid JSON bytes");
    std::vector<std::set<std::string>> keys;
    std::size_t events = 0;
    auto guard = [&](int depth, Json::parse_event_t event, Json& value) {
        limit(depth <= 12 && ++events <= 16384, "Project JSON is too complex");
        switch (event) {
            case Json::parse_event_t::object_start: keys.emplace_back(); break;
            case Json::parse_event_t::object_end: keys.pop_back(); break;
            case Json::parse_event_t::key: {
                const auto& key = value.get_ref<const std::string&>();
                limit(key.size() <= 128, "Project key too long");
                require(keys.back().insert(key).second, "Duplicate project key");
                break;
            }
            case Json::parse_event_t::value:
                if (value.is_string()) text_field(value.get_ref<const std::string&>());
                break;
            default: break;
        }
        return true;
    };
    return Json::parse(bytes.begin(), bytes.end(), guard);
}

void fields(const Json& object, std::initializer_list<const char*> names) {
    require(object.is_object() && object.size() == names.size(), "Unexpected project fields");
    for (const auto* name : names) require(object.contains(name), "Missing project field");
}

template<class T>
T integer(const Json& value) {
    require(value.is_number_unsigned(), "Expected nonnegative integer");
    const auto n = value.get<std::uint64_t>();
    require(n <= std::numeric_limits<T>::max(), "Integer out of range");
    return static_cast<T>(n);
}

double number(const Json& value) {
    require(value.is_number(), "Expected number");
    return value.get<double>();
}

Insets read_insets(const Json& v) {
    require(v.is_array() && v.size() == 4, "Expected four edge distances");
    Insets values{};
    for (std::size_t i = 0; i < 4; ++i) values[i] = integer<int>(v[i]);
    return values;
}

Frame read_frame(const Json& data) {
    Frame frame;
    if (data.contains("slice")) frame.slice = read_insets(data.at("slice"));
    if (data.contains("sampling")) {
        fields(data, {"asset", "corner", "padding", "minWidth", "height", "layout", "sampling"});
        const auto& s = data.at("sampling");
        fields(s, {"side", "radius", "mirror"});
        frame.sampling = {integer<int>(s.at("side")), integer<int>(s.at("radius")), s.at("mirror").get<bool>()};
    } else if (frame.slice) {
        fields(data, {"asset", "corner", "padding", "minWidth", "height", "layout", "slice"});
    } else {
        fields(data, {"asset", "corner", "padding", "minWidth", "height", "layout"});
    }
    const auto& c = data.at("corner");
    const auto& pad = data.at("padding");
    require(c.is_array() && c.size() == 4 && pad.is_array() && pad.size() == 4,
            "Expected four corner and padding values");
    frame.asset = data.at("asset").get<std::string>();
    frame.corner = {integer<std::uint32_t>(c[0]), integer<std::uint32_t>(c[1]),
                    integer<std::uint32_t>(c[2]), integer<std::uint32_t>(c[3])};
    for (std::size_t i = 0; i < 4; ++i) frame.padding[i] = integer<int>(pad[i]);
    frame.min_width = integer<int>(data.at("minWidth"));
    frame.height = integer<int>(data.at("height"));
    frame.layout = data.at("layout").get<std::string>();
    return frame;
}

Layer read_layer(const Json& data) {
    auto base = data;
    base.erase("avoid");
    base.erase("spacing");
    base.erase("count");
    base.erase("originalWidth");
    fields(base, {"id", "asset", "plane", "side", "align", "x", "y", "angle", "scale", "opacity"});
    return {data.at("id").get<std::string>(), data.at("asset").get<std::string>(),
            data.at("plane").get<std::string>(), data.at("side").get<std::string>(),
            data.at("align").get<std::string>(), number(data.at("x")), number(data.at("y")),
            number(data.at("angle")), number(data.at("scale")), number(data.at("opacity")),
            data.contains("originalWidth") ? integer<int>(data.at("originalWidth")) : 0, data.value("avoid", "none"),
            data.contains("spacing") ? integer<int>(data.at("spacing")) : 64,
            data.contains("count") ? integer<int>(data.at("count")) : 3};
}
} // namespace

std::string sha256(const Bytes& data) {
    return sha256(data.data(), data.size());
}

std::string sha256(const std::uint8_t* data, std::size_t size) {
    static constexpr std::uint8_t empty = 0;
    if (!size) data = &empty;
    if (!data) throw Error(Code::argument, "Missing digest input");
    return picosha2::hash256_hex_string(data, data + size);
}

bool is_digest(std::string_view value) {
    return value.size() == 64 && std::all_of(value.begin(), value.end(), lower_hex);
}

void validate(const Project& project) {
    check_model(project);
    std::size_t bytes_left = max_total_bytes, pixels_left = max_pixels;
    for (const auto& [key, bytes] : project.assets) {
        limit(bytes.size() <= max_asset_bytes && bytes.size() <= bytes_left, "Asset byte budget exceeded");
        bytes_left -= bytes.size();
        if (sha256(bytes) != key) throw Error(Code::integrity, "Asset digest mismatch");
        const auto image = decode_png(bytes, pixels_left);
        pixels_left -= image.rgba.size() / 4;
        for (const auto& [slot, part] : project.components) {
            if (part.asset != key) continue;
            const auto& cut = part.slice;
            require(image.width <= 2048 && image.height <= 2048 &&
                    unsigned(cut[0] + cut[2]) < image.width &&
                    unsigned(cut[1] + cut[3]) < image.height, "Invalid component image dimensions");
        }
        if (project.frame && project.frame->asset == key) {
            const auto& f = *project.frame;
            if (f.slice) {
                const auto& c = *f.slice;
                for (const auto n : c) require(n >= 0 && n <= 2048, "Invalid plugin slice");
                require(!f.corner.x && !f.corner.y && f.corner.width == image.width &&
                        f.corner.height == image.height && image.width <= 2048 && image.height <= 2048 &&
                        unsigned(c[0] + c[2]) < image.width && unsigned(c[1] + c[3]) < image.height,
                        "Invalid assembled frame dimensions");
            } else {
                check_sample(image, f.corner, f.sampling);
            }
        }
    }
}

std::string serialize(const Project& p) {
    validate(p);
    return encode_validated(p);
}

std::string encode_validated(const Project& p) try {
    auto encode_frame = [](const Frame& f) {
        Json frame;
        const auto& c = f.corner;
        frame = {{"asset", f.asset}, {"corner", {c.x, c.y, c.width, c.height}},
                 {"padding", f.padding}, {"minWidth", f.min_width}, {"height", f.height},
                 {"layout", f.layout}};
        const auto& s = f.sampling;
        if (s.side != Sampling{}.side)
            frame["sampling"] = {{"side", s.side}, {"radius", s.radius}, {"mirror", s.mirror}};
        if (f.slice) frame["slice"] = *f.slice;
        return frame;
    };
    auto layers = Json::array();
    for (const auto& l : p.layers) {
        layers.push_back({{"id", l.id}, {"asset", l.asset}, {"plane", l.plane}, {"side", l.side},
                          {"align", l.align}, {"x", l.x}, {"y", l.y}, {"angle", l.angle},
                          {"scale", l.scale}, {"opacity", l.opacity}});
        if (l.avoid != "none") layers.back()["avoid"] = l.avoid;
        if (l.spacing != 64) layers.back()["spacing"] = l.spacing;
        if (l.count != 3) layers.back()["count"] = l.count;
        if (l.original_width) layers.back()["originalWidth"] = l.original_width;
    }
    Json root = {{"schemaVersion", 1}, {"id", p.id}, {"revision", p.revision},
        {"title", p.title}, {"author", p.author}, {"source", p.source}, {"license", p.license},
        {"style", {{"appearance", p.appearance}, {"colors", p.colors},
                   {"edge", p.edge}, {"chipPadding", p.chip_padding}}},
        {"frame", p.frame ? encode_frame(*p.frame) : Json(nullptr)}, {"layers", std::move(layers)}};
    if (p.skin_version != 1) root["skinVersion"] = p.skin_version;
    if (p.frameless) root["frameless"] = encode_frame(*p.frameless);
    for (const auto& [slot, part] : p.components)
        root["components"][slot] = {{"asset", part.asset}, {"slice", part.slice},
                                   {"padding", part.padding}, {"opacity", part.opacity}};
    if (p.font) root["style"]["font"] = {{"face", p.font->face}, {"mono", p.font->mono}, {"size", p.font->size}};
    if (p.font && !p.font->latin.empty()) root["style"]["font"]["latin"] = p.font->latin;
    if (p.font && !p.font->preedit_face.empty())
        root["style"]["font"]["preeditFace"] = p.font->preedit_face;
    const auto& a = p.options;
    root["style"]["options"] = {
        {"preeditSize", a.preedit_size}, {"preeditGap", a.preedit_gap}, {"columnGap", a.column_gap},
        {"rowHeight", a.row_height}, {"chipHeight", a.chip_height}, {"cardRadius", a.card_radius},
        {"chipRadius", a.chip_radius}, {"preeditPosition", a.preedit_position}, {"backdrop", a.backdrop},
        {"connector", a.connector}, {"branch", a.branch}, {"divider", a.divider}, {"separator", a.separator},
        {"selectedChar", a.selected_char}, {"previewAlt", a.preview_alt}};
    if (a.has_panel_options()) {
        root["style"]["panel"] = {
            {"mode", a.mode}, {"candidateDirection", a.candidate_direction},
            {"itemGap", a.item_gap ? Json(*a.item_gap) : Json(nullptr)},
            {"candidateContainer", a.candidate_container}, {"highlight", a.highlight},
            {"labelFormat", a.label_format}, {"chipBorder", a.chip_border},
            {"chipFill", a.chip_fill}, {"cardBorder", a.card_border}};
    }
    auto bytes = root.dump();
    limit(bytes.size() <= max_json_bytes, "Project JSON too large");
    return bytes;
} catch (const Json::exception&) {
    throw Error(Code::format, "Cannot encode UTF-8 project JSON");
}

Project deserialize(std::string_view json, Assets assets) try {
    auto root = parse_document(json);
    if (integer<std::uint64_t>(root.at("schemaVersion")) != 1)
        throw Error(Code::unsupported, "Unsupported project version");
    Project p;
    if (root.contains("skinVersion")) {
        p.skin_version = integer<int>(root.at("skinVersion"));
        root.erase("skinVersion");
    }
    if (root.contains("frameless")) {
        p.frameless = read_frame(root.at("frameless"));
        root.erase("frameless");
    }
    if (root.contains("components")) {
        const auto& parts = root.at("components");
        require(parts.is_object() && parts.size() <= 8, "Expected at most eight component skins");
        for (const auto& [slot, part] : parts.items()) {
            fields(part, {"asset", "slice", "padding", "opacity"});
            p.components[slot] = {part.at("asset").get<std::string>(), read_insets(part.at("slice")),
                                  read_insets(part.at("padding")), integer<int>(part.at("opacity"))};
        }
        root.erase("components");
    }
    fields(root, {"schemaVersion", "id", "revision", "title", "author", "source", "license",
                  "style", "frame", "layers"});
    p.id = root.at("id").get<std::string>();
    p.revision = integer<std::uint64_t>(root.at("revision"));
    p.title = root.at("title").get<std::string>();
    p.author = root.at("author").get<std::string>();
    p.source = root.at("source").get<std::string>();
    p.license = root.at("license").get<std::string>();
    auto style = root.at("style");
    if (style.contains("options")) {
        const auto& a = style.at("options");
        fields(a, {"preeditSize", "preeditGap", "columnGap", "rowHeight", "chipHeight", "cardRadius",
                   "chipRadius", "preeditPosition", "backdrop", "connector", "branch", "divider", "separator",
                   "selectedChar", "previewAlt"});
        p.options = {number(a.at("preeditSize")), number(a.at("preeditGap")), number(a.at("columnGap")),
                     number(a.at("rowHeight")), number(a.at("chipHeight")), number(a.at("cardRadius")),
                     number(a.at("chipRadius")), a.at("preeditPosition").get<std::string>(),
                     a.at("backdrop").get<std::string>(), a.at("connector").get<std::string>(),
                     a.at("branch").get<std::string>(), a.at("divider").get<std::string>(),
                     a.at("separator").get<std::string>(), a.at("selectedChar").get<std::string>(),
                     a.at("previewAlt").get<std::string>()};
        style.erase("options");
    }
    if (style.contains("panel")) {
        const auto& panel = style.at("panel");
        fields(panel, {"mode", "candidateDirection", "itemGap", "candidateContainer", "highlight",
                       "labelFormat", "chipBorder", "chipFill", "cardBorder"});
        auto& a = p.options;
        a.mode = panel.at("mode").get<std::string>();
        a.candidate_direction = panel.at("candidateDirection").get<std::string>();
        if (!panel.at("itemGap").is_null()) a.item_gap = integer<int>(panel.at("itemGap"));
        a.candidate_container = panel.at("candidateContainer").get<std::string>();
        a.highlight = panel.at("highlight").get<std::string>();
        a.label_format = panel.at("labelFormat").get<std::string>();
        a.chip_border = number(panel.at("chipBorder"));
        a.chip_fill = panel.at("chipFill").get<std::string>();
        a.card_border = number(panel.at("cardBorder"));
        style.erase("panel");
    }
    if (style.contains("font")) {
        fields(style, {"appearance", "colors", "edge", "chipPadding", "font"});
        auto font = style.at("font");
        const auto latin = font.value("latin", "");
        const auto preedit = font.value("preeditFace", "");
        font.erase("latin");
        font.erase("preeditFace");
        fields(font, {"face", "mono", "size"});
        p.font = ThemeFont{font.at("face").get<std::string>(), font.at("mono").get<std::string>(),
                           number(font.at("size")), latin, preedit};
    } else {
        fields(style, {"appearance", "colors", "edge", "chipPadding"});
    }
    p.appearance = style.at("appearance").get<std::string>();
    const auto& colors = style.at("colors");
    require(colors.is_object(), "Expected color map");
    limit(colors.size() <= max_colors, "Too many colors");
    for (const auto& [name, color] : colors.items()) p.colors.emplace(name, color.get<std::string>());
    p.edge = integer<int>(style.at("edge"));
    p.chip_padding = integer<int>(style.at("chipPadding"));
    if (!root.at("frame").is_null()) p.frame = read_frame(root.at("frame"));
    const auto& layers = root.at("layers");
    require(layers.is_array(), "Expected layer list");
    limit(layers.size() <= max_layers, "Too many layers");
    for (const auto& item : layers) p.layers.push_back(read_layer(item));
    p.assets = std::move(assets);
    validate(p);
    return p;
} catch (const Json::exception&) {
    throw Error(Code::format, "Malformed project JSON or incorrect field type");
}

} // namespace studio
