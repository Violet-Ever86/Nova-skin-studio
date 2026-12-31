#pragma once

#include <array>
#include <cstdint>
#include <filesystem>
#include <map>
#include <optional>
#include <stdexcept>
#include <string>
#include <string_view>
#include <vector>

namespace studio {

using Bytes = std::vector<std::uint8_t>;
using Assets = std::map<std::string, Bytes>;
inline constexpr std::size_t max_json_bytes = 1 << 20;
inline constexpr std::size_t max_asset_bytes = 16 << 20;
inline constexpr std::size_t max_assets = 128;
inline constexpr std::size_t max_total_bytes = 64 << 20;
inline constexpr std::size_t max_pixels = 16 << 20;
inline constexpr std::uint32_t max_edge = 8192;

enum class Code { format = 1, limit, io, unsupported, integrity, argument, internal };
struct Error : std::runtime_error {
    Code code;
    Error(Code category, const std::string& message) : std::runtime_error(message), code(category) {}
};

struct Image {
    std::uint32_t width, height;
    Bytes rgba;
};
struct Rect { std::uint32_t x, y, width, height; };
struct Sampling {
    int side = 4; // top, bottom, left, right, top-left, top-right, bottom-left, bottom-right
    int radius = 0;
    bool mirror = true;
};
struct FrameSize { std::uint32_t width, height, dx, dy; };
FrameSize frame_size(Rect region, Sampling sampling);
void check_sample(const Image& image, Rect region, Sampling sampling);
Image sample_frame(const Image& image, Rect region, Sampling sampling);
std::size_t rgba_size(std::uint32_t width, std::uint32_t height);
Image decode_png(const Bytes& data, std::size_t pixel_budget = max_pixels);
Bytes encode_png(const Image& image);
void check_corner(const Image& image, Rect region);
Image mirror_corner(const Image& image, Rect region);
Image transform(const Image& image, unsigned clockwise_quarters, unsigned scale);
Image resize_layer(const Image& image, std::uint32_t width, std::uint32_t height, double opacity = 1);
Image bake_layer(const Image& image, double angle, double scale, double opacity, unsigned density = 1);

using Insets = std::array<int, 4>; // left, top, right, bottom
struct Frame {
    std::string asset;
    Rect corner{};
    Insets padding{};
    int min_width = 0, height = 0;
    std::string layout = "classic";
    Sampling sampling{};
    std::optional<Insets> slice; // Already assembled nine-patch from an installed theme.
};
struct Component {
    std::string asset;
    Insets slice{}, padding{};
    int opacity = 100;
};
struct Layer {
    std::string id, asset;
    std::string plane = "foreground", side = "right", align = "center";
    double x = 0, y = 0, angle = 0, scale = 1, opacity = 1;
    int original_width = 0; // Logical width read from skin.yaml, zero for a new PNG.
    std::string avoid = "none";
    int spacing = 64, count = 3;
};
struct ThemeFont {
    std::string face, mono;
    double size = 15;
    std::string latin;
    std::string preedit_face;
};
struct AppearanceOptions {
    double preedit_size = 0, preedit_gap = 6, column_gap = 12, row_height = 1.5, chip_height = 1.6;
    double card_radius = 10, chip_radius = 6;
    std::string preedit_position = "auto", backdrop = "auto", connector = "bar", branch = "rounded";
    std::string divider = "none", separator = "space", selected_char = "invert", preview_alt = "dashed";
    std::string mode = "segmented", candidate_direction = "vertical";
    std::optional<int> item_gap = std::nullopt;
    std::string candidate_container = "pills", highlight = "fill", label_format = "plain";
    double chip_border = 0, card_border = 0;
    std::string chip_fill = "solid";

    bool has_panel_options() const {
        return mode != "segmented" || candidate_direction != "vertical" || item_gap ||
               candidate_container != "pills" || highlight != "fill" || label_format != "plain" ||
               chip_border != 0 || card_border != 0 || chip_fill != "solid";
    }
};
struct Project {
    std::string id, title, author, source, license;
    std::uint64_t revision = 1;
    std::string appearance = "dark";
    std::map<std::string, std::string> colors;
    int edge = 8, chip_padding = 8;
    std::optional<ThemeFont> font;
    std::optional<Frame> frame;
    std::vector<Layer> layers;
    Assets assets;
    AppearanceOptions options;
    int skin_version = 1;
    std::optional<Frame> frameless;
    std::map<std::string, Component> components;
    bool uses_skin_v2() const { return skin_version == 2 || !components.empty(); }
};

std::string sha256(const Bytes& data);
std::string sha256(const std::uint8_t* data, std::size_t size);
bool is_digest(std::string_view value);
void validate(const Project& project);
std::string preview_theme(const Project& project);
std::string serialize(const Project& project);
// Only for an unmodified project returned by deserialize.
std::string encode_validated(const Project& project);
Project deserialize(std::string_view json, Assets assets);
using Files = std::map<std::string, Bytes>;
Files export_files(const Project& project, bool images, bool publish = false);
void write_plugin(const std::filesystem::path& path, const Project& project, bool images, bool publish = false);

} // namespace studio
