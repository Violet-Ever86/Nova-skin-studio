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

#define NAME "方格灯.novaskinproj"
#define HEADER "{\"schemaVersion\":1,\"id\":\"demo\",\"title\":\"方格灯\",\"author\":\"\",\"source\":\"\",\"license\":\"\"," \
    "\"style\":{\"appearance\":\"dark\",\"colors\":{},\"edge\":8,\"chipPadding\":8},\"layers\":[],\"revision\":"
static const char base[] = HEADER "1,\"frame\":null}";
static const char framed[] = HEADER "2,\"frame\":{\"asset\":\"%.*s\",\"corner\":[0,0,9,9],"
    "\"padding\":[8,8,8,8],\"minWidth\":120,\"height\":0,\"layout\":\"classic\"}}";

int main(void) {
    int result = EXIT_SUCCESS, length;
    ns_project *a = NULL, *b = NULL;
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
    CHECK(ns_abi_version() == NS_ABI_VERSION);
    ns_release(NULL);
    CHECK(ns_open(path, strlen(path), &a) == NS_IO && !a);
    CHECK(ns_last_error(&error_size)[0] && error_size > 0);
    CHECK(ns_open("a\0b", 3, &a) == NS_ARGUMENT);
    CHECK(ns_open("\xed\xa0\x80", 3, &a) == NS_ARGUMENT);
    CHECK(ns_open("\xf0\x9f", 2, &a) == NS_ARGUMENT);
    CHECK(ns_create("{", 1, NULL, 0, &a) == NS_FORMAT && !a);
    CHECK(ns_create(base, strlen(base), NULL, 1, &a) == NS_ARGUMENT);
    CHECK(ns_create(base, UINT64_MAX, NULL, 0, &a) == NS_LIMIT);
    CHECK(ns_create(base, strlen(base), &asset, UINT32_MAX, &a) == NS_LIMIT);
    CHECK(ns_create(base, strlen(base), &asset, 1, &a) == NS_ARGUMENT);
    CHECK(ns_sha256(NULL, 1, digest) == NS_ARGUMENT);
    CHECK(ns_sha256(NULL, 0, digest) == NS_OK);
    CHECK(memcmp(digest, "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", 64) == 0);
    CHECK(ns_sha256(png, UINT64_MAX, digest) == NS_LIMIT);
    CHECK(ns_save(NULL, path, strlen(path)) == NS_ARGUMENT);
    CHECK(ns_json(NULL, &json) == NS_ARGUMENT && !json.data && !json.size);

    CHECK(ns_create(base, strlen(base), NULL, 0, &a) == NS_OK && a);
    CHECK(ns_last_error(&error_size)[0] == 0 && error_size == 0);
    CHECK(ns_json(a, &json) == NS_OK && json.size > 0);
    CHECK(ns_save(a, path, strlen(path)) == NS_OK);
    CHECK(ns_open(path, strlen(path), &b) == NS_OK && b);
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
    ns_release(b);
    b = NULL;
    CHECK(ns_save(a, path, strlen(path)) == NS_OK);
    CHECK(ns_open(path, strlen(path), &b) == NS_OK);
    CHECK(ns_asset(a, digest, sizeof digest, &asset) == NS_OK);
    CHECK(ns_asset(b, digest, sizeof digest, &copy) == NS_OK && copy.size == asset.size);
    CHECK(memcmp(copy.data, asset.data, (size_t)copy.size) == 0);

cleanup:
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
