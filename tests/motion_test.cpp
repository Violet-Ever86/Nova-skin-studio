#include "core/motion.hpp"

#include <iostream>

namespace {
using namespace studio;
using namespace studio::motion;
constexpr std::uint16_t forever = 0;

void require(bool ok, const char* message) {
    if (!ok) throw std::runtime_error(message);
}

template<class F>
void rejects(Code code, F operation) {
    try {
        operation();
    } catch (const Error& e) {
        if (e.code == code) return;
        throw;
    }
    throw std::runtime_error("Invalid motion input accepted");
}

void timing() {
    const std::vector<Patch> frames{{{}, 10}, {{}, 20}, {{}, 30}};
    const Timeline once(frames, std::nullopt), loop(frames, forever), three(frames, std::uint16_t{2});
    require(once.plays() == 1 && three.plays() == 3 && loop.plays() == 0, "Repeat semantics");
    require(once.at(99).tile == 0 && once.at(99).next_ms == 1 &&
            once.at(100).tile == 1 && once.at(100).next_ms == 200, "Variable delay");
    require(once.at(300).tile == 2 && once.at(300).next_ms == 0 &&
            once.at(600).tile == 2, "Stop on last frame");
    require(three.at(1199).next_ms == 1 && three.at(1200).tile == 0 &&
            three.at(1500).next_ms == 0 && three.at(1800).tile == 2, "Finite repeat");
    require(loop.at(1205, false).next_ms == 0 && loop.at(1205).next_ms == 95, "Hidden timer");
    require(loop.at(6000000000100ULL).tile == 1, "Long uptime");
    const Timeline fast(std::vector<Patch>(200, Patch{{}, 1}), forever);
    const auto& tiles = fast.samples();
    require(tiles.size() == 60 && tiles.back().end_ms == 2000 && tiles[0].end_ms == 34 &&
            tiles[1].end_ms == 67 && tiles[2].end_ms == 100, "Fast playback drift");
    require(tiles[1].source == 3 && tiles[2].source == 6 && fast.at(2000).tile == 0,
            "Wrong source at sample boundary");
    const Timeline mixed({{{}, 0}, {{}, 3}, {{}, 3}, {{}, 4}, {{}, 20}}, std::uint16_t{65535});
    require(mixed.plays() == 65536 && mixed.samples().size() == 5 &&
            mixed.samples()[0].end_ms == 100 && mixed.samples()[1].end_ms == 134 &&
            mixed.samples()[3].end_ms == 200 && mixed.samples()[4].end_ms == 400,
            "Mixed frame rates or zero-delay fallback");
}

Image pixel(std::uint8_t color) {
    return {1, 1, {color, 0, 0, static_cast<std::uint8_t>(color ? 255 : 0)}};
}

void composition() {
    const Rect left{0, 0, 1, 1}, right{1, 0, 1, 1};
    const std::vector<Patch> patches{{{0, 0, 2, 1}, 10}, {right, 10, Disposal::previous},
                                     {left, 10, Disposal::clear}, {right, 10}};
    const auto animation = compose(2, 1, patches, forever, [](std::size_t i) {
        if (!i) return Image{2, 1, {1, 0, 0, 255, 1, 0, 0, 255}};
        return pixel(static_cast<std::uint8_t>(i + 1));
    });
    require(animation.first.rgba == Bytes{1, 0, 0, 255, 1, 0, 0, 255}, "First frame changed");
    const auto& atlas = animation.atlas;
    require(atlas.width == 2 && atlas.height == 4 && atlas.rgba == Bytes{
        1, 0, 0, 255, 1, 0, 0, 255, 1, 0, 0, 255, 2, 0, 0, 255,
        3, 0, 0, 255, 1, 0, 0, 255, 0, 0, 0, 0, 4, 0, 0, 255}, "Disposal or placement");
    const auto fast = compose(2, 1, {{left, 1}, {right, 1}, {left, 1}, {right, 10}}, forever,
        [](std::size_t i) { return pixel(i == 3 ? 0 : static_cast<std::uint8_t>(i + 1)); });
    require(fast.atlas.rgba == Bytes{1, 0, 0, 255, 0, 0, 0, 0, 3, 0, 0, 255, 2, 0, 0, 255},
            "Skipped patches or transparency lost");
    const auto still = compose(1, 1, {{left, 1}}, forever, [](std::size_t) { return pixel(5); });
    require(still.first.rgba == pixel(5).rgba && still.atlas.rgba.empty() &&
            still.timeline.at(0).next_ms == 0, "Static fallback");
    const auto tall = compose(1, 2048, std::vector<Patch>(6, Patch{{0, 2047, 1, 1}, 10}), forever,
        [](std::size_t i) { return pixel(static_cast<std::uint8_t>(i + 1)); });
    require(tall.atlas.width == 2 && tall.atlas.height == 6144 &&
            tall.atlas.rgba[(6143 * 2 + 1) * 4] == 6, "Multiple atlas columns");
}

void limits() {
    const Patch unit{{0, 0, 1, 1}, 10};
    int calls = 0;
    auto decode = [&](std::size_t) { ++calls; return pixel(1); };
    rejects(Code::format, [&] { compose(1, 1, {}, forever, decode); });
    rejects(Code::limit, [&] { compose(2049, 1, {unit}, forever, decode); });
    rejects(Code::format, [&] { compose(1, 1, {unit, {{0, 0, UINT32_MAX, 1}, 10}}, forever, decode); });
    rejects(Code::limit, [&] { compose(1, 1, std::vector<Patch>(2049, unit), forever, decode); });
    rejects(Code::limit, [&] { compose(1, 1, std::vector<Patch>(6, Patch{unit.area, 65535}), forever, decode); });
    rejects(Code::limit, [&] { compose(2048, 2048, std::vector<Patch>(4, unit), forever, decode); });
    rejects(Code::limit, [&] {
        compose(2048, 2048, std::vector<Patch>(13, Patch{{0, 0, 2048, 2048}, 1}), forever, decode);
    });
    require(calls == 0, "Decoder called before preflight");
    rejects(Code::format, [&] { compose(2, 1, {{{0, 0, 2, 1}, 1}}, forever, decode); });
    rejects(Code::format, [&] {
        compose(1, 1, {unit}, forever, [](std::size_t) { return Image{1, 1, {1, 0, 0, 42}}; });
    });
}
} // namespace

int main() try {
    timing();
    composition();
    limits();
    return 0;
} catch (const std::exception& error) {
    std::cerr << error.what() << '\n';
    return 1;
}
