#include "studio.hpp"

#include <algorithm>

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

} // namespace

void check_corner(const Image& image, Rect region) {
    check_pixels(image);
    if (!region.width || !region.height || region.x >= image.width || region.y >= image.height ||
        region.width > image.width - region.x || region.height > image.height - region.y)
        throw Error(Code::format, "Corner selection is empty or outside the image");
    rgba_size(region.width * 2 - 1, region.height * 2 - 1);
}

Image mirror_corner(const Image& image, Rect region) {
    check_corner(image, region);
    // The selected last column and row are shared axes, each emitted once.
    const auto width = region.width * 2 - 1;
    const auto height = region.height * 2 - 1;
    Image frame{width, height, Bytes(rgba_size(width, height))};
    auto* dest = frame.rgba.data();
    for (std::uint32_t y = 0; y < height; ++y) {
        const auto sy = region.y + std::min(y, height - 1 - y);
        for (std::uint32_t x = 0; x < width; ++x) {
            const auto sx = region.x + std::min(x, width - 1 - x);
            copy_pixel(image, sx, sy, dest);
            dest += 4;
        }
    }
    return frame;
}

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
