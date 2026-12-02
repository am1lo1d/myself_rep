#pragma once

// SE3D play mode (M4).
//
// The editor edits the scene; play mode simulates it. Simulation runs on its
// own thread at a fixed rate with real gravity and ground collision, and writes
// results back into the scene so the renderer shows them for free.
//
// Stopping play restores the pre-play transforms exactly, so editing is never
// destructive.

#include "se3d.h"
#include "scene.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct se3d_runtime se3d_runtime;

// --- lifetime --------------------------------------------------------------

SE3D_API se3d_runtime* se3d_runtime_create(se3d_scene* scene);
SE3D_API void          se3d_runtime_destroy(se3d_runtime* runtime);

// Start captures the current scene state; stop restores it.
SE3D_API void se3d_runtime_start(se3d_runtime* runtime);
SE3D_API void se3d_runtime_stop(se3d_runtime* runtime);

SE3D_API int  se3d_runtime_is_playing(se3d_runtime* runtime);
SE3D_API void se3d_runtime_set_paused(se3d_runtime* runtime, int paused);
SE3D_API int  se3d_runtime_is_paused(se3d_runtime* runtime);

// Advances physics by one fixed step. Called by the internal loop; exposed so
// the editor's "step one frame" button can drive it deterministically.
SE3D_API void se3d_runtime_step(se3d_runtime* runtime);

// --- configuration ---------------------------------------------------------

// Node that player input drives. -1 disables built-in movement.
SE3D_API void se3d_runtime_set_player(se3d_runtime* runtime, int nodeIndex);
SE3D_API int  se3d_runtime_player(se3d_runtime* runtime);

SE3D_API void  se3d_runtime_set_gravity(se3d_runtime* runtime, float gravity);
SE3D_API float se3d_runtime_gravity(se3d_runtime* runtime);

// --- input -----------------------------------------------------------------

// Key codes use the Win32 virtual-key values, so the editor can forward raw
// keyboard messages without a translation table.
SE3D_API void se3d_runtime_key(se3d_runtime* runtime, int key, int down);
SE3D_API int  se3d_runtime_key_down(se3d_runtime* runtime, int key);
SE3D_API int  se3d_runtime_key_pressed(se3d_runtime* runtime, int key);
SE3D_API int  se3d_runtime_key_released(se3d_runtime* runtime, int key);
SE3D_API void se3d_runtime_clear_input(se3d_runtime* runtime);

// --- diagnostics -----------------------------------------------------------

SE3D_API int   se3d_runtime_body_count(se3d_runtime* runtime);
SE3D_API float se3d_runtime_step_ms(se3d_runtime* runtime);
SE3D_API int   se3d_runtime_grounded(se3d_runtime* runtime, int nodeIndex);

#ifdef __cplusplus
}  // extern "C"
#endif
