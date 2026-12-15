#pragma once

#include "studio.hpp"

#include <utility>

namespace studio {

// These are the final sampled and baked pixels, in export order. Retain the
// original layer index for anchors, even when several layers share a PNG.
struct PreviewArtwork {
    Image frame{};
    std::vector<std::pair<std::size_t, Image>> layers;
};

Image plugin_preview(const Project& project, const PreviewArtwork& artwork);

} // namespace studio
