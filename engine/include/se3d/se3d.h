#pragma once

// SE3D public C API.
// Everything that crosses the C++ <-> C# boundary lives here.
// Rules:
//   * only POD types, pointers and plain functions;
//   * no STL containers, no exceptions;
//   * every exported symbol is prefixed with se3d_.

#include <stdint.h>
#include <stddef.h>

#include "version.h"

#ifdef _WIN32
#  ifdef SE3D_ENGINE_BUILD
#    define SE3D_API __declspec(dllexport)
#  else
#    define SE3D_API __declspec(dllimport)
#  endif
#else
#  define SE3D_API __attribute__((visibility("default")))
#endif

#ifdef __cplusplus
extern "C" {
#endif

typedef struct se3d_context se3d_context;

typedef enum se3d_log_level {
    SE3D_LOG_TRACE = 0,
    SE3D_LOG_INFO = 1,
    SE3D_LOG_WARN = 2,
    SE3D_LOG_ERROR = 3
} se3d_log_level;

typedef void (*se3d_log_fn)(se3d_log_level level, const char* message);

typedef struct se3d_config {
    const char* app_name;      // "SE3D Editor"
    const char* project_root;  // UTF-8 path, may be NULL
    se3d_log_fn log;           // optional
} se3d_config;

// Lifetime ---------------------------------------------------------------

SE3D_API int  se3d_init(const se3d_config* config);
SE3D_API void se3d_shutdown(void);

SE3D_API const char* se3d_version_string(void);
SE3D_API int         se3d_version_major(void);
SE3D_API int         se3d_version_minor(void);

// Diagnostics ------------------------------------------------------------

SE3D_API void se3d_log(se3d_log_level level, const char* message);

// Math (smoke test / shared helpers) --------------------------------------

typedef struct se3d_vec3 {
    float x, y, z;
} se3d_vec3;

SE3D_API se3d_vec3 se3d_vec3_add(se3d_vec3 a, se3d_vec3 b);
SE3D_API se3d_vec3 se3d_vec3_scale(se3d_vec3 v, float s);
SE3D_API float     se3d_vec3_dot(se3d_vec3 a, se3d_vec3 b);

#ifdef __cplusplus
}  // extern "C"
#endif
