// SE3D engine core (M0 skeleton).
// Will grow into: scene graph, asset database, renderer, physics.
// For now it only manages lifetime and logging so the C# editor can already
// link against a stable C ABI.

#define SE3D_ENGINE_BUILD 1

#include "se3d/se3d.h"
#include "se3d/math.h"

#include <cstdarg>
#include <cstdio>
#include <cstring>

struct se3d_context {
    se3d_config config{};
    bool        initialized = false;
};

namespace {

se3d_context* g_ctx = nullptr;

void emit(se3d_log_level level, const char* message) {
    if (g_ctx != nullptr && g_ctx->config.log != nullptr) {
        g_ctx->config.log(level, message);
        return;
    }

    static const char* tags[] = {"trace", "info", "warn", "error"};
    std::printf("[se3d][%s] %s\n", tags[level], message != nullptr ? message : "");
    std::fflush(stdout);
}

}  // namespace

extern "C" {

int se3d_init(const se3d_config* config) {
    if (g_ctx != nullptr) {
        return 0;  // already initialized, idempotent
    }

    g_ctx = new se3d_context();
    if (g_ctx == nullptr) {
        return -1;
    }

    if (config != nullptr) {
        g_ctx->config = *config;
    }

    g_ctx->initialized = true;
    emit(SE3D_LOG_INFO, "core initialized, version " SE3D_VERSION_STRING);
    return 0;
}

void se3d_shutdown(void) {
    if (g_ctx == nullptr) {
        return;
    }

    emit(SE3D_LOG_INFO, "core shutdown");
    delete g_ctx;
    g_ctx = nullptr;
}

const char* se3d_version_string(void) {
    return SE3D_VERSION_STRING;
}

int se3d_version_major(void) {
    return SE3D_VERSION_MAJOR;
}

int se3d_version_minor(void) {
    return SE3D_VERSION_MINOR;
}

void se3d_log(se3d_log_level level, const char* message) {
    emit(level, message);
}

se3d_vec3 se3d_vec3_add(se3d_vec3 a, se3d_vec3 b) {
    return se3d_vec3{a.x + b.x, a.y + b.y, a.z + b.z};
}

se3d_vec3 se3d_vec3_scale(se3d_vec3 v, float s) {
    return se3d_vec3{v.x * s, v.y * s, v.z * s};
}

float se3d_vec3_dot(se3d_vec3 a, se3d_vec3 b) {
    return a.x * b.x + a.y * b.y + a.z * b.z;
}

}  // extern "C"
