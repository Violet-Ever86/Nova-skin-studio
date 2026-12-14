#include "studio.hpp"
#include "core/layout.hpp"

#include <cmath>
#include <iostream>
#include <limits>

namespace {
using namespace studio;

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
    throw std::runtime_error("Invalid layer accepted");
}

// Asymmetric image with identifiable pixels across both axes.
const Image source{3, 2, {1, 8, 9, 255, 2, 8, 9, 255, 3, 8, 9, 255,
                          4, 8, 9, 255, 5, 8, 9, 255, 6, 8, 9, 255}};

void check_pixels(const Image& out, std::uint32_t width, std::uint32_t height, const Bytes& ids) {
    require(out.width == width && out.height == height && out.rgba.size() == ids.size() * 4,
            "Unexpected bitmap dimensions");
    for (std::size_t i = 0; i < ids.size(); ++i) {
        const auto* p = out.rgba.data() + i * 4;
        require(p[0] == ids[i] && p[1] == (ids[i] ? 8 : 0) &&
                p[2] == (ids[i] ? 9 : 0) && p[3] == (ids[i] ? 255 : 0),
                "Incorrect sample or uncovered pixel");
    }
}

void check_rotation() {
    for (int turn = -8; turn <= 8; ++turn) {
        for (unsigned scale : {1u, 2u, 3u, 7u}) {
            const auto out = bake_layer(source, 90.0 * turn, scale, 1);
            const auto expected = transform(source, static_cast<unsigned>(turn + 8), scale);
            require(out.width == expected.width && out.height == expected.height &&
                    out.rgba == expected.rgba, "Quarter turns must match transform()");
        }
    }
    check_pixels(bake_layer(source, 45, 1, 1), 4, 4,
                 {0, 1, 0, 0,  4, 4, 2, 0,  0, 5, 6, 3,  0, 0, 6, 0});
    check_pixels(bake_layer(source, 112.5, 1.25, 1), 4, 5,
                 {0, 4, 0, 0,  0, 4, 1, 1,  0, 5, 2, 0,  6, 6, 3, 0,  0, 0, 3, 0});
    check_pixels(bake_layer(source, -37, 1.2, 1), 5, 5,
                 {0, 0, 0, 0, 0,  0, 0, 3, 3, 0,  0, 1, 5, 6, 0,  0, 4, 4, 0, 0,  0, 0, 0, 0, 0});
    check_pixels(bake_layer(source, 0, 0.5, 1), 2, 1, {4, 6});
    check_pixels(bake_layer(source, 0, 1.5, 1), 5, 3,
                 {1, 1, 2, 3, 3,  4, 4, 5, 6, 6,  4, 4, 5, 6, 6});
    for (double angle : {-722.1, -95.5, 34.5, 89.999, 179.0, 270.0, 333.0, 1e300}) {
        const auto plan = layer_plan({0, 0, 120, 50, 3, 2, angle, 1.75, 0, 0, 1, 1});
        const auto out = bake_layer(source, angle, 1.75, 1);
        require(out.width == std::ceil(plan[2]) && out.height == std::ceil(plan[3]),
                "Preview bounds and baked bitmap disagree");
    }
}

void check_alpha() {
    const Image line{4, 1, {1, 2, 3, 255, 4, 5, 6, 127, 7, 8, 9, 1, 9, 9, 9, 0}};
    require(bake_layer(line, 0, 1, 0.5).rgba ==
            Bytes{1, 2, 3, 128, 4, 5, 6, 64, 7, 8, 9, 1, 0, 0, 0, 0}, "Straight alpha");
    require(bake_layer(line, 0, 1, 0.25).rgba ==
            Bytes{1, 2, 3, 64, 4, 5, 6, 32, 0, 0, 0, 0, 0, 0, 0, 0}, "Clear rounded alpha");
    require(bake_layer(line, 90, 1, 0).rgba == Bytes(16), "Fully transparent layer");
}

void check_bounds() {
    const double nan = std::numeric_limits<double>::quiet_NaN();
    const double infinity = std::numeric_limits<double>::infinity();
    rejects(Code::format, [] { bake_layer({2, 1, {1}}, 0, 1, 1); });
    rejects(Code::format, [&] { bake_layer(source, nan, 1, 1); });
    rejects(Code::format, [&] { bake_layer(source, infinity, 1, 1); });
    for (double scale : {0.0, -1.0, infinity, nan})
        rejects(Code::format, [=] { bake_layer(source, 0, scale, 1); });
    for (double opacity : {-0.1, 1.1, infinity, nan})
        rejects(Code::format, [=] { bake_layer(source, 0, 1, opacity); });
    rejects(Code::limit, [] { bake_layer(source, 0, 8193, 1); });
    rejects(Code::limit, [] { bake_layer(source, 45, 2500, 1); }); // edge > 8192
    rejects(Code::limit, [] { bake_layer(source, 0, 2000, 0); });  // pixel count
}
} // namespace

int main() try {
    check_rotation();
    check_alpha();
    check_bounds();
    return 0;
} catch (const std::exception& error) {
    std::cerr << error.what() << '\n';
    return 1;
}
