#pragma once

// SI3D play mode (M4).
//
// The editor edits the scene; play mode simulates it. Simulation runs on its
// own thread at a fixed rate with real gravity and ground collision, and writes
// results back into the scene so the renderer shows them for free.
//
// Stopping play restores the pre-play transforms exactly, so editing is never
// destructive.

#include "si3d.h"
#include "scene.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct si3d_runtime si3d_runtime;

// --- lifetime --------------------------------------------------------------

SI3D_API si3d_runtime* si3d_runtime_create(si3d_scene* scene);
SI3D_API void          si3d_runtime_destroy(si3d_runtime* runtime);

// Start captures the current scene state; stop restores it.
SI3D_API void si3d_runtime_start(si3d_runtime* runtime);
SI3D_API void si3d_runtime_stop(si3d_runtime* runtime);

SI3D_API int  si3d_runtime_is_playing(si3d_runtime* runtime);
SI3D_API void si3d_runtime_set_paused(si3d_runtime* runtime, int paused);
SI3D_API int  si3d_runtime_is_paused(si3d_runtime* runtime);

// Advances physics by one fixed step. Called by the internal loop; exposed so
// the editor's "step one frame" button can drive it deterministically.
SI3D_API void si3d_runtime_step(si3d_runtime* runtime);

// --- configuration ---------------------------------------------------------

// Node that player input drives. -1 disables built-in movement.
SI3D_API void si3d_runtime_set_player(si3d_runtime* runtime, int nodeIndex);
SI3D_API int  si3d_runtime_player(si3d_runtime* runtime);

SI3D_API void  si3d_runtime_set_gravity(si3d_runtime* runtime, float gravity);
SI3D_API float si3d_runtime_gravity(si3d_runtime* runtime);

// --- input -----------------------------------------------------------------

// Key codes use the Win32 virtual-key values, so the editor can forward raw
// keyboard messages without a translation table.
SI3D_API void si3d_runtime_key(si3d_runtime* runtime, int key, int down);
SI3D_API int  si3d_runtime_key_down(si3d_runtime* runtime, int key);
SI3D_API int  si3d_runtime_key_pressed(si3d_runtime* runtime, int key);
SI3D_API int  si3d_runtime_key_released(si3d_runtime* runtime, int key);
SI3D_API void si3d_runtime_clear_input(si3d_runtime* runtime);

// --- diagnostics -----------------------------------------------------------

SI3D_API int   si3d_runtime_body_count(si3d_runtime* runtime);
SI3D_API float si3d_runtime_step_ms(si3d_runtime* runtime);
SI3D_API int   si3d_runtime_grounded(si3d_runtime* runtime, int nodeIndex);

#ifdef __cplusplus
}  // extern "C"
#endif
