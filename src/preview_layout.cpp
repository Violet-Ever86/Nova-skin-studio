#include "nova_studio.h"
#include "studio.hpp"
#include <nova_ui.h>
#ifdef STUDIO_WITH_NOVA_FX
#include <nova_fx.h>
#endif
#include <nlohmann/json.hpp>

#include <cmath>
#include <memory>

namespace {
using Json = nlohmann::json;

Json rect(NovaUIRect r) {
    return {r.x, r.y, r.width, r.height};
}

struct Measurement {
    ns_measure measure;
    void* user;
    bool failed = false;

    static double width(const char* text, NovaUIFont role, double size, void* data) {
        auto& self = *static_cast<Measurement*>(data);
        if (self.failed) return 0;
        const auto result = self.measure(text, role, size, self.user);
        if (std::isfinite(result) && result >= 0 && result < 1e6) return result;
        self.failed = true;
        return 0;
    }
};

// Keep all backing storage alive until nova-ui's borrowed view has been copied.
struct Sample {
    NovaUICandidate list[5] = {{"1", "我们明天", ""}, {"2", "我们名天", ""}, {"3", "我们明填", ""},
                               {"4", "我们名填", ""}, {"5", "我们明添", ""}};
    NovaUICandidate settings[3] = {{"1", "你好", ""}, {"2", "拟好", ""}, {"3", "你", "nǐ"}};
    NovaUIChoice alts[2] = {{"星河", 1, 57}, {"星光", 1, 43}};
    NovaUIBlock words[4]{};
    int breaks[3] = {4, 6, 8};
    NovaUIContent content{};
    NovaUILayoutOptions options{0, 0, 640, 0, 96.0 / 72.0};

    explicit Sample(int scene, int selected) {
        auto& c = content;
        c.sel_location = -1;
        c.preedit = "";
        if (scene == 8) {
            c.preedit = "已切换至全拼";
        } else if (scene == 4 || scene == 5) {
            c.preedit = scene == 5 ? "nihk" : "";
            c.candidates = scene == 5 ? settings : list;
            c.candidate_count = scene == 5 ? 3 : 5;
            if (selected >= 0 && selected < c.candidate_count) c.highlighted = selected;
        } else {
            const char* titles[] = {"星语", "Nova", "皮肤", "工坊"};
            c.blocks = words;
            c.block_count = scene == 6 ? 4 : scene == 0 ? 1 : 2;
            if (scene == 6) options.max_width = 186;
            options.upward = scene == 3;
            if (scene != 0 && scene != 2) {
                c.letters = scene == 6 ? "xingyupifu" : "xingyu";
                c.cursor = scene == 6 ? 10 : 6;
                c.letter_breaks = breaks;
                c.letter_break_count = scene == 6 ? 3 : 1;
            }
            for (int i = 0; i < c.block_count; ++i) {
                auto& block = words[i];
                block.from = i == 0 ? 0 : 2 * i + 2;
                block.to = 2 * i + 4;
                block.page = block.flags = "";
                block.word = {scene == 0 ? "安" : titles[i], 0, 0};
            }
            if (scene == 6) words[2].corrected = 1;
            int index = selected >= 0 && selected < c.block_count ? selected : 0;
            auto& focus = words[index];
            focus.focused = scene != 7;
            if (scene == 2 || scene == 7) {
                auto& branch = words[scene == 7 ? 1 : index];
                if (scene == 7) {
                    branch.overview = branch.uncertain = 1;
                    alts[0].text = "星语输入法";
                    alts[1].text = "星语皮肤工坊";
                }
                branch.alts = alts;
                branch.alt_count = 2;
            }
        }
    }
};
} // namespace

std::string preview_layout(const studio::Project& project, int scene, int selected, ns_measure measure, void* user) {
    std::unique_ptr<NovaUITheme, decltype(&nova_ui_theme_free)> theme(
        nova_ui_theme_parse(studio::preview_theme(project).c_str()), nova_ui_theme_free);
    if (!theme || *nova_ui_theme_problems(theme.get()))
        throw studio::Error(studio::Code::format, "Invalid preview theme");
    Sample sample(scene, selected);
    Measurement callback{measure, user};
    std::unique_ptr<NovaUILayout, decltype(&nova_ui_layout_free)> layout(
        nova_ui_layout_create_v2(&sample.content, theme.get(), &sample.options, Measurement::width, &callback),
        nova_ui_layout_free);
    if (!layout || callback.failed) throw studio::Error(studio::Code::format, "Cannot measure preview");
    const auto& v = *nova_ui_layout_view(layout.get());
    const auto& r = *nova_ui_layout_regions(layout.get());
    Json display = {{"Panel", rect(r.panel_rect)}, {"Main", rect(r.main_row_rect)},
                    {"Input", rect(r.preedit_rect)}, {"Candidates", rect(r.candidates_rect)}};
#ifdef NOVA_FX_FOCUS_VERSION
    if (auto* focus = nova_ui_layout_focus_box(layout.get())) display["Focus"] = rect(focus->rect);
    if (auto* mark = nova_ui_layout_selected_char_box(layout.get())) display["SelectedCharBox"] = mark - v.boxes;
#endif
    if (r.has_backdrop) display["Backdrop"] = rect(r.backdrop_rect);
    if (r.has_divider) display["Divider"] = {r.divider_left, r.divider_right, r.divider_y};
    for (int i = 0; i < NOVA_COLOR_COUNT; ++i) {
        double rgba[4];
        nova_ui_theme_color(theme.get(), static_cast<NovaUIColor>(i), rgba);
        display["Colors"].push_back({std::lround(255 * rgba[0]), std::lround(255 * rgba[1]),
                                     std::lround(255 * rgba[2]), std::lround(255 * rgba[3])});
    }
    auto boxes = [&](const char* key, const NovaUIBox* data, int count) {
        for (int i = 0; i < count; ++i) {
            const auto& box = data[i];
            display[key].push_back({{"Rect", rect(box.rect)}, {"Radius", box.radius}, {"Color", box.color}});
        }
    };
    boxes("Links", v.links, v.link_count);
    boxes("Boxes", v.boxes, v.box_count);
    for (int i = 0; i < v.path_count; ++i) {
        const auto& p = v.path[i];
        display["Path"].push_back({p.kind, p.x, p.y, p.c1x, p.c1y, p.c2x, p.c2y});
    }
    for (int i = 0; i < v.run_count; ++i) {
        const auto& a = v.runs[i];
        display["Runs"].push_back({{"Text", a.text}, {"Font", a.font}, {"Size", a.font_size},
            {"Color", a.color}, {"Start", a.hl_start}, {"End", a.hl_end}, {"Highlight", a.hl_color},
            {"X", a.x}, {"Baseline", a.baseline}});
    }
    for (int i = 0; i < v.hit_count; ++i) {
        const auto& h = v.hits[i];
        display["Hits"].push_back({{"Rect", rect(h.rect)}, {"Action", h.action}, {"Value", h.value}});
    }
    return display.dump();
}
