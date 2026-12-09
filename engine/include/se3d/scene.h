#pragma once

// SE3D scene graph (M2/M3).
//
// Flat array of nodes with parent indices. Simple on purpose: it maps 1:1 to
// what the editor hierarchy shows and what the renderer walks every frame, and
// it serializes to plain JSON so scenes stay human-editable (and hand-authorable
// for the "super easy" workflow).

#include "se3d.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct se3d_scene se3d_scene;

typedef enum se3d_node_kind {
    SE3D_NODE_OBJECT = 0,
    SE3D_NODE_CAMERA = 1,
    SE3D_NODE_LIGHT = 2,
    SE3D_NODE_SCRIPT = 3
} se3d_node_kind;

// Procedural mesh options. M3 ships built-in primitives; imported meshes come
// with the asset pipeline later.
typedef enum se3d_mesh_kind {
    SE3D_MESH_NONE = 0,
    SE3D_MESH_CUBE = 1,
    SE3D_MESH_SPHERE = 2,
    SE3D_MESH_PLANE = 3,
    SE3D_MESH_CYLINDER = 4,
    SE3D_MESH_CONE = 5,
    SE3D_MESH_TORUS = 6
} se3d_mesh_kind;

typedef enum se3d_light_type {
    SE3D_LIGHT_DIRECTIONAL = 0,
    SE3D_LIGHT_POINT = 1,
    SE3D_LIGHT_SPOT = 2
} se3d_light_type;

// Position / rotation (Euler degrees) / scale.
typedef struct se3d_transform {
    float px, py, pz;
    float rx, ry, rz;
    float sx, sy, sz;
} se3d_transform;

// Simple metal/rough material. Values are 0..1 unless noted.
typedef struct se3d_material {
    float r, g, b;      // albedo
    float metallic;     // 0 = dielectric, 1 = metal
    float roughness;    // 0 = mirror, 1 = fully diffuse
    float emissive;     // self-illumination amount (0..4)
    float opacity;      // 1 = opaque
} se3d_material;

typedef struct se3d_light {
    int   type;         // se3d_light_type
    float r, g, b;      // colour
    float intensity;    // multiplier
    float range;        // point/spot falloff distance
    float spot_angle;   // degrees, half-angle for spots
} se3d_light;

typedef struct se3d_camera {
    float fov;          // vertical, degrees
    float near_plane;
    float far_plane;
} se3d_camera;

// Collider shapes for physics. None means the node has no body.
typedef enum se3d_collider_kind {
    SE3D_COLLIDER_NONE = 0,
    SE3D_COLLIDER_BOX = 1,
    SE3D_COLLIDER_SPHERE = 2,
    SE3D_COLLIDER_CAPSULE = 3,
    SE3D_COLLIDER_MESH = 4    // uses the mesh bounds as a box
} se3d_collider_kind;

typedef struct se3d_collider {
    int   kind;         // se3d_collider_kind
    float halfX, halfY, halfZ;  // box half extents, sphere radius in halfX
    int   isStatic;     // 1 = never moves, 0 = simulated
    float mass;         // used when isStatic is 0
} se3d_collider;

// Read-only copy used by the renderer so it never touches live scene memory.
typedef struct se3d_node_snapshot {
    int            parent;
    int            kind;
    int            active;
    se3d_transform transform;
    int            mesh;      // se3d_mesh_kind
    se3d_material  material;
    se3d_light     light;
    se3d_camera    camera;
    se3d_collider  collider;
} se3d_node_snapshot;

// Lifetime ---------------------------------------------------------------

SE3D_API se3d_scene* se3d_scene_create(void);
SE3D_API void        se3d_scene_destroy(se3d_scene* scene);
SE3D_API void        se3d_scene_clear(se3d_scene* scene);

// Nodes. add_node returns the new index, or -1 on failure.
SE3D_API int  se3d_scene_add_node(se3d_scene* scene, int parent, const char* name,
                                  se3d_node_kind kind);
