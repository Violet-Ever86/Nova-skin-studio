#include "formats/preview.hpp"
#include "core/layout.hpp"

#include <algorithm>
#include <cmath>
#include <initializer_list>

namespace studio {
namespace {

using Color = std::array<std::uint8_t, 4>;

Color color(const Project& project, const char* token, const char* fallback) {
    const auto it = project.colors.find(token);
    const char* value = it == project.colors.end() ? fallback : it->second.c_str();
    auto rgb = std::stoul(value + 1, nullptr, 16);
    std::uint8_t alpha = 255;
    if (std::char_traits<char>::length(value) == 9) {
        alpha = std::uint8_t(rgb);
        rgb >>= 8;
    }
    return {std::uint8_t(rgb >> 16), std::uint8_t(rgb >> 8), std::uint8_t(rgb), alpha};
}

// Straight alpha, including translucent decorations outside the frame.
void over(std::uint8_t* pixel, Color ink) {
    if (!ink[3]) return;
    const unsigned src = 255 * ink[3], dst = (255 - ink[3]) * pixel[3];
    const auto total = src + dst;
    for (int i = 0; i < 3; ++i)
        pixel[i] = std::uint8_t((ink[i] * src + pixel[i] * dst + total / 2) / total);
    pixel[3] = std::uint8_t((total + 127) / 255);
}

struct Point { double x, y; };

class Canvas {
    double left_, top_, scale_;
    Image image_;

    // Snap shared edges consistently, including collapsed middle slices.
    long edge(double pos, double origin, unsigned end) const {
        return std::clamp(std::lround((pos - origin) * scale_), 0L, long(end));
    }

    template<class Sample>
    void paint(double left, double top, double right, double bottom, Sample sample) {
        const auto x0 = edge(left, left_, image_.width), x1 = edge(right, left_, image_.width);
        const auto y0 = edge(top, top_, image_.height), y1 = edge(bottom, top_, image_.height);
        for (long y = y0; y < y1; ++y)
            for (long x = x0; x < x1; ++x)
                over(image_.rgba.data() + (y * image_.width + x) * 4,
                     sample(left_ + (x + 0.5) / scale_, top_ + (y + 0.5) / scale_));
    }

    Color coverage(Color ink, double distance) const {
        ink[3] = std::uint8_t(std::lround(std::clamp(0.5 - distance * scale_, 0., 1.) * 255));
        return ink;
    }

public:
    Canvas(double left, double top, double right, double bottom) : left_(left), top_(top) {
        const double w = right - left, h = bottom - top;
        scale_ = std::min({3., 768 / w, 512 / h});
        const auto width = std::uint32_t(std::lround(w * scale_));
        const auto height = std::uint32_t(std::lround(h * scale_));
        image_ = {width, height, Bytes(rgba_size(width, height))};
    }

    Image take() { return std::move(image_); }

    void decoration(const Image& source, LayerBounds dest) {
        // Filter at the final preview size, including very wide scenes.
        const auto [left, top, w, h] = dest;
        const auto x = edge(left, left_, image_.width);
        const auto y = edge(top, top_, image_.height);
        const auto width = edge(left + w, left_, image_.width) - x;
        const auto height = edge(top + h, top_, image_.height) - y;
        if (width <= 0 || height <= 0) return;
        const auto pixels = resize_layer(source, std::uint32_t(width), std::uint32_t(height));
        const auto* p = pixels.rgba.data();
        for (long row = 0; row < height; ++row) {
            auto* out = image_.rgba.data() + 4 * ((y + row) * image_.width + x);
            for (long col = 0; col < width; ++col, p += 4, out += 4)
                over(out, {p[0], p[1], p[2], p[3]});
        }
    }

    void bitmap(const Image& source, LayerBounds dest, Rect crop) {
        const auto [left, top, w, h] = dest;
        if (w <= 0 || h <= 0 || !crop.width || !crop.height) return;
        paint(left, top, left + w, top + h, [&](double x, double y) {
            const auto sx = crop.x + std::uint32_t(std::clamp((x - left) * crop.width / w, 0., crop.width - 1.));
            const auto sy = crop.y + std::uint32_t(std::clamp((y - top) * crop.height / h, 0., crop.height - 1.));
            const auto* p = source.rgba.data() + (sy * source.width + sx) * 4;
            return Color{p[0], p[1], p[2], p[3]};
        });
    }

