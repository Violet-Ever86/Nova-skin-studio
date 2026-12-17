// Compare the editor's plans against the same upstream library used by the preview.
#include "core/layout.hpp"
#include "studio.hpp"
#include <nova_skin.h>
#include <nlohmann/json.hpp>
#include <zip.h>

#include <algorithm>
#include <cmath>
#include <fstream>
#include <iostream>
#include <memory>

namespace {
using Json = nlohmann::json;
using Quad = std::array<double, 4>;

void require(bool ok, const std::string& what) {
    if (!ok) throw std::runtime_error(what);
}

studio::Files load(const std::string& profile) {
    std::unique_ptr<zip_t, decltype(&zip_discard)> archive(
        zip_open((profile + ".novaplugin").c_str(), ZIP_RDONLY | ZIP_CHECKCONS, nullptr), zip_discard);
    require(archive != nullptr, profile + " archive");
    studio::Files files;
    const auto count = zip_get_num_entries(archive.get(), 0);
    for (zip_int64_t i = 0; i < count; ++i) {
        zip_stat_t stat{};
        require(zip_stat_index(archive.get(), i, 0, &stat) == 0 && stat.size <= (8u << 20), profile + " entry");
        std::unique_ptr<zip_file_t, decltype(&zip_fclose)> file(
            zip_fopen_index(archive.get(), i, 0), zip_fclose);
        studio::Bytes bytes(static_cast<std::size_t>(stat.size));
        require(file && zip_fread(file.get(), bytes.data(), stat.size) == static_cast<zip_int64_t>(stat.size)
                && files.emplace(stat.name, std::move(bytes)).second, profile + " read");
    }
    return files;
}

std::string yaml(const studio::Files& files, const char* name) {
    const auto& bytes = files.at(name);
    return {bytes.begin(), bytes.end()};
}

NovaUIRect rect(const Json& edges) {
    const auto [l, t, r, b] = edges.get<Quad>();
    return {l, t, r-l, b-t};
}

Quad bounds(NovaUIRect r) {
    return {r.x, r.y, r.x + r.width, r.y + r.height};
}

auto parse(const std::string& text) {
    char error[256]{};
    std::unique_ptr<NovaSkinSpec, decltype(&nova_skin_spec_free)> spec(
        nova_skin_spec_parse(text.c_str(), error, sizeof(error)), nova_skin_spec_free);
    require(spec != nullptr, std::string("skin.yaml ") + error);
    return spec;
}

auto arrange(const NovaSkinSpec* spec, const std::vector<NovaSkinImageSize>& sizes,
             const NovaUIRegions& regions) {
    std::unique_ptr<NovaSkinPlanHandle, decltype(&nova_skin_plan_free)> handle(
        nova_skin_arrange(spec, sizes.data(), static_cast<int>(sizes.size()), &regions), nova_skin_plan_free);
    require(handle && nova_skin_plan_view(handle.get()), "nova_skin_arrange");
    return handle;
}

// Replace only the fixture's top-level parameters, retaining the actual image and decoration fields.
std::string variant(std::string skin, const std::string& wrap, const Json& options) {
    auto set = [&](const std::string& key, const std::string& value) {
        const auto pos = skin.find("\n" + key + ":");
        const auto line = "\n" + key + ": " + value;
        if (pos == std::string::npos) skin.insert(skin.find('\n'), line);
        else skin.replace(pos, skin.find('\n', pos + 1) - pos, line);
    };
    set("wrap", wrap);
    for (const auto& [field, value] : options.items()) set(field, value.dump());
    return skin;
}

void compare(const Json& data, const Json& expected, const NovaSkinPlan& plan, const NovaUIRegions& regions,
             const std::vector<NovaSkinImageSize>& sizes, const std::string& label) {
    require(bounds(plan.frame_rect) == expected.at("frame").get<Quad>(), label + " frame");
    const auto x = expected.at("cutsX").get<Quad>(), y = expected.at("cutsY").get<Quad>();
    const auto src = data.at("sourceCuts").get<Quad>();
    Quad extra{};
    int i = 0;
    auto command = [&](int image, Quad source, Quad dest) {
        require(i < plan.cmd_count, label + " missing command");
        const auto& cmd = plan.cmds[i++];
        require(cmd.image_index == image && cmd.is_frame_patch == (image == 0) && cmd.opacity == 1 &&
                bounds(cmd.src_rect) == source && bounds(cmd.dst_rect) == dest,
                label + " command " + std::to_string(i));
        extra[0] = std::max(extra[0], -dest[0]);
        extra[1] = std::max(extra[1], -dest[1]);
        extra[2] = std::max(extra[2], dest[2] - regions.panel_rect.width);
        extra[3] = std::max(extra[3], dest[3] - regions.panel_rect.height);
    };
    for (const auto& item : data.at("drawOrder")) {
        if (item == "frame") {
            for (int row = 0; row < 3; ++row)
                for (int col = 0; col < 3; ++col)
                    command(0, {src[col], src[row], src[col+1], src[row+1]},
                               {x[col], y[row], x[col+1], y[row+1]});
        } else if (sizes.size() > 1) {
            const auto layer = item.get<int>();
            const auto size = sizes.at(layer);
            command(layer, {0, 0, double(size.width), double(size.height)},
                    expected.at("layers").at(layer-1).get<Quad>());
        }
    }
    const auto e = plan.extra;
    require(i == plan.cmd_count && extra == Quad{e.left, e.top, e.right, e.bottom}, label + " count/insets");
}

// Fixed advance per UTF-8 code point keeps the v2 smoke test independent of installed fonts.
double measure(const char* text, NovaUIFont, double size, void*) {
    int count = 0;
    for (; *text; ++text) if ((*text & 0xc0) != 0x80) ++count;
    return count * size * 0.5;
}

int layout(const NovaUITheme* theme, const std::string& skin, const std::vector<NovaSkinImageSize>& sizes) {
    int checks = 0;
    NovaUICandidate candidates[] = {{"1", "青", ""}, {"2", "清", ""}};
    NovaUIChoice alts[] = {{"青色边框候选栏", 0, 0}, {"清", 0, 0}};
    NovaUIBlock blocks[3]{};
    for (int i = 0; i < 3; ++i) {
        blocks[i].from = 2*i;
        blocks[i].to = 2*i+2;
        blocks[i].word.text = "青边示例";
        blocks[i].page = blocks[i].flags = "";
    }
    const auto spec = parse(variant(skin, "main_row", Json::object()));
    enum Scene { status, vertical, horizontal, tree, prediction, long_preedit };
    for (Scene scene : {status, vertical, horizontal, tree, prediction, long_preedit}) {
        NovaUIContent input{};
        input.sel_location = -1;
        input.preedit = scene == status ? "中文" : "qingbian";
        if (scene == tree || scene == prediction) {
            input.preedit = "";
            input.letters = "qingbian";
            input.cursor = 6;
            input.blocks = blocks;
            input.block_count = 3;
        } else if (scene != status) {
            if (scene == long_preedit) input.preedit = "qingbianqingbianqingbian";
            input.candidates = candidates;
            input.candidate_count = 2;
        }
        for (int up : {0, 1}) {
            // Only the outermost tier can put its alternatives entirely outside the main row.
            const int focus = scene == prediction ? 1 : (up ? 0 : 2);
            for (int i = 0; i < 3; ++i) {
                blocks[i].alts = i == focus ? alts : nullptr;
                blocks[i].alt_count = i == focus ? 2 : 0;
                blocks[i].focused = scene == tree && i == focus;
                blocks[i].overview = scene == prediction && i == focus;
            }
            const bool narrow = input.block_count || scene == long_preedit;
            NovaUILayoutOptions opt{scene == horizontal, 0, narrow ? 112.0 : 240.0, up, 96.0/72.0};
            std::unique_ptr<NovaUILayout, decltype(&nova_ui_layout_free)> owner(
                nova_ui_layout_create_v2(&input, theme, &opt, measure, nullptr), nova_ui_layout_free);
            require(owner != nullptr, "v2 layout");
            const auto* v = nova_ui_layout_view(owner.get());
            const auto* r = nova_ui_layout_regions(owner.get());
            const std::string label = std::to_string(scene) + " up=" + std::to_string(up);
            require(v && r && v->run_count && r->has_backdrop && r->upward == up &&
                    r->has_blocks == (input.block_count > 0) &&
                    bounds(r->backdrop_rect) == bounds(r->panel_rect), "v2 regions");
            if (scene == status) require(v->hit_count == 0 && v->runs[0].font_size == 20, "status scale");
            else require(v->hit_count >= 2 && r->has_preedit, "v2 candidate hits");
            if (scene == vertical || scene == horizontal)
                require((v->hits[0].rect.y == v->hits[1].rect.y) == (scene == horizontal), "list " + label);
            if (scene == long_preedit) require(r->preedit_rect.height > 30, "preedit wrap " + label);
            if (input.block_count) {
                const auto main = r->main_row_rect;
                require(main.width < r->panel_rect.width && main.height > 3 * 32, "wide alternatives " + label);
                require((main.height < r->panel_rect.height) == (scene == tree) &&
                        (main.y > 0) == (scene == tree && up), "main row " + label);
            } else require(bounds(r->main_row_rect) == bounds(r->panel_rect), "main row fallback");
            const auto handle = arrange(spec.get(), sizes, *r);
            const auto frame = nova_skin_plan_view(handle.get())->frame_rect;
            const auto anchor = r->main_row_rect;
            require(frame.x == anchor.x - 8 && frame.y == anchor.y - 8 &&
                    frame.width == anchor.width + 16 && frame.height == anchor.height + 16, "v2 frame");
            ++checks;
        }
    }
    return checks;
}

void decorations() {
    const char* names[] = {"repeat", "space-between", "stretch"};
    for (int i = 0; i < 3; ++i) {
        for (int side : {2, 3}) {
            const auto spec = parse(std::string("version: 1\nframe: frame.png\nslice: [2,2,2,2]\n") +
                "frame_padding: [0,0,0,0]\ndecorations:\n  - {image: strip.png, side: " +
                (side == 2 ? "top" : "bottom") + ", mode: " + names[i] +
                ", width: 16, x: 3, y: -2, spacing: 7, count: 6}\n");
            for (double width : {10., 16., 31., 64., 127., 2048.}) {
                NovaUIRegions regions{};
                regions.panel_rect = {0, 0, width, 40};
                auto owner = arrange(spec.get(), {{8, 8}, {32, 24}}, regions);
                const auto& plan = *nova_skin_plan_view(owner.get());
                auto [x, y, w, h, step, copies] = studio::decoration_plan(
                    {0, 0, width, 40, 32, 24, 0, .5, 3, -2, double(side), 3. + i, 7, 6});
                int drawn = 0;
                for (int j = 0; j < plan.cmd_count; ++j) {
                    const auto& cmd = plan.cmds[j];
                    if (cmd.is_frame_patch) continue;
                    const auto dst = cmd.dst_rect;
                    require(std::abs(dst.x - (x + drawn * step)) < 1e-8 && dst.y == y &&
                            dst.width == w && dst.height == h, names[i]);
                    ++drawn;
                }
                require(drawn == copies, std::string(names[i]) + " copy count");
            }
        }
    }
}

void run() {
    decorations();
    std::ifstream stream("cases.json");
    const auto data = Json::parse(stream);
    const auto base = load("base");
    require(!base.count("skin.yaml"), "base must not start image work");
    const auto text = yaml(base, "theme.yaml");
    std::unique_ptr<NovaUITheme, decltype(&nova_ui_theme_free)> theme(
        nova_ui_theme_parse(text.c_str()), nova_ui_theme_free);
    require(theme && !*nova_ui_theme_problems(theme.get()), "theme.yaml");
    int plans = 0, commands = 0, layouts = 0;
    for (std::string profile : {"frame", "layered"}) {
        const auto files = load(profile);
        require(yaml(files, "theme.yaml") == text, "base theme mismatch");
        const auto skin = yaml(files, "skin.yaml");
        const auto original = parse(skin);
        const int count = nova_skin_spec_image_count(original.get());
        require(count == (profile == "frame" ? 1 : 7), profile + " image count");
        require(nova_skin_spec_decoration_count(original.get()) == count - 1, profile + " layer count");
        if (profile == "layered") {
            NovaSkinDecorationInfo first{};
            require(nova_skin_spec_decoration(original.get(), 0, &first) &&
                    first.avoid == NOVA_SKIN_AVOID_LEFT, "left avoidance metadata");
        }
        std::vector<NovaSkinImageSize> sizes;
        for (int i = 0; i < count; ++i) {
            const std::string name = nova_skin_spec_image_name(original.get(), i);
            require(name == (i ? "layer-" + std::to_string(i) + ".png" : "frame.png"), profile + " image order");
            const auto image = studio::decode_png(files.at(name));
            sizes.push_back({int(image.width), int(image.height)});
        }
        for (const auto& row : data.at("cases")) {
            const auto id = row.at("id").get<std::string>();
            NovaUIRegions regions{};
            regions.panel_rect = rect(row.at("panel"));
            regions.has_blocks = !row.at("blocks").empty();
            regions.main_row_rect = regions.has_blocks ? rect(row.at("mainRow")) : regions.panel_rect;
            regions.upward = id == "upward";
            for (const auto& [wrap, expected] : row.at("expect").items()) {
                if (id == "status-logo") {
                    require(expected.is_null(), "independent logo");
                    continue;
                }
                const auto spec = parse(variant(skin, wrap, row.at("overrides")));
                const auto handle = arrange(spec.get(), sizes, regions);
                const auto& plan = *nova_skin_plan_view(handle.get());
                compare(data, expected, plan, regions, sizes, profile + " " + id + " " + wrap);
                ++plans;
                commands += plan.cmd_count;
            }
        }
        layouts += layout(theme.get(), skin, sizes);
    }
    require(plans == 56 && commands == 672 && layouts == 24, "fixture coverage");
    std::cout << plans << " fixed plans, " << commands << " commands, " << layouts << " v2 layout checks\n";
}
} // namespace

int main() {
    try { run(); }
    catch (const std::exception& e) { std::cerr << e.what() << '\n'; return 1; }
}
