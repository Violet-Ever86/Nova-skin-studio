#include "studio.hpp"

#include <zlib.h>

#include <fstream>
#include <iostream>
#include <iterator>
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
    } catch (const Error& error) {
        if (error.code == code) return;
        throw;
    }
    throw std::runtime_error("Invalid artwork accepted");
}

Bytes read_fixture(const char* name) {
    std::ifstream in(std::filesystem::u8path(STUDIO_FIXTURES) / name, std::ios::binary);
    require(in.good(), name);
    return Bytes(std::istreambuf_iterator<char>(in), std::istreambuf_iterator<char>());
}

bool same(const Image& a, const Image& b) {
    return a.width == b.width && a.height == b.height && a.rgba == b.rgba;
}

void check_fixtures() {
    const auto corner = decode_png(read_fixture("source/corner.png"));
    const auto frame = decode_png(read_fixture("grid-lamp-static/frame.png"));
    const auto lamp = decode_png(read_fixture("source/lamp.png"));
    const auto rotated = decode_png(read_fixture("grid-lamp-static/lamp.png"));
    const auto glow = decode_png(read_fixture("grid-lamp-static/glow.png"));
    require(same(mirror_corner(corner, {0, 0, 9, 9}), frame), "Mirror grid-lamp corner");
    require(same(transform(lamp, 1, 2), rotated), "Rotate and scale non-square lamp");
    require(same(transform(transform(lamp, 1, 1), 3, 1), lamp), "Inverse quarter turn");
    require(same(transform(lamp, 2, 1), transform(transform(lamp, 1, 1), 1, 1)), "Half turn");
    require(same(transform(lamp, 4, 1), lamp), "Full turn");
    const auto center = (7 * glow.width + 7) * 4;
    require(glow.width == 16 && glow.height == 16 && glow.rgba[center] == 71 &&
            glow.rgba[center + 1] == 215 && glow.rgba[center + 2] == 193 &&
            glow.rgba[center + 3] == 140, "Glow must have straight alpha");
    for (const auto* image : {&corner, &frame, &lamp, &rotated, &glow})
        require(same(*image, decode_png(encode_png(*image))), "Lossless RGBA8 round trip");
}

void check_bounds() {
    const Image line{3, 1, {1, 2, 3, 255, 4, 5, 6, 127, 7, 8, 9, 255}};
    const Image cropped{3, 1, {4, 5, 6, 127, 7, 8, 9, 255, 4, 5, 6, 127}};
    require(same(mirror_corner(line, {1, 0, 2, 1}), cropped), "Offset crop and shared axis");
    constexpr auto large = std::numeric_limits<unsigned>::max();
    rejects(Code::format, [&] { mirror_corner(line, {large, 0, 2, 1}); });
    rejects(Code::format, [&] { mirror_corner(line, {1, 0, large, 1}); });
    rejects(Code::format, [&] { mirror_corner(line, {0, 0, 1, 0}); });
    rejects(Code::format, [&] { transform(line, 1, 0); });
    rejects(Code::limit, [&] { transform(line, 1, large); });
    rejects(Code::limit, [] { rgba_size(max_edge, max_edge); });
    rejects(Code::limit, [] { rgba_size(1, max_edge + 1); });
    rejects(Code::format, [] { transform({1, 1, {}}, 1, 1); });
    rejects(Code::format, [] { encode_png({1, 1, {255}}); });
    rejects(Code::format, [] { encode_png({0, 0, {}}); });
}

// Make a three-entry indexed PNG independently of the RGBA writer.
void append_u32(Bytes& out, std::uint32_t value) {
    for (int shift : {24, 16, 8, 0}) out.push_back(static_cast<std::uint8_t>(value >> shift));
}

void chunk(Bytes& out, std::string_view type, const Bytes& bytes) {
    append_u32(out, static_cast<std::uint32_t>(bytes.size()));
    const auto start = out.size();
    out.insert(out.end(), type.begin(), type.end());
    out.insert(out.end(), bytes.begin(), bytes.end());
    append_u32(out, static_cast<std::uint32_t>(crc32(0, out.data() + start,
                                                     static_cast<uInt>(out.size() - start))));
}

Bytes palette(std::string_view extra = {}, const Bytes& payload = {}) {
    Bytes out{137, 80, 78, 71, 13, 10, 26, 10};
    chunk(out, "IHDR", {0, 0, 0, 3, 0, 0, 0, 1, 8, 3, 0, 0, 0});
    if (!extra.empty()) chunk(out, extra, payload);
    chunk(out, "PLTE", {13, 14, 15, 42, 200, 255, 8, 9, 10});
    chunk(out, "tRNS", {0, 128});
    const std::uint8_t row[] = {0, 0, 1, 2};
    uLongf count = compressBound(sizeof(row));
    Bytes compressed(count);
    require(compress(compressed.data(), &count, row, sizeof(row)) == Z_OK, "Compress indexed row");
    compressed.resize(count);
    chunk(out, "IDAT", compressed);
    chunk(out, "IEND", {});
    return out;
}

void check_png_variants() {
    const Image transparent{1, 1, {0, 0, 0, 0}};
    require(same(decode_png(encode_png(transparent)), transparent), "Transparent image");
    const Image expected{3, 1, {0, 0, 0, 0, 42, 200, 255, 128, 8, 9, 10, 255}};
    require(same(decode_png(palette()), expected), "Palette tRNS alpha and opaque default");
    Image hidden = expected;
    hidden.rgba[0] = 200;
    require(same(decode_png(encode_png(hidden)), expected) && hidden.rgba[0] == 200,
            "Transparent RGB normalization must leave the source untouched");
    rejects(Code::unsupported, [] { decode_png(palette("acTL", {0, 0, 0, 2, 0, 0, 0, 0})); });
    rejects(Code::unsupported, [] { decode_png(palette("gAMA", {0, 1, 134, 160})); });
    rejects(Code::unsupported, [] { decode_png(palette("cICP", {9, 16, 0, 1})); });
    rejects(Code::limit, [] { decode_png(Bytes(max_asset_bytes + 1)); });
    rejects(Code::limit, [] { decode_png(palette(), 2); });
    rejects(Code::format, [] { decode_png({}); });
    auto bytes = palette();
    bytes.push_back(0);
    rejects(Code::format, [&] { decode_png(bytes); });
    bytes.pop_back();
    bytes.back() ^= 1;
    rejects(Code::integrity, [&] { decode_png(bytes); });
    bytes.resize(bytes.size() - 12);
    rejects(Code::format, [&] { decode_png(bytes); });
    bytes.resize(8);
    chunk(bytes, "IHDR", {0, 0, 32, 0, 0, 0, 32, 0, 8, 6, 0, 0, 0});
    rejects(Code::limit, [&] { decode_png(bytes); });
    bytes.resize(8);
    chunk(bytes, "IHDR", {0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0});
    chunk(bytes, "IDAT", {0, 0, 0, 0}); // Valid chunk CRC, invalid compressed data.
    chunk(bytes, "IEND", {});
    rejects(Code::format, [&] { decode_png(bytes); });
}

} // namespace

int main() {
    try {
        check_fixtures();
        check_bounds();
        check_png_variants();
        return 0;
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
