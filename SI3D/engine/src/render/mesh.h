#pragma once

// Procedural mesh generation for the M3 renderer.
//
// Meshes are generated once at startup and cached; the renderer only submits
// draw calls. Keeping this separate from GL lets us unit-test the topology and
// later swap in imported meshes without touching the render path.

#include "se3d/scene.h"

namespace se3d_gl {

struct MeshVertex {
    float px, py, pz;
    float nx, ny, nz;
};

// A drawable mesh: interleaved vertices plus triangle indices.
struct MeshData {
    MeshVertex*          vertices = nullptr;
    int                  vertexCount = 0;
    unsigned int*        indices = nullptr;
    int                  indexCount = 0;
};

// Builds every primitive. Called once when the GL context is created.
void buildAllMeshes();

// Frees the mesh cache. Called when the context is destroyed.
void releaseAllMeshes();

// Returns the mesh for a se3d_mesh_kind, or nullptr for SE3D_MESH_NONE.
const MeshData* getMesh(int meshKind);

}  // namespace se3d_gl
