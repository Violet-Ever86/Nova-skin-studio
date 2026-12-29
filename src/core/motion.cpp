#include "core/motion.hpp"

#include <algorithm>

namespace studio::motion {

Timeline::Timeline(const std::vector<Patch>& patches, std::optional<std::uint16_t> repeats)
    : plays_(!repeats ? 1u : *repeats == 0 ? 0u : 1u + *repeats) {
    if (patches.empty()) throw Error(Code::format, "No animation frames");
    if (patches.size() > 2048) throw Error(Code::limit, "More than 2048 GIF frames");
    std::vector<std::uint32_t> ends;
    std::uint32_t duration = 0;
    for (const auto& patch : patches) {
        duration += patch.delay_cs ? patch.delay_cs * 10u : 100u;
        if (duration > 3600000) throw Error(Code::limit, "GIF exceeds one hour per play");
        ends.push_back(duration);
    }
    // Anchor consecutive fast frames to a single clock, retaining slow boundaries.
    std::uint32_t origin = 0, tick = 1;
    for (std::size_t i = 0; i < ends.size();) {
        const auto boundary = origin + (tick * 1000 + 29) / 30;
        auto end = std::max(ends[i], boundary);
        if (end + 33 > duration) end = duration;
        samples_.push_back({i, end});
        while (i < ends.size() && ends[i] <= end) ++i;
        if (end > boundary) {
            origin = end;
            tick = 1;
        } else {
            ++tick;
        }
    }
}

Playback Timeline::at(std::uint64_t elapsed_ms, bool visible) const {
    if (samples_.empty()) throw Error(Code::argument, "Missing animation timeline");
    const auto duration = samples_.back().end_ms;
    const auto cycle = elapsed_ms / duration;
    if (samples_.size() == 1 || (plays_ && cycle >= plays_))
        return {samples_.size() - 1, 0};
    const auto local = static_cast<std::uint32_t>(elapsed_ms % duration);
    const auto it = std::upper_bound(samples_.begin(), samples_.end(), local,
        [](std::uint32_t time, Sample sample) { return time < sample.end_ms; });
    const auto tile = static_cast<std::size_t>(it - samples_.begin());
    const bool final = plays_ && cycle + 1 == plays_ && tile + 1 == samples_.size();
    return {tile, visible && !final ? it->end_ms - local : 0u};
}

namespace {

Image make_atlas(std::uint32_t w, std::uint32_t h, std::uint32_t count,
                 std::uint32_t edge, std::uint32_t pixels) {
    if (w > edge || h > edge || w > pixels / h)
        throw Error(Code::limit, "Frame exceeds atlas budget");
    if (count == 1) return {};
    std::uint32_t best = 0, slots = 0;
    for (std::uint32_t cols = 1; cols <= std::min(count, edge / w); ++cols) {
        const auto rows = (count + cols - 1) / cols;
        if (rows <= edge / h && (!best || rows * cols < slots)) {
            best = cols;
            slots = rows * cols;
        }
    }
    if (!best || slots > pixels / w / h)
        throw Error(Code::limit, "Animation atlas exceeds the size or pixel limit");
    const auto width = best * w, height = slots / best * h;
    return {width, height, Bytes(rgba_size(width, height))};
}

void store_tile(const Image& canvas, Image& atlas, std::size_t index) {
    const auto cols = atlas.width / canvas.width;
    const auto x = index % cols * canvas.width, y = index / cols * canvas.height;
    for (std::uint32_t row = 0; row < canvas.height; ++row)
        std::copy_n(canvas.rgba.data() + row * canvas.width * 4, canvas.width * 4,
                    atlas.rgba.data() + ((row + y) * atlas.width + x) * 4);
}

} // namespace

Animation compose(std::uint32_t width, std::uint32_t height, const std::vector<Patch>& patches,
                  std::optional<std::uint16_t> repeats, const Decode& decode,
                  std::uint32_t edge, std::uint32_t pixels) {
    if (!decode) throw Error(Code::argument, "Missing patch decoder");
    if (width > 2048 || height > 2048) throw Error(Code::limit, "GIF canvas exceeds 2048 pixels per edge");
    const auto size = rgba_size(width, height);
    Animation result{Timeline(patches, repeats), {}, {}};
    std::size_t work = 0;
    for (const auto& patch : patches) {
        const auto& r = patch.area;
        if (!r.width || !r.height || r.x >= width || r.y >= height ||
            r.width > width - r.x || r.height > height - r.y)
            throw Error(Code::format, "Invalid GIF patch bounds");
        if (patch.disposal != Disposal::keep && patch.disposal != Disposal::clear &&
            patch.disposal != Disposal::previous)
            throw Error(Code::format, "Invalid GIF disposal");
        work += r.width * r.height;
        if (work > (48u << 20)) throw Error(Code::limit, "GIF patch pixel limit exceeded");
    }
    const auto& samples = result.timeline.samples();
    result.atlas = make_atlas(width, height, static_cast<std::uint32_t>(samples.size()),
                             std::min(edge, max_edge), std::min(pixels, 12u << 20));
    Image canvas{width, height, Bytes(size)};
    Bytes saved;
    std::size_t next = 0;
    for (std::size_t i = 0; i < patches.size(); ++i) {
        const auto& patch = patches[i];
        const auto& r = patch.area;
        const auto local = decode(i);
        if (local.width != r.width || local.height != r.height ||
            local.rgba.size() != rgba_size(r.width, r.height))
            throw Error(Code::format, "Decoded GIF patch dimensions disagree");
        const auto stride = r.width * 4;
        auto row = [&](std::uint32_t y) { return canvas.rgba.data() + ((r.y + y) * width + r.x) * 4; };
        if (patch.disposal == Disposal::previous) saved.resize(local.rgba.size());
        for (std::uint32_t y = 0; y < r.height; ++y) {
            auto* dest = row(y);
            if (patch.disposal == Disposal::previous)
                std::copy_n(dest, stride, saved.data() + y * stride);
            for (std::uint32_t x = 0; x < stride; x += 4) {
                const auto* pixel = local.rgba.data() + y * stride + x;
                if (!pixel[3]) continue;
                if (pixel[3] != 255) throw Error(Code::format, "GIF patch alpha must be binary");
                std::copy_n(pixel, 4, dest + x);
            }
        }
        if (next < samples.size() && samples[next].source == i) {
            if (!next) result.first = canvas;
            if (samples.size() > 1) store_tile(canvas, result.atlas, next);
            ++next;
        }
        // Even frames skipped by the sampler can affect the next visible tile.
        if (patch.disposal == Disposal::keep) continue;
        for (std::uint32_t y = 0; y < r.height; ++y) {
            if (patch.disposal == Disposal::previous)
                std::copy_n(saved.data() + y * stride, stride, row(y));
            else
                std::fill_n(row(y), stride, std::uint8_t{0});
        }
    }
    return result;
}

} // namespace studio::motion
