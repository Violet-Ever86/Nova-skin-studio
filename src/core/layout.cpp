#include "core/layout.hpp"
#include "studio.hpp"

#include <algorithm>
#include <cmath>

namespace studio {
namespace {
constexpr double max_distance = 65536; // project v1 layout fields and offsets

template<class Input>
void check_input(const Input& input) {
    for (double value : input)
        if (!std::isfinite(value)) throw Error(Code::argument, "Non-finite layout value");
    // A content rectangle can grow by up to two padding distances in frame_plan.
    if (std::abs(input[0]) > 2 * max_distance || std::abs(input[1]) > 2 * max_distance ||
        input[2] <= 0 || input[2] > 3 * max_distance ||
        input[3] <= 0 || input[3] > 3 * max_distance)
        throw Error(Code::argument, "Invalid layout rectangle");
}

std::array<double, 4> cuts(double start, double length, double first, double last) {
    const double end = start + length;
    if (first + last >= length) {
        // Use the same coordinate twice to avoid a hairline centre slice.
        const double seam = start + length * (first / (first + last));
        return {start, seam, seam, end};
    }
    return {start, start + first, std::max(start + first, end - last), end};
}
} // namespace

FrameCuts frame_plan(const FrameInput& input) {
    check_input(input);
    for (std::size_t i = 4; i < input.size(); ++i)
        if (input[i] < 0 || input[i] > (i < 10 ? max_distance : max_edge))
            throw Error(Code::argument, "Invalid padding, frame size or slice");

    const auto [left, top, width, height, pl, pt, pr, pb, minimum, target,
                sl, st, sr, sb] = input;
    const double extra = std::max(0.0, target - height - pt - pb);
    const double spare = pt + pb + extra;
    const double above = pt + std::floor(pt + pb > 0 ? extra * pt / (pt + pb) : extra * 0.5);
    const auto x = cuts(left - pl, std::max(minimum, width + pl + pr), sl, sr);
    const auto y = cuts(top - above, height + spare, st, sb);
    return {x[0], x[1], x[2], x[3], y[0], y[1], y[2], y[3]};
}

LayerBounds layer_plan(const LayerInput& input) {
    check_input(input);
    const auto [left, top, fw, fh, iw, ih, angle, scale, x, y, side, align] = input;
    if (iw <= 0 || iw > max_edge || ih <= 0 || ih > max_edge || iw * ih > max_pixels ||
        scale <= 0 || scale > max_edge || std::abs(x) > max_distance || std::abs(y) > max_distance)
        throw Error(Code::argument, "Invalid image size, scale or offset");
    if (side < 0 || side > 3 || std::floor(side) != side ||
        align < 0 || align > 2 || std::floor(align) != align)
        throw Error(Code::argument, "Invalid layer side or alignment");

    // Opposite angles have identical extents. Handle quarter turns exactly.
    constexpr double radians = 3.14159265358979323846 / 180;
    const double degrees = std::abs(std::remainder(angle, 180.0));
    const double c = degrees == 90 ? 0 : std::cos(degrees * radians);
    const double s = degrees == 90 ? 1 : std::sin(degrees * radians);
    const double width = (iw * c + ih * s) * scale;
    const double height = (iw * s + ih * c) * scale;
    const double ax = side < 2 ? side : align * 0.5;
    const double ay = side < 2 ? align * 0.5 : side - 2;
    return {left + (fw - width) * ax + x, top + (fh - height) * ay + y, width, height};
}

DecorationPlan decoration_plan(const DecorationInput& input) {
    check_input(input);
    const double mode = input[11], spacing = input[12], count = input[13];
    if (mode < 0 || mode > 5 || mode != std::floor(mode) || (mode >= 3 && input[10] < 2) ||
        spacing < 4 || spacing > 2048 || spacing != std::floor(spacing) ||
        count < 2 || count > 64 || count != std::floor(count))
        throw Error(Code::argument, "Invalid decoration mode, side, spacing or count");

    LayerInput first;
    std::copy_n(input.begin(), first.size(), first.begin());
    if (mode >= 3) first[11] = 0;
    auto [x, y, w, h] = layer_plan(first);
    double step = 0, copies = 1;
    const double frame = input[2];
    if (mode == 3) {
        step = spacing;
        copies = std::clamp(1 + std::floor((frame - w) / step), 0., 128.);
    } else if (mode == 4) {
        copies = std::clamp(std::floor(frame / w), 1., count);
        if (copies > 1) step = (frame - w) / (copies - 1);
        else x += (frame - w) / 2;
    } else if (mode == 5) {
        w = frame;
    }
    return {x, y, w, h, step, copies};
}

} // namespace studio
