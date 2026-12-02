#pragma once

// SI3D public C API.
// Everything that crosses the C++ <-> C# boundary lives here.
// Rules:
//   * only POD types, pointers and plain functions;
//   * no STL containers, no exceptions;
//   * every exported symbol is prefixed with si3d_.

#include <stdint.h>
#include <stddef.h>

#include "version.h"

#ifdef _WIN32
#  ifdef SI3D_ENGINE_BUILD
#    define SI3D_API __declspec(dllexport)
#  else
#    define SI3D_API __declspec(dllimport)
#  endif
#else
#  define SI3D_API __attribute__((visibility("default")))
#endif

#ifdef __cplusplus
extern "C" {
#endif

typedef struct si3d_context si3d_context;

typedef enum si3d_log_level {
    SI3D_LOG_TRACE = 0,
    SI3D_LOG_INFO = 1,
    SI3D_LOG_WARN = 2,
    SI3D_LOG_ERROR = 3
} si3d_log_level;

typedef void (*si3d_log_fn)(si3d_log_level level, const char* message);

typedef struct si3d_config {
    const char* app_name;      // "SI3D Editor"
    const char* project_root;  // UTF-8 path, may be NULL
    si3d_log_fn log;           // optional
} si3d_config;

// Lifetime ---------------------------------------------------------------

SI3D_API int  si3d_init(const si3d_config* config);
SI3D_API void si3d_shutdown(void);

SI3D_API const char* si3d_version_string(void);
SI3D_API int         si3d_version_major(void);
SI3D_API int         si3d_version_minor(void);

// Diagnostics ------------------------------------------------------------

SI3D_API void si3d_log(si3d_log_level level, const char* message);

// Math (smoke test / shared helpers) --------------------------------------

typedef struct si3d_vec3 {
    float x, y, z;
} si3d_vec3;

SI3D_API si3d_vec3 si3d_vec3_add(si3d_vec3 a, si3d_vec3 b);
SI3D_API si3d_vec3 si3d_vec3_scale(si3d_vec3 v, float s);
SI3D_API float     si3d_vec3_dot(si3d_vec3 a, si3d_vec3 b);

#ifdef __cplusplus
}  // extern "C"
#endif
