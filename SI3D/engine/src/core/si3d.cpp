// SI3D engine core (M0 skeleton).
// Will grow into: scene graph, asset database, renderer, physics.
// For now it only manages lifetime and logging so the C# editor can already
// link against a stable C ABI.

#define SI3D_ENGINE_BUILD 1

#include "si3d/si3d.h"
#include "si3d/math.h"

#include <cstdarg>
#include <cstdio>
#include <cstring>

struct si3d_context {
    si3d_config config{};
    bool        initialized = false;
};

namespace {

si3d_context* g_ctx = nullptr;

void emit(si3d_log_level level, const char* message) {
    if (g_ctx != nullptr && g_ctx->config.log != nullptr) {
        g_ctx->config.log(level, message);
        return;
    }

    static const char* tags[] = {"trace", "info", "warn", "error"};
    std::printf("[si3d][%s] %s\n", tags[level], message != nullptr ? message : "");
    std::fflush(stdout);
}

}  // namespace

extern "C" {

int si3d_init(const si3d_config* config) {
    if (g_ctx != nullptr) {
        return 0;  // already initialized, idempotent
    }

    g_ctx = new si3d_context();
    if (g_ctx == nullptr) {
        return -1;
    }

    if (config != nullptr) {
        g_ctx->config = *config;
    }

    g_ctx->initialized = true;
    emit(SI3D_LOG_INFO, "core initialized, version " SI3D_VERSION_STRING);
    return 0;
}

void si3d_shutdown(void) {
    if (g_ctx == nullptr) {
        return;
    }

    emit(SI3D_LOG_INFO, "core shutdown");
    delete g_ctx;
    g_ctx = nullptr;
}

const char* si3d_version_string(void) {
    return SI3D_VERSION_STRING;
}

int si3d_version_major(void) {
    return SI3D_VERSION_MAJOR;
}

int si3d_version_minor(void) {
    return SI3D_VERSION_MINOR;
}

void si3d_log(si3d_log_level level, const char* message) {
    emit(level, message);
}

si3d_vec3 si3d_vec3_add(si3d_vec3 a, si3d_vec3 b) {
    return si3d_vec3{a.x + b.x, a.y + b.y, a.z + b.z};
}

si3d_vec3 si3d_vec3_scale(si3d_vec3 v, float s) {
    return si3d_vec3{v.x * s, v.y * s, v.z * s};
}

float si3d_vec3_dot(si3d_vec3 a, si3d_vec3 b) {
    return a.x * b.x + a.y * b.y + a.z * b.z;
}

}  // extern "C"
