#pragma once

#include "studio.hpp"

#include <functional>

namespace studio::motion {

// The decoder supplies a local, uncomposited GIF patch with binary alpha.
enum class Disposal { keep, clear, previous };
struct Patch {
    Rect area;
    std::uint16_t delay_cs;
    Disposal disposal = Disposal::keep;
};

struct Sample {
    std::size_t source;
    std::uint32_t end_ms;
};
struct Playback {
    std::size_t tile;
    std::uint32_t next_ms; // Zero means no redraw is scheduled.
};

class Timeline {
public:
    // Missing loop extension plays once. Zero repeats means unbounded playback.
    Timeline(const std::vector<Patch>& patches, std::optional<std::uint16_t> repeats);
    const std::vector<Sample>& samples() const { return samples_; }
    std::uint32_t plays() const { return plays_; }
    Playback at(std::uint64_t elapsed_ms, bool visible = true) const;
private:
    std::vector<Sample> samples_;
    std::uint32_t plays_;
};

struct Animation {
    Timeline timeline;
    Image first;
    Image atlas; // Empty for a single sample. Tiles have the dimensions of first.
};

using Decode = std::function<Image(std::size_t)>;
Animation compose(std::uint32_t width, std::uint32_t height, const std::vector<Patch>& patches,
                  std::optional<std::uint16_t> repeats, const Decode& decode,
                  std::uint32_t edge = max_edge, std::uint32_t pixels = 12u << 20);

} // namespace studio::motion