    void box(double x, double y, double w, double h, double radius, Color ink) {
        paint(x, y, x + w, y + h, [&](double px, double py) {
            const double dx = px - std::clamp(px, x + radius, x + w - radius);
            const double dy = py - std::clamp(py, y + radius, y + h - radius);
            return coverage(ink, std::sqrt(dx * dx + dy * dy) - radius);
        });
    }

    void stroke(double x, double y, Color ink, std::initializer_list<Point> path) {
        constexpr double radius = 0.76;
        const double bleed = radius + 0.5 / scale_;
        for (std::size_t i = 1; i < path.size(); ++i) {
            const auto* a = path.begin() + i - 1;
            const auto* b = a + 1;
            const double dx = b->x - a->x, dy = b->y - a->y;
            const double length2 = dx * dx + dy * dy;
            if (!length2) continue;
            paint(x + std::min(a->x, b->x) - bleed, y + std::min(a->y, b->y) - bleed,
                  x + std::max(a->x, b->x) + bleed, y + std::max(a->y, b->y) + bleed,
                  [&](double px, double py) {
                      px -= x + a->x;
                      py -= y + a->y;
                      const auto t = std::clamp((px * dx + py * dy) / length2, 0., 1.);
                      px -= t * dx;
                      py -= t * dy;
                      return coverage(ink, std::sqrt(px * px + py * py) - radius);
                  });
        }
    }
};

// A fixed, hand-drawn "xing yu" sample keeps package creation independent of
// installed fonts and the desktop. Use the horizontal candidate list palette.
constexpr double entry = 64, row = 30, gap = 6;

void candidates(Canvas& canvas, const Project& p) {
    const auto text = color(p, "text", "#FFFFFF"), dim = color(p, "dim", "#9E9E9E");
    double x = p.edge, y = p.edge + 5;
    auto ink = p.colors.count("preedit") ? color(p, "preedit", "#FFFFFF") : text;
    auto draw = [&](std::initializer_list<Point> path) { canvas.stroke(x, y, ink, path); };
    draw({{1,6},{8,16}}); draw({{8,6},{1,16}});
    draw({{12,6},{12,16}}); draw({{12,2},{12,2.5}});
    draw({{17,6},{17,16}}); draw({{17,9},{19,6.5},{22,6},{24,7},{25,9},{25,16}});
    draw({{37,8},{35,6},{32,6},{30,7.5},{29,10},{29,12},{30,14.5},{32,16},{35,16},{37,14}});
    draw({{37,6},{37,17},{36,19.5},{34,21},{31,21},{29,20}});
    draw({{48,6},{52,16}}); draw({{56,6},{51,19},{50,20.5},{48,21}});
    draw({{60,6},{60,13},{61,15},{63,16},{66,15.5},{68,13}});
    draw({{68,6},{68,16}});
    canvas.stroke(x, y, color(p, "focus", "#F5C518"), {{74,1},{74,20}});

    y += row + gap;
    canvas.box(x, y - 5, entry, row, 6, color(p, "blue", "#2F6FDE"));
    for (int i = 0; i < 3; ++i) {
        x = p.edge + entry * i + 6;
        ink = dim;
        if (i == 0) draw({{1,8},{4,6},{4,16}});
        if (i == 1) draw({{1,8},{2,6.5},{4,6},{6,7},{6.5,9},{6,10.5},{1,16},{7,16}});
        if (i == 2) {
            draw({{1,7},{3,6},{5,6},{6.5,7.5},{6,10},{4,11},{2.5,11}});
            draw({{4,11},{6,12},{6.5,14},{5,16},{2.5,16},{1,15}});
        }
        ink = i ? text : color(p, "chip_text", "#FFFFFF");
        x += 12;
        // 星
        draw({{3.5,2},{16.5,2},{16.5,8},{3.5,8},{3.5,2}}); draw({{4,5},{16,5}});
        draw({{5,10},{2,14}}); draw({{4,11.5},{17,11.5}}); draw({{5,15},{16,15}});
        draw({{10,9.5},{10,18}}); draw({{1.5,18},{18.5,18}});
        x += 20;
        if (i == 0) { // 语
            draw({{2,2},{4.5,4.5}}); draw({{1,8},{4,8},{4,17},{6.5,14.5}});
            draw({{7,2},{18,2}}); draw({{12,2},{10,10}}); draw({{8,6},{16,6},{16,10}});
            draw({{6.5,10},{19,10}}); draw({{8.5,13},{17,13},{17,18},{8.5,18},{8.5,13}});
        } else if (i == 1) { // 雨
            draw({{1,2},{19,2}}); draw({{10,2},{10,17}});
            draw({{2.5,18},{2.5,6},{17.5,6},{17.5,18},{15,18}});
            for (double dx : {5., 12.}) {
                draw({{dx,9},{dx + 2.5,11}}); draw({{dx,13},{dx + 2.5,15}});
            }
        } else { // 宇
            draw({{9,1},{11,4}}); draw({{2,7},{2,4},{18,4},{18,7}});
            draw({{5,8},{15,8}}); draw({{2,12},{18,12}}); draw({{10,8},{10,18},{7,18}});
        }
    }
}

} // namespace

Image plugin_preview(const Project& p, const PreviewArtwork& artwork) {
    const double w = entry * 3 + 2 * p.edge, h = row * 2 + gap + 2 * p.edge;
    if (!artwork.frame.width) {
        Canvas canvas(0, 0, w, h);
        canvas.box(0, 0, w, h, 10, color(p, "card", "#212121"));
        candidates(canvas, p);
        return canvas.take();
    }

    // One row of candidates, no alternative tiers. Both frame modes enclose
    // the same content. Use the rounded offsets and final PNG dimensions.
    const auto& f = *p.frame;
    const auto size = f.slice ? FrameSize{f.corner.width, f.corner.height, 0, 0} : frame_size(f.corner, f.sampling);
    const auto c = f.slice.value_or(Insets{int(size.dx), int(size.dy), int(size.dx), int(size.dy)});
    const auto& pad = f.padding;
    const auto cuts = frame_plan({0, 0, w, h, double(pad[0]), double(pad[1]), double(pad[2]), double(pad[3]),
                                  double(f.min_width), double(f.height), double(c[0]), double(c[1]), double(c[2]), double(c[3])});
    double left = cuts[0], top = cuts[4], right = cuts[3], bottom = cuts[7];
    struct Placement { std::size_t artwork_index; LayerBounds bounds; };
    std::vector<Placement> boxes;
    for (std::size_t i = 0; i < artwork.layers.size(); ++i) {
        const auto& [index, width, image] = artwork.layers[i];
        const auto& layer = p.layers[index];
        const double side = layer.side == "left" ? 0 : layer.side == "right" ? 1 : layer.side == "top" ? 2 : 3;
        const double mode = layer.align == "start" ? 0 : layer.align == "center" ? 1 : layer.align == "end" ? 2 :
                            layer.align == "repeat" ? 3 : layer.align == "space-between" ? 4 : 5;
        auto [x, y, dw, dh, step, copies] = decoration_plan({
            cuts[0], cuts[4], cuts[3] - cuts[0], cuts[7] - cuts[4],
            double(width), double(width) * image.height / image.width, 0, 1,
            std::round(layer.x), std::round(layer.y), side, mode, double(layer.spacing), double(layer.count)});
        for (int j = 0; j < copies; ++j, x += step) {
            left = std::min(left, x);
            top = std::min(top, y);
            right = std::max(right, x + dw);
            bottom = std::max(bottom, y + dh);
            boxes.push_back({i, {x, y, dw, dh}});
        }
    }
    Canvas canvas(left, top, right, bottom);
    auto decorate = [&](const char* plane) {
        for (const auto& [index, bounds] : boxes) {
            const auto& layer = artwork.layers[index];
            if (p.layers[layer.index].plane == plane)
                canvas.decoration(layer.pixels, bounds);
        }
    };
    decorate("background");
    const std::uint32_t xs[] = {0, unsigned(c[0]), size.width - unsigned(c[2]), size.width};
    const std::uint32_t ys[] = {0, unsigned(c[1]), size.height - unsigned(c[3]), size.height};
    for (int y = 0; y < 3; ++y)
        for (int x = 0; x < 3; ++x)
            canvas.bitmap(artwork.frame, {cuts[x], cuts[y + 4], cuts[x + 1] - cuts[x], cuts[y + 5] - cuts[y + 4]},
                          {xs[x], ys[y], xs[x + 1] - xs[x], ys[y + 1] - ys[y]});
    decorate("foreground");
    candidates(canvas, p);
    return canvas.take();
}

} // namespace studio
