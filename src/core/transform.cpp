#include "studio.hpp"

#include <algorithm>
#include <cmath>

namespace studio {

// Integrate each destination pixel's source rectangle in premultiplied
// alpha. Integer overlap lengths use 1/width and 1/height of a source
// pixel as units, so even fractional reductions have exact area weights.
Image resize_layer(const Image& image, std::uint32_t width, std::uint32_t height, double opacity) {
    if (image.rgba.size() != rgba_size(image.width, image.height) ||
        !std::isfinite(opacity) || opacity < 0 || opacity > 1)
        throw Error(Code::format, "Invalid decoration resize");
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
            pixel[3] = static_cast<std::uint8_t>(std::lround(alpha * opacity / area));
            if (pixel[3])
                for (int c = 0; c < 3; ++c)
                    pixel[c] = static_cast<std::uint8_t>((color[c] + alpha / 2) / alpha);
        }
    }
    return result;
}

Image bake_layer(const Image& image, double angle, double scale, double opacity, unsigned density) {
    if (image.rgba.size() != rgba_size(image.width, image.height))
        throw Error(Code::format, "RGBA buffer does not match image dimensions");
    if (!std::isfinite(angle) || !std::isfinite(scale) || scale <= 0 ||
        !std::isfinite(opacity) || opacity < 0 || opacity > 1)
        throw Error(Code::format, "Invalid layer transform or opacity");
    if (scale > max_edge || !density || density > 2) throw Error(Code::limit, "Layer scale exceeds the limit");

    // Match layer_plan's extents, including exact quarter turns. Restore the
    // quadrant signs for the inverse mapping in downward-positive coordinates.
    constexpr double radians = 3.14159265358979323846 / 180;
    const double turn = std::remainder(angle, 360.0);
    const double degrees = std::abs(std::remainder(angle, 180.0));
    const double cosine = degrees == 90 ? 0 : std::cos(degrees * radians);
    const double sine = degrees == 90 ? 1 : std::sin(degrees * radians);
    const double w = std::ceil((image.width * cosine + image.height * sine) * scale) * density;
    const double h = std::ceil((image.width * sine + image.height * cosine) * scale) * density;
    if (w > max_edge || h > max_edge)
        throw Error(Code::limit, "Transformed image exceeds the dimension limit");
    const auto width = static_cast<std::uint32_t>(w), height = static_cast<std::uint32_t>(h);
    // Filter in the source axes for quarter turns. Rotate the smaller raster
    // exactly, without applying a second filter to pixel-aligned artwork.
    if (degrees == 0 || degrees == 90) {
        const unsigned turns = (int(std::lround(turn / 90)) + 4) % 4;
        auto result = turns % 2 ? resize_layer(image, height, width, opacity)
                                : resize_layer(image, width, height, opacity);
        if (!turns) return result;
        return transform(result, turns, 1);
    }

    Image result{width, height, Bytes(rgba_size(width, height))};
    if (opacity == 0) return result;

    // Prefilter strong reductions before rotation so even a thin source line
    // contributes. Integrate a 4x4 grid, including uncovered samples.
    const double factor = scale * density;
    Image reduced{};
    if (factor < 0.5)
        reduced = resize_layer(image, std::uint32_t(std::ceil(image.width * factor * 2)),
                               std::uint32_t(std::ceil(image.height * factor * 2)));
    const auto& src = reduced.width ? reduced : image;
    const double step_x = src.width / (image.width * factor);
    const double step_y = src.height / (image.height * factor);
    const double c = std::abs(turn) > 90 ? -cosine : cosine;
    const double s = std::copysign(degrees == 45 ? cosine : sine, turn);
    auto* dest = result.rgba.data();
    for (std::uint32_t y = 0; y < height; ++y) {
        for (std::uint32_t x = 0; x < width; ++x, dest += 4) {
            unsigned alpha = 0, color[3]{};
            for (int j = 0; j < 4; ++j) {
                const double dy = y + (j + 0.5) / 4 - h * 0.5;
                for (int i = 0; i < 4; ++i) {
                    const double dx = x + (i + 0.5) / 4 - w * 0.5;
                    const double sx = (c * dx + s * dy) * step_x + src.width * 0.5;
                    const double sy = (c * dy - s * dx) * step_y + src.height * 0.5;
                    if (sx < 0 || sy < 0 || sx >= src.width || sy >= src.height) continue;
                    const auto* p = src.rgba.data() + 4 * (unsigned(sy) * src.width + unsigned(sx));
                    alpha += p[3];
                    for (int k = 0; k < 3; ++k) color[k] += p[k] * p[3];
                }
            }
            dest[3] = std::uint8_t(std::lround(alpha * opacity / 16));
            if (dest[3])
                for (int k = 0; k < 3; ++k) dest[k] = std::uint8_t((color[k] + alpha / 2) / alpha);
        }
    }
    return result;
}

} // namespace studio
