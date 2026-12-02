#pragma once

// SI3D scene graph (M2/M3).
//
// Flat array of nodes with parent indices. Simple on purpose: it maps 1:1 to
// what the editor hierarchy shows and what the renderer walks every frame, and
// it serializes to plain JSON so scenes stay human-editable (and hand-authorable
// for the "super easy" workflow).

#include "si3d.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct si3d_scene si3d_scene;

typedef enum si3d_node_kind {
    SI3D_NODE_OBJECT = 0,
    SI3D_NODE_CAMERA = 1,
    SI3D_NODE_LIGHT = 2,
    SI3D_NODE_SCRIPT = 3
} si3d_node_kind;

// Procedural mesh options. M3 ships built-in primitives; imported meshes come
// with the asset pipeline later.
typedef enum si3d_mesh_kind {
    SI3D_MESH_NONE = 0,
    SI3D_MESH_CUBE = 1,
    SI3D_MESH_SPHERE = 2,
    SI3D_MESH_PLANE = 3,
    SI3D_MESH_CYLINDER = 4,
    SI3D_MESH_CONE = 5,
    SI3D_MESH_TORUS = 6
} si3d_mesh_kind;

typedef enum si3d_light_type {
    SI3D_LIGHT_DIRECTIONAL = 0,
    SI3D_LIGHT_POINT = 1,
    SI3D_LIGHT_SPOT = 2
} si3d_light_type;

// Position / rotation (Euler degrees) / scale.
typedef struct si3d_transform {
    float px, py, pz;
    float rx, ry, rz;
    float sx, sy, sz;
} si3d_transform;

// Simple metal/rough material. Values are 0..1 unless noted.
typedef struct si3d_material {
    float r, g, b;      // albedo
    float metallic;     // 0 = dielectric, 1 = metal
    float roughness;    // 0 = mirror, 1 = fully diffuse
    float emissive;     // self-illumination amount (0..4)
    float opacity;      // 1 = opaque
} si3d_material;

typedef struct si3d_light {
    int   type;         // si3d_light_type
    float r, g, b;      // colour
    float intensity;    // multiplier
    float range;        // point/spot falloff distance
    float spot_angle;   // degrees, half-angle for spots
} si3d_light;

typedef struct si3d_camera {
    float fov;          // vertical, degrees
    float near_plane;
    float far_plane;
} si3d_camera;

// Read-only copy used by the renderer so it never touches live scene memory.
typedef struct si3d_node_snapshot {
    int            parent;
    int            kind;
    int            active;
    si3d_transform transform;
    int            mesh;      // si3d_mesh_kind
    si3d_material  material;
    si3d_light     light;
    si3d_camera    camera;
} si3d_node_snapshot;

// Lifetime ---------------------------------------------------------------

SI3D_API si3d_scene* si3d_scene_create(void);
SI3D_API void        si3d_scene_destroy(si3d_scene* scene);
SI3D_API void        si3d_scene_clear(si3d_scene* scene);

// Nodes. add_node returns the new index, or -1 on failure.
SI3D_API int  si3d_scene_add_node(si3d_scene* scene, int parent, const char* name,
                                  si3d_node_kind kind);
SI3D_API int  si3d_scene_node_count(si3d_scene* scene);
SI3D_API int  si3d_scene_node_parent(si3d_scene* scene, int index);
SI3D_API int  si3d_scene_node_kind(si3d_scene* scene, int index);
SI3D_API int  si3d_scene_node_active(si3d_scene* scene, int index);
SI3D_API void si3d_scene_set_active(si3d_scene* scene, int index, int active);

// Removes a node and all of its descendants. Returns the number removed.
SI3D_API int si3d_scene_remove_node(si3d_scene* scene, int index);

// Both return pointers to thread-local storage; copy immediately.
SI3D_API const char* si3d_scene_node_name(si3d_scene* scene, int index);
SI3D_API void        si3d_scene_set_name(si3d_scene* scene, int index, const char* name);

// Transforms. Missing scale components default to 1.
SI3D_API void si3d_scene_get_transform(si3d_scene* scene, int index, si3d_transform* out);
SI3D_API void si3d_scene_set_transform(si3d_scene* scene, int index, const si3d_transform* t);

// Appearance ------------------------------------------------------------

SI3D_API void si3d_scene_set_mesh(si3d_scene* scene, int index, int mesh);
SI3D_API int  si3d_scene_get_mesh(si3d_scene* scene, int index);

SI3D_API void si3d_scene_set_material(si3d_scene* scene, int index, const si3d_material* m);
SI3D_API void si3d_scene_get_material(si3d_scene* scene, int index, si3d_material* out);

SI3D_API void si3d_scene_set_light(si3d_scene* scene, int index, const si3d_light* l);
SI3D_API void si3d_scene_get_light(si3d_scene* scene, int index, si3d_light* out);

SI3D_API void si3d_scene_set_camera(si3d_scene* scene, int index, const si3d_camera* c);
SI3D_API void si3d_scene_get_camera(si3d_scene* scene, int index, si3d_camera* out);

// Selection (drives the viewport highlight). -1 clears.
SI3D_API void si3d_scene_set_selection(si3d_scene* scene, int index);
SI3D_API int  si3d_scene_selection(si3d_scene* scene);

// Persistence. Return 0 on success, -1 on failure (see si3d_scene_error).
SI3D_API int         si3d_scene_save(si3d_scene* scene, const char* utf8Path);
SI3D_API int         si3d_scene_load(si3d_scene* scene, const char* utf8Path);
SI3D_API const char* si3d_scene_error(void);

// Renderer helper: copy node snapshots under the scene lock.
SI3D_API int si3d_scene_copy_nodes(si3d_scene* scene, si3d_node_snapshot* out, int capacity);

#ifdef __cplusplus
}  // extern "C"
#endif
