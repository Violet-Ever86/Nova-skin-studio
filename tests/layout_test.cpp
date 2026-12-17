#include "core/layout.hpp"
#include "studio.hpp"

#include <nlohmann/json.hpp>

#include <cmath>
#include <fstream>
#include <iostream>
#include <limits>

namespace {
using namespace studio;
using Json = nlohmann::json;
using Quad = std::array<double, 4>;

void require(bool ok, const std::string& message) {
    if (!ok) throw std::runtime_error(message);
}

void check_fixtures() {
    std::ifstream in(std::filesystem::u8path(STUDIO_FIXTURES) / "cases.json");
    const Json cases = Json::parse(in);
    const auto source = cases.at("sourceCuts").get<Quad>();
    const double first = source[1] - source[0], last = source[3] - source[2];
    require(cases.at("layouts").size() == 6, "Expected six grid-lamp layouts");
    for (const auto& row : cases.at("layouts")) {
        const auto id = row.at("id").get<std::string>();
        const auto content = row.at("content").get<std::array<double, 2>>();
        const auto options = row.value("override", Json::object());
        const auto& expected = row.at("expected");
        const auto pad = options.value("padding", Quad{8, 8, 8, 8});
        double top = 0, width = content[0], height = content[1];
        if (options.value("layout", "classic") == "layered") {
            // Host supplies the main row, leaving the wider pinned row alone.
            const auto focus = row.at("hits").at(0).at("rect").get<Quad>();
            top = focus[1] - 8;
            width = focus[2] + 8;
            height = focus[3] + 8 - top;
        }
        const auto f = frame_plan({0, top, width, height, pad[0], pad[1], pad[2], pad[3],
                                   options.value("min_width", 120.0),
                                   options.value("frame_height", 0.0), first, first, last, last});
        require(Quad{f[0], f[4], f[3], f[7]} == expected.at("frame").get<Quad>(), id + " frame");
        require(Quad{f[0], f[1], f[2], f[3]} == expected.at("cutsX").get<Quad>(), id + " cutsX");
        require(Quad{f[4], f[5], f[6], f[7]} == expected.at("cutsY").get<Quad>(), id + " cutsY");
        auto check_layer = [&](const char* name, double w, double h, double angle, double scale) {
            const auto b = layer_plan({f[0], f[4], f[3] - f[0], f[7] - f[4],
                                       w, h, angle, scale, 12, 0, 1, 1});
            require(Quad{b[0], b[1], b[0] + b[2], b[1] + b[3]} == expected.at(name).get<Quad>(),
                    id + " " + name);
        };
        check_layer("glow", 16, 16, 0, 1);
        check_layer("lamp", 6, 8, 90, 2);
    }
}

void check_appearance() {
    std::ifstream stream(std::filesystem::u8path(STUDIO_FIXTURES).parent_path() / "appearance-v1" / "cases.json");
    const auto data = Json::parse(stream);
    const LayerInput layers[] = {
        {0,0,0,0,12,9, 0,1,-9,-6,0,0}, {0,0,0,0,12,12,0,1,-9,-6,0,0},
        {0,0,0,0,24,18,0,1,11,-7,1,0}, {0,0,0,0,24,24,0,1,11,-7,1,0},
        {0,0,0,0,11,8, 0,1,-8,7,1,2},  {0,0,0,0,11,11,0,1,-8,7,1,2}
    };
    for (const auto& row : data.at("cases")) {
        const auto id = row.at("id").get<std::string>();
        const auto& opts = row.at("overrides");
        const auto pad = opts.at("frame_padding").get<Quad>();
        for (const auto& [wrap, expected] : row.at("expect").items()) {
            if (id == "status-logo") { require(expected.is_null(), id); continue; }
            const auto& region = wrap == "main_row" && !row.at("mainRow").is_null() ? row.at("mainRow") : row.at("panel");
            const auto a = region.get<Quad>();
            const auto f = frame_plan({a[0], a[1], a[2]-a[0], a[3]-a[1], pad[0], pad[1], pad[2], pad[3],
                                      opts.at("min_width").get<double>(), opts.at("frame_height").get<double>(), 8,8,8,8});
            require(Quad{f[0], f[1], f[2], f[3]} == expected.at("cutsX").get<Quad>() &&
                    Quad{f[4], f[5], f[6], f[7]} == expected.at("cutsY").get<Quad>(), id + " cuts " + wrap);
            std::size_t index = 0;
            for (auto layer : layers) {
                layer[0] = f[0]; layer[1] = f[4]; layer[2] = f[3]-f[0]; layer[3] = f[7]-f[4];
                const auto b = layer_plan(layer);
                require(Quad{b[0], b[1], b[0]+b[2], b[1]+b[3]} ==
                        expected.at("layers").at(index++).get<Quad>(), id + " decoration " + wrap);
            }
        }
    }
}

void check_frames() {
    FrameInput frame{10, 20, 8, 10, 2, 6, 4, 2, 0, 21, 2, 3, 6, 5};
    require(frame_plan(frame) == FrameCuts{8, 10, 16, 22, 12, 15, 28, 33}, "Biased padding");
    frame[9] = 4;
    require(frame_plan(frame) == FrameCuts{8, 10, 16, 22, 14, 17, 27, 32}, "Protect insets");
    frame[5] = frame[7] = 0;
    frame[9] = 15;
    require(frame_plan(frame) == FrameCuts{8, 10, 16, 22, 18, 21, 28, 33}, "Odd unit below");
    frame[5] = 4;
    frame[9] = 26;
    require(frame_plan(frame)[4] == 4, "Only top gets extra");
    require(frame_plan({0, 0, 4, 8, 0, 0, 0, 0, 0, 0, 3, 3, 9, 9}) ==
            FrameCuts{0, 1, 1, 4, 0, 2, 2, 8}, "Unequal slices on tiny frame");
    require(frame_plan({0.5, 0.25, 4, 8}) == FrameCuts{0.5, 0.5, 4.5, 4.5, 0.25, 0.25, 8.25, 8.25},
            "Plain frame");
}

void check_layers() {
    require(layer_plan({2, 4, 12, 20, 2, 4, -90, 1.5, -0.5, 0.25, 0, 2}) ==
            LayerBounds{1.5, 21.25, 6, 3}, "Left end, negative angle and fractional transform");
    require(layer_plan({2, 4, 12, 20, 2, 4, 540, 1, 0, 0, 2, 1}) ==
            LayerBounds{7, 4, 2, 4}, "Top center, multiple turns");
    require(layer_plan({2, 4, 12, 20, 2, 4, 0, 1, 0, 0, 3, 0}) ==
            LayerBounds{2, 20, 2, 4}, "Bottom start");
    const auto box = layer_plan({0, 0, 12, 20, 2, 4, 112.5, 1, 0, 0, 1, 2});
    const double c = std::sqrt(2 - std::sqrt(2.0)) / 2, s = std::sqrt(1 - c * c);
    require(std::abs(box[2] - (2 * c + 4 * s)) < 1e-12 &&
            std::abs(box[3] - (4 * c + 2 * s)) < 1e-12 &&
            std::abs(box[0] + box[2] - 12) < 1e-12 && std::abs(box[1] + box[3] - 20) < 1e-12,
            "Oblique rotation");
}

template<class F>
void rejects(F operation) {
    try {
        operation();
    } catch (const Error& e) {
        if (e.code == Code::argument) return;
        throw;
    }
    throw std::runtime_error("Invalid layout accepted");
}

void check_invalid() {
    rejects([] { decoration_plan({0, 0, 100, 20, 16, 12, 0, 1, 0, 0, 0, 3, 64, 3}); });
    rejects([] { decoration_plan({0, 0, 100, 20, 16, 12, 0, 1, 0, 0, 2, 3, 0, 3}); });
    rejects([] { decoration_plan({0, 0, 100, 20, 16, 12, 0, 1, 0, 0, 2, 4, 64, 65}); });
    const auto inf = std::numeric_limits<double>::infinity();
    const auto nan = std::numeric_limits<double>::quiet_NaN();
    rejects([] { frame_plan({0, 0, 0, 1}); });
    rejects([] { frame_plan({0, 0, 1, 1, -2}); });
    rejects([] { frame_plan({0, 0, 1, 1, 0, 0, 0, 0, 65537}); });
    rejects([&] { frame_plan({0, 0, 1, 1, 0, 0, 0, 0, 0, 0, inf}); });
    rejects([&] { layer_plan({0, 0, 1, 1, 1, 1, nan, 1}); });
    rejects([] { layer_plan({0, 0, 1, 1, 1, 1, 0, 0}); });
    rejects([] { layer_plan({0, 0, 1, 1, 8192, 8192, 0, 1}); });
    rejects([] { layer_plan({0, 0, 1, 1, 1, 1, 0, 1, 0, 0, 0.5, 0}); });
    rejects([] { layer_plan({0, 0, 1, 1, 1, 1, 0, 1, 0, 0, 2, 3}); });
}
} // namespace

int main() try {
    check_fixtures();
    check_appearance();
    check_frames();
    check_layers();
    check_invalid();
    return 0;
} catch (const std::exception& error) {
    std::cerr << error.what() << '\n';
    return 1;
}
