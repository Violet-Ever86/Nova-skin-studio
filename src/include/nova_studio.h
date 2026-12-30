#ifndef NOVA_STUDIO_H
#define NOVA_STUDIO_H

#include <stdint.h>

#if defined(_WIN32)
#  if defined(NOVA_STUDIO_BUILD)
#    define NS_API __declspec(dllexport)
#  else
#    define NS_API __declspec(dllimport)
#  endif
#else
#  define NS_API __attribute__((visibility("default")))
#endif

#ifdef __cplusplus
extern "C" {
#endif

/* Internal editor ABI. All lengths count bytes, excluding any terminator. */
#define NS_ABI_VERSION 7u
#define NS_SHA256_LENGTH 64u

typedef struct ns_project ns_project;
typedef struct ns_image ns_image;
typedef struct ns_bytes {
    const uint8_t *data;
    uint64_t size;
} ns_bytes;

typedef int32_t ns_status;
enum {
    NS_OK = 0,
    NS_FORMAT = 1,
    NS_LIMIT = 2,
    NS_IO = 3,
    NS_UNSUPPORTED = 4,
    NS_INTEGRITY = 5,
    NS_ARGUMENT = 6,
    NS_INTERNAL = 7
};

NS_API uint32_t ns_abi_version(void);
/* UTF-8 diagnostic valid until the next status-returning call on this thread. */
NS_API const char *ns_last_error(uint64_t *size);
/* Writes exactly 64 lowercase hex characters, without a terminator. */
NS_API ns_status ns_sha256(const uint8_t *data, uint64_t size, char out[NS_SHA256_LENGTH]);

/* Each successful ns_create call yields an immutable snapshot. Inputs are copied.
   To edit, pass the revised JSON and all referenced assets to ns_create again.
   On failure *out is NULL. Release each successful handle exactly once. */
NS_API ns_status ns_create(const char *json, uint64_t size, const ns_bytes *assets,
                           uint32_t count, ns_project **out);
/* Write a new .novaplugin without replacing an existing file. 0 = base, 1 = static v1 (save),
   2 = static v1 with display-sized decoration PNGs (publish). */
NS_API ns_status ns_export(const ns_project *project, const char *path, uint64_t size, uint32_t images);
NS_API void ns_release(ns_project *project);

/* Both views borrow memory until ns_release. Copy bytes before closing the handle.
   JSON and paths use UTF-8. Asset names are lowercase SHA-256 hex strings. */
NS_API ns_status ns_json(const ns_project *project, ns_bytes *out);
NS_API ns_status ns_asset(const ns_project *project, const char *digest, uint64_t size,
                          ns_bytes *out);

/* Decode a PNG. Pass NULL for the original, or an x,y,width,height selection
   to mirror into a frame. *out is NULL on failure. The tightly packed,
   top-down, straight-alpha RGBA8 view is borrowed until ns_image_release. */
NS_API ns_status ns_pixels(const uint8_t *data, uint64_t size, const uint32_t corner[4],
                           ns_image **out);
/* Sample a PNG region (x, y, width, height) into a frame. Sides 0..3 are top,
   bottom, left, right and require at least 2x2 pixels. Corners 4..7 are top-left,
   top-right, bottom-left, bottom-right. Edges accept radius 0..256 in pixels
   and mirror 0 or 1. Corners require radius 0 and mirror 1.
   Side 4 with radius 0 and mirror 1 reproduces the ns_pixels corner behavior.
   ns_sample_size computes width, height, dx, dy without decoding a PNG. Only
   ns_sample can check the region against the source. On failure the size array
   is zeroed or *out is NULL. The image follows the ns_pixels ownership rules. */
NS_API ns_status ns_sample_size(const uint32_t region[4], int32_t side, int32_t radius,
                               uint32_t mirror, uint32_t output[4]);
NS_API ns_status ns_sample(const uint8_t *data, uint64_t size, const uint32_t region[4],
                          int32_t side, int32_t radius, uint32_t mirror, ns_image **out);
NS_API ns_status ns_image_view(const ns_image *image, uint32_t *width, uint32_t *height,
                              ns_bytes *rgba);
NS_API void ns_image_release(ns_image *image);

/* Logical units, x rightwards and y downwards. Rectangles are x,y,width,height.
   The host selects the content rectangle (main row for layered layouts).
   Input: content rect, padding L/T/R/B, minimum width, minimum height (0 = auto),
   slice L/T/R/B. Output: four x cuts then four y cuts including outer edges. */
NS_API ns_status ns_frame_plan(const double input[14], double output[8]);
/* Input: frame rect, image width and height, clockwise degrees, scale, x, y,
   side (0 left, 1 right, 2 top, 3 bottom), align (0 start, 1 center, 2 end).
   Output: transformed axis-aligned bounding rectangle, anchored inside the
   frame before applying the offset. Both plan calls zero the output on error. */
NS_API ns_status ns_layer_plan(const double input[12], double output[4]);

/* Layer input extended with mode 3 repeat, 4 space-between, 5 stretch
   on horizontal edges, followed by spacing and count. Output is the first
   rectangle, horizontal advance and actual copy count (possibly zero). */
NS_API ns_status ns_decoration_plan(const double input[14], double output[6]);

/* Build a preview from a style-only project. The measure callback runs
   synchronously with UTF-8 text, role and size in logical pixels. Return
   a negative width to abort. Copy the JSON view before releasing the
   display. Builds without nova-ui return NS_UNSUPPORTED. */
typedef struct ns_display ns_display;
typedef double (*ns_measure)(const char*, int32_t, double, void*);
NS_API ns_status ns_preview(const ns_project* project, int32_t scene, ns_measure measure,
                            void* user, ns_display** out, ns_bytes* json);
NS_API ns_status ns_focus_preview(const ns_project* project, int32_t scene, int32_t selected,
                                  ns_measure measure, void* user, ns_display** out, ns_bytes* json);
/* Slots in order: preedit, candidates, generic chip, blue, purple, orange,
   green, focus. image is a caller-assigned id (0..7) shared by repeated
   assets. No image data crosses the layout bridge. */
typedef struct ns_preview_component {
    int32_t slot, image, width, height;
    int32_t slice[4], padding[4], opacity;
} ns_preview_component;
/* Scenes 9-13 exercise five word states, mixed input, a selected character,
   the same five states above the caret, and a short phrase. alternative is
   a one-based PIN hit value, zero for the default. enhanced enables the
   expanded sample data in existing editor scenes. */
NS_API ns_status ns_panel_preview(const ns_project* project, int32_t scene, int32_t selected,
    int32_t alternative, uint32_t enhanced, const ns_preview_component* components,
    uint32_t count, ns_measure measure, void* user, ns_display** out, ns_bytes* json);
NS_API void ns_display_release(ns_display* display);

/* Optional nova-ui effect adapter. No edits or script execution. Info is
   anchor, frame count, PNG offset, atlas width and height. */
typedef struct ns_effect ns_effect;
NS_API uint32_t ns_fx_version(void);
NS_API ns_status ns_fx_open(const uint8_t* data, uint64_t size, ns_effect** out, int32_t info[5]);
/* Optional target query. 0 keeps existing behaviour. 1 is the main input
   region, 2 the whole alternative list, and 3 the current alternative. */
NS_API uint32_t ns_fx_target_version(void);
NS_API uint32_t ns_fx_target(const ns_effect* effect);
NS_API void ns_fx_release(ns_effect* effect);
/* panel is x,y,w,h. output is source and destination rectangles. */
NS_API ns_status ns_fx_sample(const ns_effect* effect, const double panel[4], uint64_t elapsed,
                              uint64_t quiet, double output[8], uint32_t* next_ms);
/* Same panel and output format. Upward panels expand away from the caret. */
NS_API ns_status ns_fx_sample_layout(const ns_effect* effect, const double panel[4], uint64_t elapsed,
                                     uint64_t quiet, uint32_t upward, double output[8], uint32_t* next_ms);
/* Focus handles are per preview, not shared with the immutable document.
   input is panel x,y,w,h followed by the focused box x,y,w,h. */
NS_API uint32_t ns_focus_version(void);
NS_API ns_status ns_focus_sample(ns_effect* player, const double input[8], uint64_t elapsed,
                                 uint32_t reduced, double output[8], uint32_t* next_ms);
NS_API ns_status ns_focus_png(const uint8_t* data, uint64_t size, ns_display** owner, ns_bytes* encoded);
/* One local straight RGBA patch at a time. Each descriptor is
   left,top,width,height,delay in centiseconds,disposal (0/1/2).
   The encoded .novafx view is valid until ns_display_release. */
typedef int (*ns_decode_patch)(uint32_t, uint8_t*, uint64_t, void*);
NS_API ns_status ns_gif_import(uint32_t w, uint32_t h, int32_t repeats, const uint32_t* descriptors,
                               uint32_t count, ns_decode_patch decode, void* user,
                               ns_display** owner, ns_bytes* encoded);

#ifdef __cplusplus
}
#endif
#undef NS_API
#endif
