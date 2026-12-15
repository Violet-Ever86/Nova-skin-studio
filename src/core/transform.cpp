#include "studio.hpp"

#include <algorithm>
#include <cmath>

namespace studio {

// Integrate each destination pixel's source rectangle in premultiplied
// alpha. Integer overlap lengths use 1/width and 1/height of a source
// pixel as units, so even fractional reductions have exact area weights.
Image shrink_layer(const Image& image, std::uint32_t width) {
    if (!width || width >= image.width || image.rgba.size() != rgba_size(image.width, image.height))
        throw Error(Code::format, "Invalid decoration reduction");
    const auto height = std::max(1u, (image.height * width + image.width / 2) / image.width);
    Image result{width, height, Bytes(rgba_size(width, height))};
    const auto area = image.width * image.height;
    auto* pixel = result.rgba.data();
    for (unsigned y = 0; y < height; ++y) {
        const auto top = y * image.height, bottom = top + image.height;
        for (unsigned x = 0; x < width; ++x, pixel += 4) {
            const auto left = x * image.width, right = left + image.width;
            std::uint64_t alpha = 0, color[3]{};
            for (unsigned j = top / height; j * height < bottom; ++j) {
                const auto dy = std::min(bottom, (j + 1) * height) - std::max(top, j * height);
                for (unsigned i = left / width; i * width < right; ++i) {
                    const auto dx = std::min(right, (i + 1) * width) - std::max(left, i * width);
                    const auto* src = image.rgba.data() + 4 * (j * image.width + i);
                    const auto weight = std::uint64_t(dx) * dy * src[3];
                    alpha += weight;
                    for (int c = 0; c < 3; ++c) color[c] += weight * src[c];
                }
            }
            pixel[3] = static_cast<std::uint8_t>((alpha + area / 2) / area);
            if (pixel[3])
                for (int c = 0; c < 3; ++c)
                    pixel[c] = static_cast<std::uint8_t>((color[c] + alpha / 2) / alpha);
        }
    }
    return result;
}

Image bake_layer(const Image& image, double angle, double scale, double opacity) {
    if (image.rgba.size() != rgba_size(image.width, image.height))
        throw Error(Code::format, "RGBA buffer does not match image dimensions");
    if (!std::isfinite(angle) || !std::isfinite(scale) || scale <= 0 ||
        !std::isfinite(opacity) || opacity < 0 || opacity > 1)
        throw Error(Code::format, "Invalid layer transform or opacity");
    if (scale > max_edge) throw Error(Code::limit, "Layer scale exceeds the limit");

    // Match layer_plan's extents, including exact quarter turns. Restore the
    // quadrant signs for the inverse mapping in downward-positive coordinates.
    constexpr double radians = 3.14159265358979323846 / 180;
    const double turn = std::remainder(angle, 360.0);
    const double degrees = std::abs(std::remainder(angle, 180.0));
    const double cosine = degrees == 90 ? 0 : std::cos(degrees * radians);
    const double sine = degrees == 90 ? 1 : std::sin(degrees * radians);
    const double w = std::ceil((image.width * cosine + image.height * sine) * scale);
    const double h = std::ceil((image.width * sine + image.height * cosine) * scale);
    if (w > max_edge || h > max_edge)
        throw Error(Code::limit, "Transformed image exceeds the dimension limit");
    const auto width = static_cast<std::uint32_t>(w), height = static_cast<std::uint32_t>(h);
    Image result{width, height, Bytes(rgba_size(width, height))};
    if (opacity == 0) return result;

    // At 45 degrees, neighbouring libm results for sin and cos could break
    // ties along the diagonal differently. Use equal magnitudes when sampling.
    const double c = std::abs(turn) > 90 ? -cosine : cosine;
    const double s = std::copysign(degrees == 45 ? cosine : sine, turn);
    auto* dest = result.rgba.data();
    for (std::uint32_t y = 0; y < height; ++y) {
        const double dy = y + 0.5 - h * 0.5;
        for (std::uint32_t x = 0; x < width; ++x, dest += 4) {
            // A source pixel at index i owns [i, i + 1). Sample the centre
            // of each destination pixel once, leaving uncovered pixels clear.
            const double dx = x + 0.5 - w * 0.5;
            const double sx = (c * dx + s * dy) / scale + image.width * 0.5;
            const double sy = (c * dy - s * dx) / scale + image.height * 0.5;
            if (sx < 0 || sy < 0 || sx >= image.width || sy >= image.height) continue;
            const auto index = static_cast<std::size_t>(sy) * image.width + static_cast<std::size_t>(sx);
            const auto* source = image.rgba.data() + 4 * index;
            dest[3] = static_cast<std::uint8_t>(std::lround(source[3] * opacity));
            if (dest[3]) std::copy_n(source, 3, dest);
        }
    }
    return result;
}

} // namespace studio
