#pragma once

// Native 3D viewport (M1).
// The editor owns the child HWND; this module attaches an OpenGL context to it,
// renders the placeholder scene and handles mouse orbiting.
//
// Deliberately dependency-free: OpenGL 1.1 entry points come straight from
// opengl32.dll via the Windows SDK headers. The renderer is isolated behind
// this API so it can be replaced by a modern RHI (shaders, D3D11/Vulkan) later
// without touching the editor.

#include "se3d.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct se3d_viewport se3d_viewport;

// Attach a renderer to an existing child window owned by the host UI.
// Returns NULL on failure; see se3d_viewport_error().
SE3D_API se3d_viewport* se3d_viewport_create(void* hwnd, int width, int height);
SE3D_API void           se3d_viewport_destroy(se3d_viewport* viewport);

// Draw one frame and present it. Cheap to call every UI frame.
SE3D_API void se3d_viewport_render(se3d_viewport* viewport);

// Match the render surface to the host window size.
SE3D_API void se3d_viewport_resize(se3d_viewport* viewport, int width, int height);

// Camera control (used by the fallback path / editor tooling).
SE3D_API void se3d_viewport_orbit(se3d_viewport* viewport, float dx, float dy);
SE3D_API void se3d_viewport_zoom(se3d_viewport* viewport, float delta);
SE3D_API void se3d_viewport_reset_camera(se3d_viewport* viewport);

// Scene to draw. Set once at creation; nodes are snapshotted per frame.
SE3D_API void se3d_viewport_set_scene(se3d_viewport* viewport, void* scene);

// UI overlay. When set, the viewport draws the UI list on top of the scene.
// The UI layer is engine code (se3d/ui.h); the viewport only renders it.
SE3D_API void se3d_viewport_set_ui(se3d_viewport* viewport, void* ui);

// Third person camera follow. When a target is set, the viewport positions its
// eye relative to that node every frame using the orbit angles.
SE3D_API void se3d_viewport_follow(se3d_viewport* viewport, void* scene, int nodeIndex,
                                   float distance, float height);

// Diagnostics.
SE3D_API int         se3d_viewport_is_ready(se3d_viewport* viewport);
SE3D_API float       se3d_viewport_fps(se3d_viewport* viewport);

// Current render surface size in physical pixels. The UI layer must use these
// so widget positions match what the renderer actually draws into.
SE3D_API void        se3d_viewport_size(se3d_viewport* viewport, int* width, int* height);
SE3D_API const char* se3d_viewport_error(void);

#ifdef __cplusplus
}  // extern "C"
#endif
