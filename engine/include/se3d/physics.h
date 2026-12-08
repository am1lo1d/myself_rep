#pragma once

// SE3D physics (M7).
//
// A compact rigid-body solver for boxes and spheres. It runs inside the play
// runtime at a fixed step, so results are deterministic and do not depend on
// frame rate.
//
// Scope on purpose: axis aligned boxes and spheres, gravity, ground contact and
// box-vs-box / sphere-vs-box resolution. No rotations or joints yet; those land
// with the full collider pass.

#include "se3d.h"
#include "scene.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct se3d_physics se3d_physics;

// Creates a solver bound to a scene. Bodies are rebuilt from the scene on start.
SE3D_API se3d_physics* se3d_physics_create(se3d_scene* scene);
SE3D_API void          se3d_physics_destroy(se3d_physics* physics);

// Rebuilds the body list from the scene colliders.
SE3D_API void se3d_physics_build(se3d_physics* physics);

// Advances the simulation. Called by the runtime each fixed step.
SE3D_API void se3d_physics_step(se3d_physics* physics, float deltaTime);

SE3D_API void se3d_physics_set_gravity(se3d_physics* physics, float gravity);
SE3D_API float se3d_physics_gravity(se3d_physics* physics);

// Number of simulated (non static) bodies.
SE3D_API int se3d_physics_body_count(se3d_physics* physics);

// Number of contacts resolved in the last step.
SE3D_API int se3d_physics_contact_count(se3d_physics* physics);

#ifdef __cplusplus
}  // extern "C"
#endif
