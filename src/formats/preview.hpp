#pragma once

#include "studio.hpp"

#include <utility>

namespace studio {

// These are the final sampled and baked pixels, in export order. Retain the
// original layer index for anchors, even when several layers share a PNG.
struct PreviewArtwork {
    Image frame{};
    struct LayerImage {
        std::size_t index;
        std::uint32_t display_width;
        Image pixels;
    };
    std::vector<LayerImage> layers;
};

Image plugin_preview(const Project& project, const PreviewArtwork& artwork);

} // namespace studio
