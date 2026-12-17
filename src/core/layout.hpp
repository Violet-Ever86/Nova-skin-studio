#pragma once

#include <array>

namespace studio {

// Fixed-size value types use the field order documented in nova_studio.h.
using FrameInput = std::array<double, 14>;
using FrameCuts = std::array<double, 8>;
using LayerInput = std::array<double, 12>;
using LayerBounds = std::array<double, 4>;

using DecorationInput = std::array<double, 14>;
using DecorationPlan = std::array<double, 6>;

DecorationPlan decoration_plan(const DecorationInput& input);
FrameCuts frame_plan(const FrameInput& input);
LayerBounds layer_plan(const LayerInput& input);

} // namespace studio
