// Procedural mesh generation (M3).
//
// Everything is built in local space with the object's origin at the base for
// cubes/cylinders/cones (they "stand" on y=0) and centred for spheres/torus so
// transforms feel predictable in the editor.

#include "mesh.h"

#include <cmath>
#include <cstring>
#include <vector>

namespace si3d_gl {
namespace {

constexpr float kPi = 3.14159265358979323846f;

struct Builder {
    std::vector<MeshVertex> vertices;
    std::vector<unsigned int> indices;

    unsigned int add(float px, float py, float pz, float nx, float ny, float nz) {
        MeshVertex v{px, py, pz, nx, ny, nz};
        vertices.push_back(v);
        return static_cast<unsigned int>(vertices.size() - 1);
    }

    void tri(unsigned int a, unsigned int b, unsigned int c) {
        indices.push_back(a);
        indices.push_back(b);
        indices.push_back(c);
    }

    void quad(unsigned int a, unsigned int b, unsigned int c, unsigned int d) {
        tri(a, b, c);
        tri(a, c, d);
    }
};

MeshData toMesh(Builder& builder) {
    MeshData mesh;
    mesh.vertexCount = static_cast<int>(builder.vertices.size());
    mesh.indexCount = static_cast<int>(builder.indices.size());

    mesh.vertices = new MeshVertex[builder.vertices.size()];
    std::memcpy(mesh.vertices, builder.vertices.data(),
                builder.vertices.size() * sizeof(MeshVertex));

    mesh.indices = new unsigned int[builder.indices.size()];
    std::memcpy(mesh.indices, builder.indices.data(),
                builder.indices.size() * sizeof(unsigned int));

    return mesh;
}

// --- cube: unit extent, sits on y=0 ---------------------------------------

MeshData buildCube() {
    Builder b;

    // 6 faces x 4 vertices, so each face has a flat normal.
    struct Face {
        float nx, ny, nz;
        float v[4][3];
    };

    const Face faces[6] = {
        // +Z
        {0, 0, 1, {{-0.5f, 0, 0.5f}, {0.5f, 0, 0.5f}, {0.5f, 1, 0.5f}, {-0.5f, 1, 0.5f}}},
        // -Z
        {0, 0, -1, {{0.5f, 0, -0.5f}, {-0.5f, 0, -0.5f}, {-0.5f, 1, -0.5f}, {0.5f, 1, -0.5f}}},
        // +X
        {1, 0, 0, {{0.5f, 0, 0.5f}, {0.5f, 0, -0.5f}, {0.5f, 1, -0.5f}, {0.5f, 1, 0.5f}}},
        // -X
        {-1, 0, 0, {{-0.5f, 0, -0.5f}, {-0.5f, 0, 0.5f}, {-0.5f, 1, 0.5f}, {-0.5f, 1, -0.5f}}},
        // +Y
        {0, 1, 0, {{-0.5f, 1, 0.5f}, {0.5f, 1, 0.5f}, {0.5f, 1, -0.5f}, {-0.5f, 1, -0.5f}}},
        // -Y
        {0, -1, 0, {{-0.5f, 0, -0.5f}, {0.5f, 0, -0.5f}, {0.5f, 0, 0.5f}, {-0.5f, 0, 0.5f}}},
    };

    for (const Face& face : faces) {
        unsigned int i0 = b.add(face.v[0][0], face.v[0][1], face.v[0][2], face.nx, face.ny, face.nz);
        unsigned int i1 = b.add(face.v[1][0], face.v[1][1], face.v[1][2], face.nx, face.ny, face.nz);
        unsigned int i2 = b.add(face.v[2][0], face.v[2][1], face.v[2][2], face.nx, face.ny, face.nz);
        unsigned int i3 = b.add(face.v[3][0], face.v[3][1], face.v[3][2], face.nx, face.ny, face.nz);
        b.quad(i0, i1, i2, i3);
    }

    return toMesh(b);
}

// --- plane: 2x2 quad on y=0 ------------------------------------------------

MeshData buildPlane() {
    Builder b;

    const float e = 0.5f;
    const unsigned a = b.add(-e, 0, -e, 0, 1, 0);
    const unsigned c = b.add(e, 0, -e, 0, 1, 0);
    const unsigned d = b.add(e, 0, e, 0, 1, 0);
    const unsigned f = b.add(-e, 0, e, 0, 1, 0);
    b.quad(a, f, d, c);

    return toMesh(b);
}

// --- sphere: UV sphere, radius 0.5, sitting on y=0 ------------------------

MeshData buildSphere(int slices = 24, int stacks = 16) {
    Builder b;

    const float radius = 0.5f;

    for (int stack = 0; stack <= stacks; ++stack) {
        const float v = static_cast<float>(stack) / stacks;
        const float phi = v * kPi;
        const float y = std::cos(phi);
        const float r = std::sin(phi);

        for (int slice = 0; slice <= slices; ++slice) {
            const float u = static_cast<float>(slice) / slices;
            const float theta = u * 2.0f * kPi;
            const float x = r * std::cos(theta);
            const float z = r * std::sin(theta);

            // Shift down by radius so the sphere rests on the ground plane.
            b.add(x * radius, y * radius - radius, z * radius, x, y, z);
        }
    }

    for (int stack = 0; stack < stacks; ++stack) {
        for (int slice = 0; slice < slices; ++slice) {
            const unsigned int row0 = static_cast<unsigned int>(stack * (slices + 1));
            const unsigned int row1 = static_cast<unsigned int>((stack + 1) * (slices + 1));

            const unsigned int a = row0 + slice;
            const unsigned int bb = row1 + slice;
            const unsigned int c = row1 + slice + 1;
            const unsigned int d = row0 + slice + 1;

            b.quad(a, bb, c, d);
        }
    }

    return toMesh(b);
}

// --- cylinder: radius 0.5, height 1, on y=0 --------------------------------

MeshData buildCylinder(int segments = 24) {
    Builder b;

    const float radius = 0.5f;
    const float halfPi = kPi * 0.5f;
    (void)halfPi;

    // Side.
    for (int i = 0; i <= segments; ++i) {
        const float t = static_cast<float>(i) / segments;
        const float angle = t * 2.0f * kPi;
        const float x = std::cos(angle);
        const float z = std::sin(angle);

        b.add(x * radius, 0.0f, z * radius, x, 0.0f, z);
        b.add(x * radius, 1.0f, z * radius, x, 0.0f, z);
    }

    for (int i = 0; i < segments; ++i) {
        const unsigned int base = static_cast<unsigned int>(i * 2);
        b.quad(base, base + 2, base + 3, base + 1);
    }

    // Caps.
    const unsigned int topCentre = b.add(0, 1, 0, 0, 1, 0);
    const unsigned int bottomCentre = b.add(0, 0, 0, 0, -1, 0);

    for (int i = 0; i < segments; ++i) {
        const float a0 = (static_cast<float>(i) / segments) * 2.0f * kPi;
        const float a1 = (static_cast<float>(i + 1) / segments) * 2.0f * kPi;

        const unsigned int top0 = b.add(std::cos(a0) * radius, 1, std::sin(a0) * radius, 0, 1, 0);
        const unsigned int top1 = b.add(std::cos(a1) * radius, 1, std::sin(a1) * radius, 0, 1, 0);
        b.tri(topCentre, top1, top0);

        const unsigned int bot0 = b.add(std::cos(a0) * radius, 0, std::sin(a0) * radius, 0, -1, 0);
        const unsigned int bot1 = b.add(std::cos(a1) * radius, 0, std::sin(a1) * radius, 0, -1, 0);
        b.tri(bottomCentre, bot0, bot1);
    }

    return toMesh(b);
}

// --- cone: radius 0.5, height 1, on y=0 ------------------------------------

MeshData buildCone(int segments = 24) {
    Builder b;

    const float radius = 0.5f;
    const float height = 1.0f;

    // Side: apex at the top, ring at the base.
    for (int i = 0; i < segments; ++i) {
        const float a0 = (static_cast<float>(i) / segments) * 2.0f * kPi;
        const float a1 = (static_cast<float>(i + 1) / segments) * 2.0f * kPi;

        const float x0 = std::cos(a0) * radius;
        const float z0 = std::sin(a0) * radius;
        const float x1 = std::cos(a1) * radius;
        const float z1 = std::sin(a1) * radius;

        // Slope normal: rotate the radial direction by the cone angle.
        const float slope = radius / height;
        const float len = std::sqrt(1.0f + slope * slope);

        const unsigned int apex = b.add(0, height, 0, 0, 1, 0);
        const unsigned int v0 = b.add(x0, 0, z0, x0 / len * 1.0f, slope / len, z0 / len * 1.0f);
        const unsigned int v1 = b.add(x1, 0, z1, x1 / len * 1.0f, slope / len, z1 / len * 1.0f);
        b.tri(apex, v1, v0);
    }

    // Base cap.
    const unsigned int centre = b.add(0, 0, 0, 0, -1, 0);
    for (int i = 0; i < segments; ++i) {
        const float a0 = (static_cast<float>(i) / segments) * 2.0f * kPi;
        const float a1 = (static_cast<float>(i + 1) / segments) * 2.0f * kPi;

        const unsigned int v0 = b.add(std::cos(a0) * radius, 0, std::sin(a0) * radius, 0, -1, 0);
        const unsigned int v1 = b.add(std::cos(a1) * radius, 0, std::sin(a1) * radius, 0, -1, 0);
        b.tri(centre, v0, v1);
    }

    return toMesh(b);
}

// --- torus: major radius 0.35, minor 0.15, resting on y=0 -----------------

MeshData buildTorus(int majorSegments = 32, int minorSegments = 16) {
    Builder b;

    const float major = 0.35f;
    const float minor = 0.15f;
    // Lay the ring flat: it sits on the ground like a hoop.
    const float centreY = minor;

    for (int i = 0; i <= majorSegments; ++i) {
        const float u = (static_cast<float>(i) / majorSegments) * 2.0f * kPi;
        const float cosU = std::cos(u);
        const float sinU = std::sin(u);

        for (int j = 0; j <= minorSegments; ++j) {
            const float v = (static_cast<float>(j) / minorSegments) * 2.0f * kPi;
            const float cosV = std::cos(v);
            const float sinV = std::sin(v);

            const float x = (major + minor * cosV) * cosU;
            const float z = (major + minor * cosV) * sinU;
            const float y = minor * sinV;

            // Normal points from the tube centre outward.
            const float nx = cosV * cosU;
            const float ny = sinV;
            const float nz = cosV * sinU;

            b.add(x, y + centreY, z, nx, ny, nz);
        }
    }

    for (int i = 0; i < majorSegments; ++i) {
        for (int j = 0; j < minorSegments; ++j) {
            const unsigned int row0 = static_cast<unsigned int>(i * (minorSegments + 1));
            const unsigned int row1 = static_cast<unsigned int>((i + 1) * (minorSegments + 1));

            const unsigned int a = row0 + j;
            const unsigned int bb = row1 + j;
            const unsigned int c = row1 + j + 1;
            const unsigned int d = row0 + j + 1;

            b.quad(a, c, bb, d);
        }
    }

    return toMesh(b);
}

// Mesh cache indexed by si3d_mesh_kind. Index 0 (NONE) stays null.
MeshData g_meshes[SI3D_MESH_TORUS + 1];
bool g_built = false;

}  // namespace

void buildAllMeshes() {
    if (g_built) {
        return;
    }

    g_meshes[SI3D_MESH_CUBE] = buildCube();
    g_meshes[SI3D_MESH_SPHERE] = buildSphere();
    g_meshes[SI3D_MESH_PLANE] = buildPlane();
    g_meshes[SI3D_MESH_CYLINDER] = buildCylinder();
    g_meshes[SI3D_MESH_CONE] = buildCone();
    g_meshes[SI3D_MESH_TORUS] = buildTorus();

    g_built = true;
}

void releaseAllMeshes() {
    for (auto& mesh : g_meshes) {
        delete[] mesh.vertices;
        delete[] mesh.indices;
        mesh = MeshData{};
    }
    g_built = false;
}

const MeshData* getMesh(int meshKind) {
    if (meshKind <= SI3D_MESH_NONE || meshKind > SI3D_MESH_TORUS) {
        return nullptr;
    }
    const MeshData& mesh = g_meshes[meshKind];
    return mesh.vertexCount > 0 ? &mesh : nullptr;
}

}  // namespace si3d_gl
