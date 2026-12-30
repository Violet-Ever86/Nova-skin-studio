#include "nova_studio.h"
#include "studio.hpp"
#include <nova_ui.h>
#include <nova_skin.h>
#ifdef STUDIO_WITH_NOVA_FX
#include <nova_fx.h>
#endif
#include <nlohmann/json.hpp>

#include <cmath>
#include <memory>
#include <map>
#include <vector>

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
    NovaUIChoice alts[4] = {{"星河", 1, 57}, {"星光", 1, 43}};
    NovaUIBlock words[5]{};
    std::string letters;
    std::vector<int> syllables;
    int breaks[3] = {4, 6, 8};
    NovaUIContent content{};
    NovaUILayoutOptions options{0, 0, 640, 0, 96.0 / 72.0};

    void panel(int scene, int selected, int alternative) {
        // Spaces delimit syllables for nova-ui. Block offsets and the caret
        // address the compact spelling, as they do in an assembled tree.
        struct Term { const char* pinyin; const char* choices[4]; };
        static const Term weekend[] = {
            {"zhou mo", {"周末", "周沫", "周茉", "周墨"}},
            {"yi qi", {"一起", "一期", "一齐", "仪器"}},
            {"qu", {"去", "取", "区", "曲"}},
            {"da li", {"大理", "打理", "大力", "大礼"}},
            {"ba", {"吧", "巴", "八", "把"}},
        };
        static const Term market[] = {
            {"yi qi", {"一起", "一期", "一齐", "仪器"}},
            {"qu", {"去", "取", "区", "曲"}},
            {"hua shi", {"花市", "画室", "花式", "化石"}},
        };
        auto& c = content;
        const auto* terms = scene == 10 ? market : weekend;
        if (scene == 10) c.preedit = "周六 15:30，";
        c.blocks = words;
        c.block_count = scene == 10 ? 3 : scene == 2 || scene == 3 || scene == 13 ? 2 : 5;
        if (scene == 6) options.max_width = 168;
        options.upward = scene == 3 || scene == 12;
        const int index = selected >= 0 && selected < c.block_count ? selected : 0;
        for (int i = 0; i < c.block_count; ++i) {
            auto& block = words[i];
            block.from = static_cast<int>(letters.size());
            if (i > 0) syllables.push_back(block.from);
            for (const char* p = terms[i].pinyin; *p; ++p) {
                if (*p == ' ') syllables.push_back(static_cast<int>(letters.size()));
                else letters += *p;
            }
            block.to = static_cast<int>(letters.size());
            block.page = block.flags = "";
            block.word = {terms[i].choices[0], 0, 0};
            if (scene == 9 || scene == 12) {
                // Keep all five tones visible when the focus moves.
                const int state = (i - index + 5) % 5;
                block.corrected = state == 1;
                block.uncertain = state == 2;
                block.pinned = state == 3;
            } else if (scene == 6 && i == 2) block.corrected = 1;
        }
        auto& focus = words[index];
        focus.focused = 1;
        c.letters = letters.c_str();
        c.cursor = focus.to;
        c.letter_breaks = syllables.data();
        c.letter_break_count = static_cast<int>(syllables.size());
        if (scene == 11) focus.selected_char = 1;
        if (scene == 1 || scene == 13) return;
        const int shares[] = {64, 16, 12, 8};
        for (int i = 0; i < 4; ++i) alts[i] = {terms[index].choices[i], 1, shares[i]};
        focus.alts = alts;
        focus.alt_count = 4;
        focus.has_current = 1;
        focus.current = alternative ? alternative : 1;
        focus.word = alts[focus.current - 1];
    }

    explicit Sample(int scene, int selected, int alternative, bool enhanced) {
        auto& c = content;
        c.sel_location = -1;
        c.preedit = "";
        if (scene >= 9 || (enhanced && (scene == 1 || scene == 2 || scene == 3 || scene == 6))) {
            panel(scene, selected, alternative);
        } else if (scene == 8) {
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
#ifdef NOVA_SKIN_Z_COMPONENT_BG
// Use the same parser and arranger as the runtime. Only integer metadata
// crosses the bridge; the caller keeps its decoded image cache during drags.
void add_components(Json& display, const NovaUIRegions& regions, const NovaUIChipRegion* chips,
                    int chip_count, const ns_preview_component* parts, uint32_t count) {
    if (!count) return;
    static const char* names[] = {"preedit_skin", "candidates_skin", "chip_skin", "chip_blue_skin",
        "chip_purple_skin", "chip_orange_skin", "chip_green_skin", "chip_focus_skin"};
    std::string yaml = "version: 2\n";
    std::map<std::string, const ns_preview_component*> sources;
    for (uint32_t i = 0; i < count; ++i) {
        const auto& p = parts[i];
        if (p.slot < 0 || p.slot >= 8 || p.image < 0 || p.image >= 8)
            throw studio::Error(studio::Code::argument, "Invalid preview slot");
        const auto file = "asset" + std::to_string(p.image) + ".png";
        const auto* source = sources.emplace(file, &p).first->second;
        if (source->width != p.width || source->height != p.height)
            throw studio::Error(studio::Code::argument, "Inconsistent preview image");
        yaml += names[p.slot];
        yaml += ": {image: " + file + ", slice: " + Json(p.slice).dump() +
                ", padding: " + Json(p.padding).dump() + ", opacity: " + std::to_string(p.opacity) + "}\n";
    }
    char problem[256]{};
    std::unique_ptr<NovaSkinSpec, decltype(&nova_skin_spec_free)> spec(
        nova_skin_spec_parse(yaml.c_str(), problem, sizeof problem), nova_skin_spec_free);
    if (!spec) throw studio::Error(studio::Code::format, problem);
    std::vector<NovaSkinImageSize> sizes;
    std::vector<int> ids;
    for (int i = 0; i < nova_skin_spec_image_count(spec.get()); ++i) {
        const auto& p = *sources.at(nova_skin_spec_image_name(spec.get(), i));
        sizes.push_back({p.width, p.height});
        ids.push_back(p.image);
    }
    std::unique_ptr<NovaSkinPlanHandle, decltype(&nova_skin_plan_free)> handle(
        nova_skin_arrange_v2(spec.get(), sizes.data(), static_cast<int>(sizes.size()), &regions, chips, chip_count),
        nova_skin_plan_free);
    if (!handle) throw studio::Error(studio::Code::format, "Invalid preview component geometry");
    const auto& plan = *nova_skin_plan_view(handle.get());
    display["Replaces"] = plan.replaces;
    for (int i = 0; i < plan.cmd_count; ++i) {
        const auto& cmd = plan.cmds[i];
        if (cmd.z_layer != NOVA_SKIN_Z_COMPONENT_BG) continue;
        display["Patches"].push_back({{"Image", ids.at(cmd.image_index)}, {"Source", rect(cmd.src_rect)},
            {"Destination", rect(cmd.dst_rect)}, {"Opacity", cmd.opacity}});
    }
}
#endif
} // namespace

std::string preview_layout(const studio::Project& project, int scene, int selected, int alternative, bool enhanced,
                           const ns_preview_component* parts, uint32_t count, ns_measure measure, void* user) {
    std::unique_ptr<NovaUITheme, decltype(&nova_ui_theme_free)> theme(
        nova_ui_theme_parse(studio::preview_theme(project).c_str()), nova_ui_theme_free);
    if (!theme || *nova_ui_theme_problems(theme.get()))
        throw studio::Error(studio::Code::format, "Invalid preview theme");
    Sample sample(scene, selected, alternative, enhanced || count != 0 || project.options.has_panel_options());
    Measurement callback{measure, user};
    std::unique_ptr<NovaUILayout, decltype(&nova_ui_layout_free)> layout(
        nova_ui_layout_create_v2(&sample.content, theme.get(), &sample.options, Measurement::width, &callback),
        nova_ui_layout_free);
    if (!layout || callback.failed) throw studio::Error(studio::Code::format, "Cannot measure preview");
    const auto& v = *nova_ui_layout_view(layout.get());
    const auto& r = *nova_ui_layout_regions(layout.get());
    Json display = {{"Panel", rect(r.panel_rect)}, {"Main", rect(r.main_row_rect)},
                    {"Input", rect(r.preedit_rect)}, {"Candidates", rect(r.candidates_rect)}};
    display["Upward"] = r.upward != 0;
    // Theme checks concern semantic colours. Foreground art is checked in
    // the WPF review window, where the actual decoded artwork is available.
    if (const auto* advice = nova_ui_theme_check(theme.get()); advice && *advice)
        display["ThemeAdvice"] = advice;
#ifdef NOVA_SKIN_Z_COMPONENT_BG
    display["V2"] = true;
    if (r.has_candidate_list) display["CandidateList"] = rect(r.candidate_list_rect);
    int chip_count = 0;
    const auto* chips = nova_ui_layout_chips(layout.get(), &chip_count);
    for (int i = 0; i < chip_count; ++i) {
        const auto& chip = chips[i];
        display["Chips"].push_back({{"Rect", rect(chip.rect)}, {"Tone", chip.tone},
            {"Focused", chip.focused != 0}, {"Pinned", chip.pinned != 0}});
        if (chip.focused) display["Focus"] = rect(chip.rect);
    }
    add_components(display, r, chips, chip_count, parts, count);
#else
    (void)parts; (void)count;
#endif
#ifdef NOVA_FX_FOCUS_VERSION
    if (auto* focus = nova_ui_layout_focus_box(layout.get())) display["Focus"] = rect(focus->rect);
    if (auto* mark = nova_ui_layout_selected_char_box(layout.get())) display["SelectedCharBox"] = mark - v.boxes;
#endif
#ifdef NOVA_FX_TARGET_VERSION
    if (auto* current = nova_ui_layout_current_rect(layout.get())) display["CurrentItem"] = rect(*current);
#endif
    if (r.has_backdrop) display["Backdrop"] = rect(r.backdrop_rect);
    if (r.has_divider) display["Divider"] = {r.divider_left, r.divider_right, r.divider_y};
    for (int i = 0; i < NOVA_COLOR_COUNT; ++i) {
        double rgba[4];
        nova_ui_theme_color(theme.get(), static_cast<NovaUIColor>(i), rgba);
        display["Colors"].push_back({std::lround(255 * rgba[0]), std::lround(255 * rgba[1]),
                                     std::lround(255 * rgba[2]), std::lround(255 * rgba[3])});
    }
    auto boxes = [&](const char* key, const NovaUIBox* data, int size, const int* roles = nullptr) {
        for (int i = 0; i < size; ++i) {
            const auto& box = data[i];
            display[key].push_back({{"Rect", rect(box.rect)}, {"Radius", box.radius}, {"Color", box.color},
                                    {"Role", roles ? roles[i] : 0}});
        }
    };
    boxes("Links", v.links, v.link_count);
#ifdef NOVA_SKIN_Z_COMPONENT_BG
    boxes("Boxes", v.boxes, v.box_count, v.box_roles);
    boxes("Tints", v.tint_boxes, v.tint_box_count);
    for (int i = 0; i < v.stroke_count; ++i) {
        const auto& b = v.strokes[i];
        display["Strokes"].push_back({{"Rect", rect(b.rect)}, {"Radius", b.radius},
                                      {"Color", b.color}, {"Width", b.width}});
    }
#else
    boxes("Boxes", v.boxes, v.box_count);
#endif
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
        if (h.action == NOVA_ACTION_SELECT && h.value == sample.content.highlighted && !display.contains("Focus"))
            display["Focus"] = rect(h.rect);
        display["Hits"].push_back({{"Rect", rect(h.rect)}, {"Action", h.action}, {"Value", h.value}});
    }
    return display.dump();
}
