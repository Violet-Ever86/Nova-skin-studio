#include "nova_studio.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#ifdef _WIN32
#include <direct.h>
#include <process.h>
#include <wchar.h>
#define WIDE_(s) L##s
#define WIDE(s) WIDE_(s)
#else
#include <sys/stat.h>
#include <unistd.h>
#endif

#define CHECK(expr) do { if (!(expr)) { \
    fprintf(stderr, "bridge_test line %d: %s (%s)\n", __LINE__, #expr, ns_last_error(NULL)); \
    result = EXIT_FAILURE; goto cleanup; \
} } while (0)

#define NAME "方格灯.novaplugin"
#define HEADER "{\"schemaVersion\":1,\"id\":\"demo\",\"title\":\"方格灯\",\"author\":\"\",\"source\":\"\",\"license\":\"\"," \
    "\"style\":{\"appearance\":\"dark\",\"colors\":{},\"edge\":8,\"chipPadding\":8},\"layers\":[],\"revision\":"
static const char base[] = HEADER "1,\"frame\":null}";
static const char framed[] = HEADER "2,\"frame\":{\"asset\":\"%.*s\",\"corner\":[0,0,9,9],"
    "\"padding\":[8,8,8,8],\"minWidth\":120,\"height\":0,\"layout\":\"classic\"}}";

static double measure(const char* text, int32_t role, double size, void* user) {
    (void)role;
    return user ? -1 : strlen(text) * size * 0.5;
}

