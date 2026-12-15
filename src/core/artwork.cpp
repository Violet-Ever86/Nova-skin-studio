#include "studio.hpp"

#include <algorithm>
#include <cmath>

namespace studio {

std::size_t rgba_size(std::uint32_t width, std::uint32_t height) {
    if (width == 0 || height == 0)
        throw Error(Code::format, "Image dimensions must be positive");
    if (width > max_edge || height > max_edge || width > max_pixels / height)
        throw Error(Code::limit, "Image exceeds the dimension or pixel limit");
    return std::size_t(width) * height * 4;
}

namespace {

void check_pixels(const Image& image) {
    if (image.rgba.size() != rgba_size(image.width, image.height))
        throw Error(Code::format, "RGBA buffer does not match image dimensions");
}

void copy_pixel(const Image& image, std::uint32_t x, std::uint32_t y, std::uint8_t* dest) {
    std::copy_n(image.rgba.data() + (y * image.width + x) * 4, 4, dest);
}

FrameSize checked_size(const Image& image, Rect region, Sampling sampling) {
    check_pixels(image);
    if (region.x >= image.width || region.y >= image.height ||
        region.width > image.width - region.x || region.height > image.height - region.y)
        throw Error(Code::format, "Sample selection is outside the image");
    return frame_size(region, sampling);
}

// Map both endpoints exactly. At half pixels choose the even neighbour, as in
// Math.Round, independently of the calling thread's floating-point mode.
std::uint32_t edge_index(std::uint32_t along, std::uint32_t length,
                         std::uint32_t span, bool mirror) {
    if (mirror) {
        const auto phase = along % (2 * length);
        return std::min(phase, 2 * length - 1 - phase);
    }
    const auto numerator = along * (length - 1), denominator = span - 1;
    const auto lower = numerator / denominator, twice = 2 * (numerator % denominator);
    return lower + (twice > denominator || (twice == denominator && lower % 2 != 0));
}

void draw_corner(Image& frame, const Image& image, Rect region, int side) {
    // The innermost column and row are shared axes, each emitted once.
    auto* dest = frame.rgba.data();
    for (std::uint32_t y = 0; y < frame.height; ++y) {
        auto v = std::min(y, frame.height - 1 - y);
        if (side == 6 || side == 7) v = region.height - 1 - v;
        for (std::uint32_t x = 0; x < frame.width; ++x) {
            auto u = std::min(x, frame.width - 1 - x);
            if (side == 5 || side == 7) u = region.width - 1 - u;
            copy_pixel(image, region.x + u, region.y + v, dest);
            dest += 4;
        }
    }
}

void draw_edge(Image& frame, const Image& image, Rect region, Sampling sampling) {
    const bool horizontal = sampling.side < 2;
    const auto length = horizontal ? region.width : region.height;
    const auto depth = horizontal ? region.height : region.width;
    const auto radius = static_cast<std::uint32_t>(sampling.radius), span = frame.width;
    std::vector<std::uint32_t> indices(span);
    for (std::uint32_t i = 0; i < span; ++i)
        indices[i] = edge_index(i, length, span, sampling.mirror);

    auto* dest = frame.rgba.data();
    for (std::uint32_t y = 0; y < span; ++y) {
        const auto dy = std::min(y, span - 1 - y);
        for (std::uint32_t x = 0; x < span; ++x, dest += 4) {
            const auto dx = std::min(x, span - 1 - x);
            auto inward = std::min(dx, dy);
            if (dx < radius && dy < radius) {
                const double a = radius - dx - 0.5, b = radius - dy - 0.5;
                const double distance = radius - std::sqrt(a * a + b * b);
                if (distance < 0) continue; // Outside the arc stays transparent.
                inward = static_cast<std::uint32_t>(distance);
            }
            // Follow the nearest edge until the innermost row, then extend
            // that row in the sample's original direction through the centre.
            const bool along_x = inward >= depth - 1 ? horizontal : dy <= dx;
            const auto u = indices[along_x ? x : y];
            inward = std::min(inward, depth - 1);
            if (sampling.side == 1 || sampling.side == 3) inward = depth - 1 - inward;
            copy_pixel(image, region.x + (horizontal ? u : inward),
                       region.y + (horizontal ? inward : u), dest);
        }
    }
}

} // namespace

FrameSize frame_size(Rect region, Sampling sampling) {
    const auto w = region.width, h = region.height;
    rgba_size(w, h); // Bound both dimensions before doubling them.
    if (sampling.side < 0 || sampling.side > 7)
        throw Error(Code::format, "Invalid frame sample side");
    if (sampling.side >= 4) {
        if (sampling.radius != 0 || !sampling.mirror)
            throw Error(Code::format, "Corner samples require mirroring and zero radius");
        rgba_size(2 * w - 1, 2 * h - 1);
        return {2 * w - 1, 2 * h - 1, w - 1, h - 1};
    }
    if (w < 2 || h < 2 || sampling.radius < 0 || sampling.radius > 256)
        throw Error(Code::format, "Edge samples require at least 2x2 pixels and a radius of 0 to 256");
    const auto length = sampling.side < 2 ? w : h, depth = sampling.side < 2 ? h : w;
    const auto cap = std::max(depth - 1, static_cast<std::uint32_t>(sampling.radius));
    const auto span = 2 * cap + std::min(length, 256u);
    rgba_size(span, span);
    return {span, span, cap, cap};
}

void check_sample(const Image& image, Rect region, Sampling sampling) {
    checked_size(image, region, sampling);
}

Image sample_frame(const Image& image, Rect region, Sampling sampling) {
    const auto size = checked_size(image, region, sampling);
    Image frame{size.width, size.height, Bytes(rgba_size(size.width, size.height))};
    if (sampling.side >= 4) draw_corner(frame, image, region, sampling.side);
    else draw_edge(frame, image, region, sampling);
    return frame;
}

void check_corner(const Image& image, Rect region) { check_sample(image, region, {}); }

Image mirror_corner(const Image& image, Rect region) { return sample_frame(image, region, {}); }

Image transform(const Image& image, unsigned clockwise_quarters, unsigned scale) {
    check_pixels(image);
    if (!scale)
        throw Error(Code::format, "Scale must be positive");
    if (scale > max_edge / std::max(image.width, image.height))
        throw Error(Code::limit, "Scaled image exceeds the dimension limit");

    const unsigned turns = clockwise_quarters % 4;
    const auto width = (turns % 2 ? image.height : image.width) * scale;
    const auto height = (turns % 2 ? image.width : image.height) * scale;
    Image result{width, height, Bytes(rgba_size(width, height))};
    auto* dest = result.rgba.data();
    for (std::uint32_t y = 0; y < height; ++y) {
        for (std::uint32_t x = 0; x < width; ++x) {
            // Map each destination pixel back to the unscaled source exactly once.
            auto sx = x / scale;
            auto sy = y / scale;
            if (turns % 2) std::swap(sx, sy);
            if (turns == 2 || turns == 3) sx = image.width - 1 - sx;
            if (turns == 1 || turns == 2) sy = image.height - 1 - sy;
            copy_pixel(image, sx, sy, dest);
            dest += 4;
        }
    }
    return result;
}

} // namespace studio
