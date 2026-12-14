#include "studio.hpp"

#include <png.h>
#include <zlib.h>

namespace studio {
namespace {

// The simplified API can stop once it has produced the last row. Check the
// entire container, including trailing chunks, before allocating pixel data.
void check_png(const Bytes& data, std::size_t pixel_budget) {
    if (data.size() > max_asset_bytes)
        throw Error(Code::limit, "PNG exceeds the asset byte limit");
    if (data.size() < 8 || png_sig_cmp(data.data(), 0, 8))
        throw Error(Code::format, "Invalid PNG signature");

    for (std::size_t pos = 8; data.size() - pos >= 12;) {
        const auto* chunk = data.data() + pos;
        const auto size = png_get_uint_32(chunk);
        if (size > data.size() - pos - 12)
            throw Error(Code::format, "Truncated PNG chunk");
        const std::string_view name(reinterpret_cast<const char*>(chunk + 4), 4);
        const auto* value = chunk + 8;
        if (crc32(0, chunk + 4, size + 4) != png_get_uint_32(value + size))
            throw Error(Code::integrity, "PNG checksum mismatch");
        if (pos == 8) {
            if (name != "IHDR" || size != 13)
                throw Error(Code::format, "Invalid PNG header");
            if (rgba_size(png_get_uint_32(value), png_get_uint_32(value + 4)) / 4 > pixel_budget)
                throw Error(Code::limit, "Project pixel budget exceeded");
        }
        if (name == "acTL" || name == "fcTL" || name == "fdAT")
            throw Error(Code::unsupported, "Animated PNG is not supported");
        if (name == "iCCP" || name == "cICP" || name == "mDCV" || name == "cLLI")
            throw Error(Code::unsupported, "Convert the PNG color profile to sRGB first");
        if (name == "gAMA" && (size != 4 || png_get_uint_32(value) != 45455))
            throw Error(Code::unsupported, "Only sRGB gamma is supported");
        if (name == "cHRM") {
            constexpr std::uint32_t srgb[] = {31270, 32900, 64000, 33000, 30000, 60000, 15000, 6000};
            if (size != sizeof(srgb))
                throw Error(Code::format, "Invalid PNG chromaticity chunk");
            for (const auto coordinate : srgb) {
                if (png_get_uint_32(value) != coordinate)
                    throw Error(Code::unsupported, "Only sRGB primaries are supported");
                value += 4;
            }
        }
        pos += size + 12;
        if (name == "IEND") {
            if (size != 0 || pos != data.size())
                throw Error(Code::format, "Invalid PNG end marker");
            return;
        }
    }
    throw Error(Code::format, "Missing PNG end marker");
}

struct Png {
    png_image image{};
    Png() { image.version = PNG_IMAGE_VERSION; }
    ~Png() { png_image_free(&image); }
    Png(const Png&) = delete;
    Png& operator=(const Png&) = delete;
};

void clear_transparent_rgb(Bytes& pixels) {
    for (std::size_t i = 0; i < pixels.size(); i += 4) {
        if (!pixels[i + 3]) pixels[i] = pixels[i + 1] = pixels[i + 2] = 0;
    }
}

} // namespace

Image decode_png(const Bytes& data, std::size_t pixel_budget) {
    check_png(data, pixel_budget);
    Png png;
    auto& image = png.image;
    if (!png_image_begin_read_from_memory(&image, data.data(), data.size()))
        throw Error(Code::format, image.message);
    if (image.flags & PNG_IMAGE_FLAG_COLORSPACE_NOT_sRGB)
        throw Error(Code::unsupported, "Only sRGB PNG images are supported");
    // Treat untagged inputs as sRGB, including 16-bit samples. Keep alpha straight.
    image.flags |= PNG_IMAGE_FLAG_16BIT_sRGB;
    image.format = PNG_FORMAT_RGBA;
    Image result{image.width, image.height, Bytes(rgba_size(image.width, image.height))};
    if (!png_image_finish_read(&image, nullptr, result.rgba.data(), 0, nullptr) ||
        image.warning_or_error)
        throw Error(Code::format, image.message);
    clear_transparent_rgb(result.rgba);
    return result;
}

Bytes encode_png(const Image& image) {
    if (image.rgba.size() != rgba_size(image.width, image.height))
        throw Error(Code::format, "RGBA buffer does not match image dimensions");
    Png png;
    png.image.width = image.width;
    png.image.height = image.height;
    png.image.format = PNG_FORMAT_RGBA;
    Bytes pixels = image.rgba;
    clear_transparent_rgb(pixels);
    png_alloc_size_t size = 0;
    auto write = [&](void* output) {
        if (!png_image_write_to_memory(&png.image, output, &size, 0, pixels.data(), 0, nullptr))
            throw Error(Code::format, png.image.message);
    };
    write(nullptr);
    if (size > max_asset_bytes)
        throw Error(Code::limit, "Encoded PNG exceeds the asset byte limit");
    Bytes output(size);
    write(output.data());
    output.resize(size);
    return output;
}

} // namespace studio