int main(void) {
    int result = EXIT_SUCCESS, length;
    ns_project *a = NULL, *b = NULL;
    ns_image *image = NULL, *sample = NULL;
    ns_bytes rgba = {0}, sampled = {0};
    uint32_t w = 0, h = 0, corner[4] = {0, 0, 9, 9};
    uint32_t dimensions[4], region[4] = {1, 2, 6, 3};
    int side;
    ns_display* display = NULL;
    ns_bytes preview = {0};
    const double frame[14] = {0, 0, 64, 32, 8, 8, 8, 8, 120, 0, 8, 8, 8, 8};
    double layer[12] = {-8, -8, 120, 48, 6, 8, 90, 2, 12, 0, 1, 1};
    double cuts[8], bounds[4];
    ns_bytes json = {0}, copy = {0}, asset = {0}, duplicates[2];
    char dir[64], path[128], document[512], digest[NS_SHA256_LENGTH];
    uint8_t png[1024];
    uint64_t error_size;
    FILE *fixture = NULL;
#ifdef _WIN32
    wchar_t wide_path[128];
    snprintf(dir, sizeof dir, "bridge-%d", _getpid());
    swprintf(wide_path, 128, L"%hs/" WIDE(NAME), dir);
    if (_mkdir(dir) != 0) return EXIT_FAILURE;
#else
    snprintf(dir, sizeof dir, "bridge-%ld", (long)getpid());
    if (mkdir(dir, 0700) != 0) return EXIT_FAILURE;
#endif
    snprintf(path, sizeof path, "%s/" NAME, dir);
    CHECK(NS_ABI_VERSION == 7u && ns_abi_version() == NS_ABI_VERSION);
    CHECK(ns_export(NULL, NULL, 0, 0) == NS_ARGUMENT);
    CHECK(ns_frame_plan(frame, cuts) == NS_OK);
    CHECK(cuts[0] == -8 && cuts[2] == 104 && cuts[3] == 112 && cuts[7] == 40);
    CHECK(ns_frame_plan(NULL, cuts) == NS_ARGUMENT && cuts[0] == 0 && cuts[7] == 0);
    CHECK(ns_frame_plan(frame, NULL) == NS_ARGUMENT);
    CHECK(ns_layer_plan(layer, bounds) == NS_OK);
    CHECK(bounds[0] == 108 && bounds[1] == 10 && bounds[2] == 16 && bounds[3] == 12);
    layer[10] = 4;
    CHECK(ns_layer_plan(layer, bounds) == NS_ARGUMENT && bounds[0] == 0 && bounds[3] == 0);
    CHECK(ns_layer_plan(NULL, bounds) == NS_ARGUMENT);
    CHECK(ns_layer_plan(layer, NULL) == NS_ARGUMENT);
    ns_image_release(NULL);
    CHECK(ns_image_view(NULL, &w, &h, &rgba) == NS_ARGUMENT);
    CHECK(ns_pixels(NULL, 1, NULL, &image) == NS_ARGUMENT && !image);
    CHECK(ns_pixels(png, 0, NULL, &image) == NS_ARGUMENT && !image);
    CHECK(ns_pixels(png, UINT64_MAX, NULL, &image) == NS_LIMIT && !image);
    CHECK(ns_sample_size(corner, 4, 0, 1, dimensions) == NS_OK);
    CHECK(dimensions[0] == 17 && dimensions[1] == 17 && dimensions[2] == 8 && dimensions[3] == 8);
    CHECK(ns_sample_size(NULL, 4, 0, 1, dimensions) == NS_ARGUMENT);
    CHECK(!dimensions[0] && !dimensions[1] && !dimensions[2] && !dimensions[3]);
    CHECK(ns_sample_size(corner, 4, 0, 1, NULL) == NS_ARGUMENT);
    CHECK(ns_sample_size(corner, -1, 0, 1, dimensions) == NS_ARGUMENT);
    CHECK(ns_sample_size(corner, 8, 0, 1, dimensions) == NS_ARGUMENT);
    CHECK(ns_sample_size(corner, 0, -1, 1, dimensions) == NS_ARGUMENT);
    CHECK(ns_sample_size(corner, 0, 0, 2, dimensions) == NS_ARGUMENT);
    CHECK(ns_sample_size(corner, 0, 257, 1, dimensions) == NS_FORMAT);
    CHECK(ns_sample_size(corner, 4, 0, 0, dimensions) == NS_FORMAT);
    CHECK(ns_sample_size(corner, 4, 1, 1, dimensions) == NS_FORMAT);
    CHECK(ns_sample(NULL, 1, corner, 4, 0, 1, &sample) == NS_ARGUMENT && !sample);
    CHECK(ns_sample(png, UINT64_MAX, corner, 4, 0, 1, &sample) == NS_LIMIT && !sample);
    ns_release(NULL);
    CHECK(ns_create("{", 1, NULL, 0, &a) == NS_FORMAT && !a);
    CHECK(ns_create(base, strlen(base), NULL, 1, &a) == NS_ARGUMENT);
    CHECK(ns_create(base, UINT64_MAX, NULL, 0, &a) == NS_LIMIT);
    CHECK(ns_create(base, strlen(base), &asset, UINT32_MAX, &a) == NS_LIMIT);
    CHECK(ns_create(base, strlen(base), &asset, 1, &a) == NS_ARGUMENT);
    CHECK(ns_sha256(NULL, 1, digest) == NS_ARGUMENT);
    CHECK(ns_sha256(NULL, 0, digest) == NS_OK);
    CHECK(memcmp(digest, "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", 64) == 0);
    CHECK(ns_sha256(png, UINT64_MAX, digest) == NS_LIMIT);
    CHECK(ns_json(NULL, &json) == NS_ARGUMENT && !json.data && !json.size);

    CHECK(ns_create(base, strlen(base), NULL, 0, &a) == NS_OK && a);
    CHECK(ns_last_error(&error_size)[0] == 0 && error_size == 0);
    CHECK(ns_fx_target(NULL) == 0);
    CHECK(ns_preview(a, 14, measure, NULL, &display, &preview) == NS_ARGUMENT);
    CHECK(ns_panel_preview(a, 9, 0, 5, 1, NULL, 0, measure, NULL, &display, &preview) == NS_ARGUMENT);
    CHECK(ns_panel_preview(a, 9, 0, 1, 1, NULL, 1, measure, NULL, &display, &preview) == NS_ARGUMENT);
    CHECK(!display && !preview.data && !preview.size);
#ifdef STUDIO_EXPECT_NOVA_UI
    CHECK(ns_preview(a, 1, measure, a, &display, &preview) == NS_FORMAT);
    CHECK(!display && !preview.data && !preview.size);
    for (int scene = 11; scene <= 13; ++scene) {
        CHECK(ns_preview(a, scene, measure, NULL, &display, &preview) == NS_OK);
        CHECK(display && preview.data && preview.size);
        ns_display_release(display);
    }
    CHECK(ns_preview(a, 9, measure, NULL, &display, &preview) == NS_OK);
    ns_display_release(display);
    CHECK(ns_panel_preview(a, 10, 1, 2, 1, NULL, 0, measure, NULL, &display, &preview) == NS_OK);
    ns_display_release(display);
    CHECK(ns_preview(a, 7, measure, NULL, &display, &preview) == NS_OK);
    CHECK(display && preview.data && preview.size && preview.data[0] == '{');
#else
    CHECK(ns_preview(a, 7, measure, NULL, &display, &preview) == NS_UNSUPPORTED);
    CHECK(!display && !preview.data && !preview.size);
#endif
    CHECK(ns_json(a, &json) == NS_OK && json.size > 0);
    CHECK(ns_export(a, "a\0b", 3, 0) == NS_ARGUMENT);
    CHECK(ns_export(a, "\xed\xa0\x80", 3, 0) == NS_ARGUMENT);
    CHECK(ns_export(a, "\xf0\x9f", 2, 0) == NS_ARGUMENT);
    CHECK(ns_export(a, path, strlen(path), 3) == NS_ARGUMENT);
    CHECK(ns_last_error(&error_size)[0] && error_size > 0);
    CHECK(ns_create((const char *)json.data, json.size, NULL, 0, &b) == NS_OK && b);
    CHECK(ns_json(b, &copy) == NS_OK && json.size == copy.size);
    CHECK(memcmp(json.data, copy.data, (size_t)json.size) == 0);
    ns_release(b);
    b = NULL;

#ifdef _WIN32
    CHECK(_wfopen_s(&fixture, WIDE(STUDIO_FIXTURES) L"/source/corner.png", L"rb") == 0);
#else
    fixture = fopen(STUDIO_FIXTURES "/source/corner.png", "rb");
    CHECK(fixture);
#endif
    asset.data = png;
    asset.size = fread(png, 1, sizeof png, fixture);
    CHECK(asset.size && feof(fixture) && !ferror(fixture));
    CHECK(ns_pixels(png, asset.size, NULL, NULL) == NS_ARGUMENT);
    CHECK(ns_pixels(png, 1, NULL, &image) == NS_FORMAT && !image);
    CHECK(ns_pixels(png, asset.size, NULL, &image) == NS_OK && image);
    CHECK(ns_image_view(image, &w, &h, &rgba) == NS_OK);
    CHECK(w == 9 && h == 9 && rgba.size == 9 * 9 * 4 && rgba.data);
    CHECK(ns_image_view(image, NULL, &h, &rgba) == NS_ARGUMENT && !h && !rgba.data && !rgba.size);
    CHECK(ns_image_view(image, &w, NULL, &rgba) == NS_ARGUMENT && !w);
    CHECK(ns_image_view(image, &w, &h, NULL) == NS_ARGUMENT);
    ns_image_release(image);
    image = NULL;
    corner[0] = 1;
    CHECK(ns_pixels(png, asset.size, corner, &image) == NS_FORMAT && !image);
    CHECK(ns_sample(png, asset.size, corner, 4, 0, 1, &sample) == NS_FORMAT && !sample);
    corner[0] = 0;
    CHECK(ns_pixels(png, asset.size, corner, &image) == NS_OK && image);
    CHECK(ns_image_view(image, &w, &h, &rgba) == NS_OK);
    CHECK(w == 17 && h == 17 && rgba.size == 17 * 17 * 4 && rgba.data);
    CHECK(memcmp(rgba.data, rgba.data + 16 * 17 * 4, 17 * 4) == 0);
    CHECK(ns_sample(png, asset.size, NULL, 4, 0, 1, &sample) == NS_ARGUMENT && !sample);
    CHECK(ns_sample(png, asset.size, corner, 4, 0, 1, NULL) == NS_ARGUMENT);
    CHECK(ns_sample(png, asset.size, corner, 4, 0, 1, &sample) == NS_OK && sample);
    CHECK(ns_image_view(sample, &w, &h, &sampled) == NS_OK && w == 17 && h == 17);
    CHECK(sampled.size == rgba.size && memcmp(sampled.data, rgba.data, (size_t)rgba.size) == 0);
    ns_image_release(sample);
    sample = NULL;
    for (side = 0; side < 8; ++side) {
        const int radius = side < 4 ? 4 : 0;
        const uint32_t mirror = side >= 4 ? 1u : 0u;
        CHECK(ns_sample_size(region, side, radius, mirror, dimensions) == NS_OK);
        if (side < 2) {
            CHECK(dimensions[0] == 14 && dimensions[1] == 14 && dimensions[2] == 4 && dimensions[3] == 4);
        } else if (side < 4) {
            CHECK(dimensions[0] == 13 && dimensions[1] == 13 && dimensions[2] == 5 && dimensions[3] == 5);
        } else {
            CHECK(dimensions[0] == 11 && dimensions[1] == 5 && dimensions[2] == 5 && dimensions[3] == 2);
        }
        CHECK(ns_sample(png, asset.size, region, side, radius, mirror, &sample) == NS_OK && sample);
        CHECK(ns_image_view(sample, &w, &h, &sampled) == NS_OK);
        CHECK(w == dimensions[0] && h == dimensions[1] && sampled.size == w * h * 4);
        ns_image_release(sample);
        sample = NULL;
    }
    region[2] = 1;
    CHECK(ns_sample_size(region, 2, 0, 1, dimensions) == NS_FORMAT);
    CHECK(!dimensions[0] && !dimensions[1] && !dimensions[2] && !dimensions[3]);
    CHECK(ns_sample(png, asset.size, region, 2, 0, 1, &sample) == NS_FORMAT && !sample);
    CHECK(ns_sha256(asset.data, asset.size, digest) == NS_OK);
    CHECK(memcmp(digest, "3696701f8228cd3dea240ba2dbe6dec1a836dca5954b6904e160d111f82347c7", 64) == 0);
    CHECK(ns_asset(a, digest, sizeof digest, &copy) == NS_ARGUMENT && !copy.data && !copy.size);
    length = snprintf(document, sizeof document, framed, (int)sizeof digest, digest);
    CHECK(length > 0 && (size_t)length < sizeof document);
    duplicates[0] = duplicates[1] = asset;
    CHECK(ns_create(document, (uint64_t)length, duplicates, 2, &b) == NS_OK);
    png[0] = 0;
    CHECK(ns_asset(b, digest, sizeof digest - 1, &copy) == NS_ARGUMENT);
    CHECK(ns_asset(b, digest, sizeof digest, &copy) == NS_OK && copy.size == asset.size);
    CHECK(copy.data[0] == 137);
    ns_release(a);
    a = NULL;
    CHECK(ns_create(document, (uint64_t)length, &copy, 1, &a) == NS_OK);
    CHECK(ns_export(a, path, strlen(path), 1) == NS_OK);
    CHECK(ns_export(a, path, strlen(path), 2) == NS_IO);
    CHECK(ns_asset(a, digest, sizeof digest, &asset) == NS_OK);
    CHECK(ns_asset(b, digest, sizeof digest, &copy) == NS_OK && copy.size == asset.size);
    CHECK(memcmp(copy.data, asset.data, (size_t)copy.size) == 0);

cleanup:
    ns_display_release(display);
    ns_image_release(sample);
    ns_image_release(image);
    ns_release(a);
    ns_release(b);
    if (fixture) fclose(fixture);
#ifdef _WIN32
    _wremove(wide_path);
    if (_rmdir(dir) != 0) return EXIT_FAILURE;
#else
    remove(path);
    if (rmdir(dir) != 0) return EXIT_FAILURE;
#endif
    return result;
}
