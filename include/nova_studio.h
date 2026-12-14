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
#define NS_ABI_VERSION 1u
#define NS_SHA256_LENGTH 64u

typedef struct ns_project ns_project;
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

/* Each successful create/open yields an immutable snapshot. Inputs are copied.
   To edit, pass the revised JSON and all referenced assets to ns_create again.
   On failure *out is NULL. Release each successful handle exactly once. */
NS_API ns_status ns_create(const char *json, uint64_t size, const ns_bytes *assets,
                           uint32_t count, ns_project **out);
NS_API ns_status ns_open(const char *path, uint64_t size, ns_project **out);
NS_API ns_status ns_save(const ns_project *project, const char *path, uint64_t size);
NS_API void ns_release(ns_project *project);

/* Both views borrow memory until ns_release. Copy bytes before closing the handle.
   JSON and paths use UTF-8. Asset names are lowercase SHA-256 hex strings. */
NS_API ns_status ns_json(const ns_project *project, ns_bytes *out);
NS_API ns_status ns_asset(const ns_project *project, const char *digest, uint64_t size,
                          ns_bytes *out);

#ifdef __cplusplus
}
#endif
#undef NS_API
#endif
