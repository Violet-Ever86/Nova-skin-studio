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

void check_rotation() {
    for (int turn = -8; turn <= 8; ++turn) {
        for (unsigned scale : {1u, 2u, 3u, 7u}) {
            const auto out = bake_layer(source, 90.0 * turn, scale, 1);
            const auto expected = transform(source, static_cast<unsigned>(turn + 8), scale);
            require(out.width == expected.width && out.height == expected.height &&
                    out.rgba == expected.rgba, "Quarter turns must match transform()");
        }
    }
    // Fractional coverage should preserve total ink and rotation direction.
    for (double angle : {45., 112.5, -37.}) {
        const auto out = bake_layer(source, angle, 1.25, 1);
        int alpha = 0;
        bool partial = false;
        double moment = 0;
        for (unsigned y = 0; y < out.height; ++y)
            for (unsigned x = 0; x < out.width; ++x) {
                const auto* pixel = out.rgba.data() + 4 * (y * out.width + x);
                alpha += pixel[3];
                partial |= pixel[3] && pixel[3] < 255;
                if (pixel[3]) require(pixel[1] == 8 && pixel[2] == 9, "Dark fringe");
                moment += (x + .5 - out.width / 2.) * (pixel[0] - 3.5) * pixel[3];
            }
        require(partial && std::abs(alpha - 6 * 1.25 * 1.25 * 255) < 160, "Rotated coverage");
        require(angle > 0 ? moment < 0 : moment > 0, "Rotation direction");
    }
    require(bake_layer(source, 0, 0.5, 1).rgba == Bytes{3,8,9,255, 4,8,9,255},
            "Fractional area coverage");
    for (double angle : {-722.1, -95.5, 34.5, 89.999, 179.0, 270.0, 333.0, 1e300}) {
        const auto plan = layer_plan({0, 0, 120, 50, 3, 2, angle, 1.75, 0, 0, 1, 1});
        const auto out = bake_layer(source, angle, 1.75, 1);
        require(out.width == std::ceil(plan[2]) && out.height == std::ceil(plan[3]),
                "Preview bounds and baked bitmap disagree");
    }
}

void check_alpha() {
    Image stripes{200, 100, Bytes(200 * 100 * 4)};
    for (unsigned i = 0; i < 200 * 100; ++i) {
        stripes.rgba[i * 4 + 1] = i % 5 ? 0 : 255;
        stripes.rgba[i * 4 + 2] = i % 5 ? 255 : 0;
        stripes.rgba[i * 4 + 3] = i % 5 ? 0 : 255;
    }
    for (double angle : {0., 90., -31.}) {
        const auto out = bake_layer(stripes, angle, 0.1, 0.5, 2);
        unsigned alpha = 0;
        for (std::size_t i = 0; i < out.rgba.size(); i += 4) {
            alpha += out.rgba[i+3];
            if (out.rgba[i+3]) require(out.rgba[i+1] == 255 && !out.rgba[i+2], "Transparent color leaked");
        }
        require(alpha > 19400 && alpha < 21400, "Thin lines or opacity lost during rotation");
    }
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