SE3D_API int  se3d_scene_node_count(se3d_scene* scene);
SE3D_API int  se3d_scene_node_parent(se3d_scene* scene, int index);
SE3D_API int  se3d_scene_node_kind(se3d_scene* scene, int index);
SE3D_API int  se3d_scene_node_active(se3d_scene* scene, int index);
SE3D_API void se3d_scene_set_active(se3d_scene* scene, int index, int active);

// Removes a node and all of its descendants. Returns the number removed.
SE3D_API int se3d_scene_remove_node(se3d_scene* scene, int index);

// Both return pointers to thread-local storage; copy immediately.
SE3D_API const char* se3d_scene_node_name(se3d_scene* scene, int index);
SE3D_API void        se3d_scene_set_name(se3d_scene* scene, int index, const char* name);

// Transforms. Missing scale components default to 1.
SE3D_API void se3d_scene_get_transform(se3d_scene* scene, int index, se3d_transform* out);
SE3D_API void se3d_scene_set_transform(se3d_scene* scene, int index, const se3d_transform* t);

// Script attachment. Returns "" when the node has no script.
// The path is stored as written, relative to the project root.
SE3D_API const char* se3d_scene_get_script(se3d_scene* scene, int index);
SE3D_API void        se3d_scene_set_script(se3d_scene* scene, int index, const char* path);

// Tags ------------------------------------------------------------------
// A node carries a small set of string tags. Scripts query them for
// collisions and for_each. Storage is a comma-separated list in one string
// (for example "coin, pickup") because scenes stay readable that way.

SE3D_API const char* se3d_scene_get_tags(se3d_scene* scene, int index);
SE3D_API void        se3d_scene_set_tags(se3d_scene* scene, int index, const char* tags);
SE3D_API int         se3d_scene_has_tag(se3d_scene* scene, int index, const char* tag);

// Duplicates a node (and its children) under the same parent. The copy is
// appended at the end of the node list, so indices stay valid.
SE3D_API int se3d_scene_duplicate_node(se3d_scene* scene, int index, const char* newName);

// Appearance ------------------------------------------------------------

SE3D_API void se3d_scene_set_collider(se3d_scene* scene, int index, const se3d_collider* c);
SE3D_API void se3d_scene_get_collider(se3d_scene* scene, int index, se3d_collider* out);
SE3D_API int  se3d_scene_collider_kind(se3d_scene* scene, int index);

SE3D_API void se3d_scene_set_mesh(se3d_scene* scene, int index, int mesh);
SE3D_API int  se3d_scene_get_mesh(se3d_scene* scene, int index);

SE3D_API void se3d_scene_set_material(se3d_scene* scene, int index, const se3d_material* m);
SE3D_API void se3d_scene_get_material(se3d_scene* scene, int index, se3d_material* out);

SE3D_API void se3d_scene_set_light(se3d_scene* scene, int index, const se3d_light* l);
SE3D_API void se3d_scene_get_light(se3d_scene* scene, int index, se3d_light* out);

SE3D_API void se3d_scene_set_camera(se3d_scene* scene, int index, const se3d_camera* c);
SE3D_API void se3d_scene_get_camera(se3d_scene* scene, int index, se3d_camera* out);

// Selection (drives the viewport highlight). -1 clears.
SE3D_API void se3d_scene_set_selection(se3d_scene* scene, int index);
SE3D_API int  se3d_scene_selection(se3d_scene* scene);

// Persistence. Return 0 on success, -1 on failure (see se3d_scene_error).
SE3D_API int         se3d_scene_save(se3d_scene* scene, const char* utf8Path);
SE3D_API int         se3d_scene_load(se3d_scene* scene, const char* utf8Path);
SE3D_API const char* se3d_scene_error(void);

// Renderer helper: copy node snapshots under the scene lock.
SE3D_API int se3d_scene_copy_nodes(se3d_scene* scene, se3d_node_snapshot* out, int capacity);

#ifdef __cplusplus
}  // extern "C"
#endif
