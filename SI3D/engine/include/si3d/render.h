#pragma once

// Native 3D viewport (M1).
// The editor owns the child HWND; this module attaches an OpenGL context to it,
// renders the placeholder scene and handles mouse orbiting.
//
// Deliberately dependency-free: OpenGL 1.1 entry points come straight from
// opengl32.dll via the Windows SDK headers. The renderer is isolated behind
// this API so it can be replaced by a modern RHI (shaders, D3D11/Vulkan) later
// without touching the editor.

#include "si3d.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct si3d_viewport si3d_viewport;

// Attach a renderer to an existing child window owned by the host UI.
// Returns NULL on failure; see si3d_viewport_error().
SI3D_API si3d_viewport* si3d_viewport_create(void* hwnd, int width, int height);
SI3D_API void           si3d_viewport_destroy(si3d_viewport* viewport);

// Draw one frame and present it. Cheap to call every UI frame.
SI3D_API void si3d_viewport_render(si3d_viewport* viewport);

// Match the render surface to the host window size.
SI3D_API void si3d_viewport_resize(si3d_viewport* viewport, int width, int height);

// Camera control (used by the fallback path / editor tooling).
SI3D_API void si3d_viewport_orbit(si3d_viewport* viewport, float dx, float dy);
SI3D_API void si3d_viewport_zoom(si3d_viewport* viewport, float delta);
SI3D_API void si3d_viewport_reset_camera(si3d_viewport* viewport);

// Scene to draw. Set once at creation; nodes are snapshotted per frame.
SI3D_API void si3d_viewport_set_scene(si3d_viewport* viewport, void* scene);

// Diagnostics.
SI3D_API int         si3d_viewport_is_ready(si3d_viewport* viewport);
SI3D_API float       si3d_viewport_fps(si3d_viewport* viewport);
SI3D_API const char* si3d_viewport_error(void);

#ifdef __cplusplus
}  // extern "C"
#endif
