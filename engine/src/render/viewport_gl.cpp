// Native OpenGL viewport for the SE3D editor (M1).
//
// Design notes
// ------------
// The UI runs on the WPF thread, the renderer runs on its own thread with its
// own device context and OpenGL context. The two threads communicate through a
// struct of plain values updated under a small CRITICAL_SECTION: the UI thread
// writes mouse/camera/size updates, the renderer copies them once per frame.
// This means no UI stalls when the driver is slow, and the layout stays
// identical to a future RHI implementation.
//
// Rendering uses legacy fixed-function OpenGL 1.1 only (the surface guaranteed
// by opengl32.dll on Windows). That is enough for the M1 placeholder scene and
// avoids shipping any third-party GL loader; a shader-based renderer replaces
// this module in M3.

#include "se3d/render.h"

#define WIN32_LEAN_AND_MEAN
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <GL/gl.h>

#include <atomic>
#include <chrono>
#include <cmath>
#include <cstring>
#include <thread>
#include <vector>

#include "se3d/scene.h"
#include "se3d/ui.h"
#include "font.h"
#include "mesh.h"

namespace {

constexpr double kPi = 3.14159265358979323846;

// --- tiny vector math -------------------------------------------------------

struct V3 {
    float x = 0.0f, y = 0.0f, z = 0.0f;

    V3 operator+(const V3& o) const { return {x + o.x, y + o.y, z + o.z}; }
    V3 operator-(const V3& o) const { return {x - o.x, y - o.y, z - o.z}; }
    V3 operator*(float s) const { return {x * s, y * s, z * s}; }
};

inline V3 cross(const V3& a, const V3& b) {
    return {a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x};
}

inline V3 normalize(const V3& v) {
    const float len = std::sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
    return len > 1e-6f ? v * (1.0f / len) : V3{0.0f, 1.0f, 0.0f};
}

}  // namespace

struct se3d_viewport {
    // ---- shared state (guarded by lock) ---------------------------------
    CRITICAL_SECTION lock{};
    bool  lockReady = false;

    int   width = 0;
    int   height = 0;

    // Camera: spherical around the origin.
    float yaw = -0.62f;
    float pitch = 0.48f;
    float distance = 9.5f;

    bool  dirty = true;

    // ---- renderer-thread owned ------------------------------------------
    HWND  hwnd = nullptr;
    HDC   dc = nullptr;
    HGLRC rc = nullptr;

    std::atomic<bool> running{false};
    std::atomic<bool> ready{false};

    std::thread       thread;
    std::atomic<unsigned long long> lastFrameTicks{0};
    std::atomic<float> fps{0.0f};

    // Scene to draw. Set once at creation; nodes are snapshotted per frame.
    se3d_scene* scene = nullptr;

    // UI overlay owned by the host; rendered as a 2D pass after the scene.
    se3d_ui* ui = nullptr;

    // Third person follow target, -1 disables it.
    int   followNode = -1;
    float followHeight = 1.0f;
    std::vector<se3d_node_snapshot> nodeCache;
    std::vector<se3d_transform> worldCache;
    std::vector<char> resolved;
    float shadowDir[3] = {0.35f, -1.0f, 0.35f};
};

namespace {

thread_local char g_error[256] = {0};

void setError(const char* message) {
    std::strncpy(g_error, message != nullptr ? message : "", sizeof(g_error) - 1);
    g_error[sizeof(g_error) - 1] = '\0';
}

bool ensurePixelFormat(HDC dc) {
    PIXELFORMATDESCRIPTOR pfd{};
    pfd.nSize = sizeof(pfd);
    pfd.nVersion = 1;
    pfd.dwFlags = PFD_DRAW_TO_WINDOW | PFD_SUPPORT_OPENGL | PFD_DOUBLEBUFFER;
    pfd.iPixelType = PFD_TYPE_RGBA;
    pfd.cColorBits = 32;
    pfd.cDepthBits = 24;
    pfd.cStencilBits = 8;
    pfd.iLayerType = PFD_MAIN_PLANE;

    // The child window may already have a format from a previous context.
    const int existing = GetPixelFormat(dc);
    if (existing != 0) {
        return true;
    }

    const int format = ChoosePixelFormat(dc, &pfd);
    if (format == 0) {
        setError("ChoosePixelFormat failed");
        return false;
    }
    if (!SetPixelFormat(dc, format, &pfd)) {
        setError("SetPixelFormat failed");
        return false;
    }
    return true;
}

void applyProjection(int width, int height) {
    if (height <= 0) {
        height = 1;
    }

    const double aspect = static_cast<double>(width) / static_cast<double>(height);
    const double fovY = 55.0 * kPi / 180.0;
    const double nearPlane = 0.1;
    const double farPlane = 500.0;
    const double top = nearPlane * std::tan(fovY * 0.5);
    const double right = top * aspect;

    glMatrixMode(GL_PROJECTION);
    glLoadIdentity();
    glFrustum(-right, right, -top, top, nearPlane, farPlane);
    glMatrixMode(GL_MODELVIEW);
}

// Rotation-only part of the view matrix for a given camera orientation.
// Used by the scene camera and the corner gizmo so they always agree.
void buildCameraRotation(float yaw, float pitch, float out[16]) {
    const float cp = std::cos(pitch);
    const V3 eye{cp * std::sin(yaw), std::sin(pitch), cp * std::cos(yaw)};

    const V3 forward = normalize(V3{0.0f, 0.0f, 0.0f} - eye);
    const V3 up{0.0f, 1.0f, 0.0f};
    const V3 side = normalize(cross(forward, up));
    const V3 trueUp = cross(side, forward);

    out[0] = side.x;   out[1] = trueUp.x; out[2] = -forward.x; out[3] = 0.0f;
    out[4] = side.y;   out[5] = trueUp.y; out[6] = -forward.y; out[7] = 0.0f;
    out[8] = side.z;   out[9] = trueUp.z; out[10] = -forward.z; out[11] = 0.0f;
    out[12] = 0.0f;    out[13] = 0.0f;    out[14] = 0.0f;      out[15] = 1.0f;
}

// One shared camera setup for both the scene and the gizmo math.
// The orbit target defaults to just above the origin; follow mode overrides it
// with the tracked node so the camera trails whatever it is looking at.
void applyCamera(float yaw, float pitch, float distance, const V3& target) {
    const float cp = std::cos(pitch);
    const V3 eye{
        target.x + distance * cp * std::sin(yaw),
        target.y + distance * std::sin(pitch),
        target.z + distance * cp * std::cos(yaw),
    };

    float m[16];
    buildCameraRotation(yaw, pitch, m);

    glLoadIdentity();
    glMultMatrixf(m);
    glTranslatef(-eye.x, -eye.y, -eye.z);
}

void drawGrid() {
    const int extent = 12;
    const float step = 1.0f;

    glLineWidth(1.0f);
    glBegin(GL_LINES);
    for (int i = -extent; i <= extent; ++i) {
        const float t = i * step;
        const bool major = (i == 0);
        if (major) {
            glColor3f(0.23f, 0.25f, 0.29f);
        } else {
            glColor3f(0.17f, 0.18f, 0.21f);
        }

        const float e = extent * step;
        glVertex3f(t, 0.0f, -e);
        glVertex3f(t, 0.0f, e);
        glVertex3f(-e, 0.0f, t);
        glVertex3f(e, 0.0f, t);
    }
    glEnd();
}

void drawAxisLine(const V3& from, const V3& to, float r, float g, float b) {
    glColor3f(r, g, b);
    glBegin(GL_LINES);
    glVertex3f(from.x, from.y, from.z);
    glVertex3f(to.x, to.y, to.z);
    glEnd();

    glPointSize(5.0f);
    glBegin(GL_POINTS);
    glVertex3f(to.x, to.y, to.z);
    glEnd();
    glPointSize(1.0f);
}

void drawWorldAxes() {
    const float len = 2.2f;
    drawAxisLine({0, 0, 0}, {len, 0, 0}, 0.84f, 0.35f, 0.42f);
    drawAxisLine({0, 0, 0}, {0, len, 0}, 0.44f, 0.76f, 0.44f);
    drawAxisLine({0, 0, 0}, {0, 0, len}, 0.35f, 0.56f, 0.84f);
}

void drawUnitCube(float r, float g, float b, float lineWidth, bool selected) {
    const V3 v[8] = {
        {-0.5f, 0, -0.5f}, {0.5f, 0, -0.5f}, {0.5f, 1, -0.5f}, {-0.5f, 1, -0.5f},
        {-0.5f, 0, 0.5f},  {0.5f, 0, 0.5f},  {0.5f, 1, 0.5f},  {-0.5f, 1, 0.5f},
    };
    const int edges[12][2] = {
        {0,1},{1,2},{2,3},{3,0},
        {4,5},{5,6},{6,7},{7,4},
        {0,4},{1,5},{2,6},{3,7},
    };

    // Solid, slightly shaded body so objects read as shapes, not only wire.
    glColor4f(r * 0.28f, g * 0.28f, b * 0.30f, 1.0f);
    glBegin(GL_QUADS);
    glVertex3f(-0.5f, 0, 0.5f);  glVertex3f(0.5f, 0, 0.5f);   glVertex3f(0.5f, 1, 0.5f);   glVertex3f(-0.5f, 1, 0.5f);
    glVertex3f(0.5f, 0, -0.5f);  glVertex3f(-0.5f, 0, -0.5f); glVertex3f(-0.5f, 1, -0.5f); glVertex3f(0.5f, 1, -0.5f);
    glVertex3f(0.5f, 0, 0.5f);   glVertex3f(0.5f, 0, -0.5f);  glVertex3f(0.5f, 1, -0.5f);  glVertex3f(0.5f, 1, 0.5f);
    glVertex3f(-0.5f, 0, -0.5f); glVertex3f(-0.5f, 0, 0.5f);  glVertex3f(-0.5f, 1, 0.5f);  glVertex3f(-0.5f, 1, -0.5f);
    glVertex3f(-0.5f, 1, 0.5f);  glVertex3f(0.5f, 1, 0.5f);   glVertex3f(0.5f, 1, -0.5f);  glVertex3f(-0.5f, 1, -0.5f);
    glEnd();

    // Wireframe on top.
    glColor3f(r, g, b);
    glLineWidth(lineWidth);
    glBegin(GL_LINES);
    for (const auto& e : edges) {
        glVertex3f(v[e[0]].x, v[e[0]].y, v[e[0]].z);
        glVertex3f(v[e[1]].x, v[e[1]].y, v[e[1]].z);
    }
    glEnd();

    if (selected) {
        glColor3f(0.30f, 0.62f, 1.0f);
        glLineWidth(2.5f);
        glBegin(GL_LINE_LOOP);
        glVertex3f(-0.5f, 0, -0.5f);
        glVertex3f(0.5f, 0, -0.5f);
        glVertex3f(0.5f, 0, 0.5f);
        glVertex3f(-0.5f, 0, 0.5f);
        glEnd();
    }

    glLineWidth(1.0f);
}

// Non-mesh nodes (camera, light, script) are drawn as a small wireframe gizmo
// instead of a cube, so they stay visible without being mistaken for geometry.
void drawNodeGizmo(float r, float g, float b, bool selected) {
    glColor3f(r, g, b);
    glLineWidth(selected ? 2.2f : 1.3f);

    // Octahedron: cheap, recognizable "point of interest" marker.
    const V3 top{0.0f, 0.85f, 0.0f};
    const V3 bottom{0.0f, -0.15f, 0.0f};
    const V3 ring[4] = {{0.32f, 0.35f, 0.0f}, {0.0f, 0.35f, 0.32f},
                        {-0.32f, 0.35f, 0.0f}, {0.0f, 0.35f, -0.32f}};

    glBegin(GL_LINES);
    for (int i = 0; i < 4; ++i) {
        const V3& a = ring[i];
        const V3& b = ring[(i + 1) % 4];
        glVertex3f(a.x, a.y, a.z);
        glVertex3f(b.x, b.y, b.z);
        glVertex3f(top.x, top.y, top.z);
        glVertex3f(a.x, a.y, a.z);
        glVertex3f(bottom.x, bottom.y, bottom.z);
        glVertex3f(a.x, a.y, a.z);
    }
    glEnd();

    if (selected) {
        glColor3f(0.30f, 0.62f, 1.0f);
        glBegin(GL_LINE_LOOP);
        for (const V3& p : ring) {
            glVertex3f(p.x, p.y, p.z);
        }
        glEnd();
    }

    glLineWidth(1.0f);
}

// Colour per node kind, matching the editor hierarchy icons.
void kindColor(int kind, float& r, float& g, float& b) {
    switch (kind) {
        case SE3D_NODE_CAMERA: r = 0.85f; g = 0.72f; b = 0.35f; break;
        case SE3D_NODE_LIGHT:  r = 0.95f; g = 0.85f; b = 0.40f; break;
        case SE3D_NODE_SCRIPT: r = 0.60f; g = 0.80f; b = 0.55f; break;
        default:               r = 0.56f; g = 0.72f; b = 0.94f; break;
    }
}

// --- mesh rendering ---------------------------------------------------------

// Draws a procedural mesh lit by up to 8 scene lights (fixed-function GL).
// normals are transformed by the inverse-transpose implicitly: we use GL_NORMALIZE
// so non-uniform scales still produce sane shading.
void drawMesh(const se3d_node_snapshot& node, bool selected) {
    const se3d_gl::MeshData* mesh = se3d_gl::getMesh(node.mesh);
    if (mesh == nullptr) {
        return;
    }

    const se3d_material& m = node.material;
    const float r = selected ? m.r * 1.15f + 0.08f : m.r;
    const float g = selected ? m.g * 1.15f + 0.08f : m.g;
    const float b = selected ? m.b * 1.15f + 0.08f : m.b;

    glEnable(GL_LIGHTING);
    glEnable(GL_NORMALIZE);
    glShadeModel(GL_SMOOTH);

    const GLfloat diffuseColor[4] = {r, g, b, m.opacity};
    glMaterialfv(GL_FRONT_AND_BACK, GL_AMBIENT_AND_DIFFUSE, diffuseColor);
    glMaterialf(GL_FRONT_AND_BACK, GL_SHININESS, (1.0f - m.roughness) * 120.0f + 4.0f);

    const GLfloat emission[4] = {
        r * m.emissive, g * m.emissive, b * m.emissive, 1.0f,
    };
    if (m.emissive > 0.0f) {
        glMaterialfv(GL_FRONT_AND_BACK, GL_EMISSION, emission);
    } else {
        const GLfloat noEmission[4] = {0, 0, 0, 1};
        glMaterialfv(GL_FRONT_AND_BACK, GL_EMISSION, noEmission);
    }

    if (m.opacity < 1.0f) {
        glEnable(GL_BLEND);
        glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
        glDepthMask(GL_FALSE);
    } else {
        glDisable(GL_BLEND);
        glDepthMask(GL_TRUE);
    }

    glEnableClientState(GL_VERTEX_ARRAY);
    glEnableClientState(GL_NORMAL_ARRAY);

    glVertexPointer(3, GL_FLOAT, sizeof(se3d_gl::MeshVertex), &mesh->vertices[0].px);
    glNormalPointer(GL_FLOAT, sizeof(se3d_gl::MeshVertex), &mesh->vertices[0].nx);

    glDrawElements(GL_TRIANGLES, mesh->indexCount, GL_UNSIGNED_INT, mesh->indices);

    glDisableClientState(GL_NORMAL_ARRAY);
    glDisableClientState(GL_VERTEX_ARRAY);
    glDisable(GL_LIGHTING);
    glDepthMask(GL_TRUE);

    // Selection outline: draw the wireframe over the shaded mesh.
    if (selected) {
        glColor4f(0.30f, 0.62f, 1.0f, 0.9f);
        glLineWidth(1.6f);
        glPolygonMode(GL_FRONT_AND_BACK, GL_LINE);
        glEnableClientState(GL_VERTEX_ARRAY);
        glVertexPointer(3, GL_FLOAT, sizeof(se3d_gl::MeshVertex), &mesh->vertices[0].px);
        glDrawElements(GL_TRIANGLES, mesh->indexCount, GL_UNSIGNED_INT, mesh->indices);
        glDisableClientState(GL_VERTEX_ARRAY);
        glPolygonMode(GL_FRONT_AND_BACK, GL_FILL);
        glLineWidth(1.0f);
    }
}

// Blob shadow: a cheap dark ellipse under each mesh on the ground plane. Real
// shadow maps come with the shader renderer; this reads correctly in the
// editor and costs one quad per object.
// Projected planar shadow.
//
// The mesh is drawn a second time, flattened onto the ground plane by a
// projection matrix derived from the light direction. That gives a real
// silhouette of the geometry (a cone stays a cone) rather than a blob, and it
// needs nothing beyond fixed-function OpenGL.
void drawProjectedShadow(const se3d_node_snapshot& node, const se3d_transform& t,
                         const float lightDir[3]) {
    const se3d_gl::MeshData* mesh = se3d_gl::getMesh(node.mesh);
    if (mesh == nullptr) {
        return;
    }

    // Light direction points from the light toward the scene, with +y down.
    float lx = -lightDir[0];
    float ly = -lightDir[1];
    float lz = -lightDir[2];

    // A light that is straight down would collapse the matrix; nudge it.
    if (std::fabs(ly) < 0.05f) {
        ly = -0.05f;
    }

    // Shadow projection matrix for the plane y = 0.
    //
    // For a point p, the shadow point s = p - l * (p.y / l.y). Writing that as a
    // matrix gives the classic planar projection below. The matrix is in
    // row-major layout because glMultMatrixf expects column-major, so it is
    // written transposed.
    const float s = 1.0f / ly;

    const GLfloat m[16] = {
        1.0f,   0.0f,   0.0f,   0.0f,   // column 0
        -lx * s, 0.0f,  -lz * s, 0.0f,  // column 1
        0.0f,   0.0f,   1.0f,   0.0f,   // column 2
        0.0f,   0.0f,   0.0f,   1.0f,   // column 3
    };

    glDisable(GL_LIGHTING);
    glEnable(GL_BLEND);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    glDepthMask(GL_FALSE);
    glDisable(GL_CULL_FACE);

    glPushMatrix();

    // Object transform first, then flatten to the ground plane.
    // glMultMatrixf(m) is applied last in code but first to the vertex, which is
    // what we want: the mesh is transformed, then projected onto y = 0.
    glTranslatef(t.px, t.py, t.pz);
    glRotatef(t.rz, 0.0f, 0.0f, 1.0f);
    glRotatef(t.ry, 0.0f, 1.0f, 0.0f);
    glRotatef(t.rx, 1.0f, 0.0f, 0.0f);
    glScalef(t.sx, t.sy, t.sz);

    glMultMatrixf(m);

    const float alpha = 0.28f;
    glColor4f(0.0f, 0.0f, 0.0f, alpha);

    glEnableClientState(GL_VERTEX_ARRAY);
    glVertexPointer(3, GL_FLOAT, sizeof(se3d_gl::MeshVertex), &mesh->vertices[0].px);
    glDrawElements(GL_TRIANGLES, mesh->indexCount, GL_UNSIGNED_INT, mesh->indices);
    glDisableClientState(GL_VERTEX_ARRAY);

    glPopMatrix();

    glDepthMask(GL_TRUE);
    glDisable(GL_BLEND);
}

// Uploads the scene lights into GL's fixed-function pipeline.
void applyLights(const std::vector<se3d_node_snapshot>& nodes,
                 const std::vector<se3d_transform>& world) {
    int lightIndex = 0;

    for (size_t i = 0; i < nodes.size() && lightIndex < 8; ++i) {
        const se3d_node_snapshot& node = nodes[i];
        if (node.kind != SE3D_NODE_LIGHT || !node.active) {
            continue;
        }

        const se3d_transform& t = world[i];

        const GLenum lightId = GL_LIGHT0 + lightIndex;
        glEnable(lightId);

        const se3d_light& l = node.light;
        const GLfloat diffuse[4] = {
            l.r * l.intensity, l.g * l.intensity, l.b * l.intensity, 1.0f,
        };
        const GLfloat ambient[4] = {
            l.r * 0.18f, l.g * 0.18f, l.b * 0.18f, 1.0f,
        };

        glLightfv(lightId, GL_DIFFUSE, diffuse);
        glLightfv(lightId, GL_AMBIENT, ambient);
        glLightfv(lightId, GL_SPECULAR, diffuse);

        const float rx = t.rx * 3.14159265f / 180.0f;
        const float ry = t.ry * 3.14159265f / 180.0f;

        if (l.type == SE3D_LIGHT_DIRECTIONAL) {
            // Direction comes from the node's rotation.
            const float dx = std::sin(ry) * std::cos(rx);
            const float dy = -std::sin(rx);
            const float dz = -std::cos(ry) * std::cos(rx);
            const GLfloat position[4] = {-dx, -dy, -dz, 0.0f};  // w=0 => directional
            glLightfv(lightId, GL_POSITION, position);
        } else {
            const GLfloat position[4] = {t.px, t.py, t.pz, 1.0f};
            glLightfv(lightId, GL_POSITION, position);
            glLightf(lightId, GL_LINEAR_ATTENUATION, 1.0f / std::max(0.1f, l.range));
        }

        if (l.type == SE3D_LIGHT_SPOT) {
            const float rx = t.rx * 3.14159265f / 180.0f;
            const float ry = t.ry * 3.14159265f / 180.0f;
            const GLfloat direction[3] = {
                std::sin(ry) * std::cos(rx),
                -std::sin(rx),
                -std::cos(ry) * std::cos(rx),
            };
            glLightfv(lightId, GL_SPOT_DIRECTION, direction);
            glLightf(lightId, GL_SPOT_CUTOFF, l.spot_angle * 0.5f);
        } else {
            glLightf(lightId, GL_SPOT_CUTOFF, 180.0f);
        }

        ++lightIndex;
    }

    for (int i = lightIndex; i < 8; ++i) {
        glDisable(GL_LIGHT0 + i);
    }

    // A little fill light so unlit sides are not pitch black.
    const GLfloat globalAmbient[4] = {0.16f, 0.17f, 0.20f, 1.0f};
    glLightModelfv(GL_LIGHT_MODEL_AMBIENT, globalAmbient);
    glLightModeli(GL_LIGHT_MODEL_TWO_SIDE, GL_FALSE);
}

// --- hierarchy ---------------------------------------------------------------

// Computes a node's world transform by walking up the parent chain. Scenes are
// stored flat, so this is where parent -> child composition happens.
//
// The walk is iterative with a cycle guard: a malformed scene (a parent cycle)
// must never recurse forever and take down the render thread.
void computeWorldTransform(const std::vector<se3d_node_snapshot>& nodes, int index,
                           std::vector<se3d_transform>& cache,
                           std::vector<char>& resolved) {
    if (index < 0 || index >= static_cast<int>(nodes.size()) || resolved[index]) {
        return;
    }

    // Collect the ancestor chain, stopping at an unresolved root or a cycle.
    std::vector<int> chain;
    int cursor = index;

    while (cursor >= 0 && cursor < static_cast<int>(nodes.size()) && !resolved[cursor]) {
        bool seen = false;
        for (int visited : chain) {
            if (visited == cursor) {
                seen = true;
                break;
            }
        }
        if (seen) {
            break;
        }

        chain.push_back(cursor);
        cursor = nodes[cursor].parent;
    }

    // Compose from the top of the chain down to the requested node.
    for (auto it = chain.rbegin(); it != chain.rend(); ++it) {
        const int nodeIndex = *it;
        const se3d_transform& local = nodes[nodeIndex].transform;
        const int parent = nodes[nodeIndex].parent;

        if (parent < 0 || parent >= static_cast<int>(nodes.size()) || !resolved[parent]) {
            cache[nodeIndex] = local;
        } else {
            const se3d_transform& p = cache[parent];
            se3d_transform world{};

            // Parent scale applies to the child's local offset, then the child
            // scale multiplies its own geometry.
            world.px = p.px + local.px * p.sx;
            world.py = p.py + local.py * p.sy;
            world.pz = p.pz + local.pz * p.sz;

            // Rotations add: good enough for the editor and intuitive for users.
            world.rx = p.rx + local.rx;
            world.ry = p.ry + local.ry;
            world.rz = p.rz + local.rz;

            world.sx = p.sx * local.sx;
            world.sy = p.sy * local.sy;
            world.sz = p.sz * local.sz;

            cache[nodeIndex] = world;
        }

        resolved[nodeIndex] = 1;
    }
}

// --- UI overlay --------------------------------------------------------------

void drawUiRect(float x, float y, float w, float h, const se3d_ui_color& c) {
    glColor4f(c.r, c.g, c.b, c.a);
    glBegin(GL_QUADS);
    glVertex2f(x, y);
    glVertex2f(x + w, y);
    glVertex2f(x + w, y + h);
    glVertex2f(x, y + h);
    glEnd();
}

// Draws one UI item in pixel space with the top left as the origin.
void drawUiText(float x, float y, const char* text, float scale,
                const se3d_ui_color& color, int align) {
    const auto* font = &se3d_gl::kGlyphWidth;

    // Measure first so centring and right alignment are exact.
    float width = 0.0f;
    for (const char* p = text; p != nullptr && *p != '\0'; ++p) {
        width += (se3d_gl::kGlyphWidth + se3d_gl::kGlyphSpacing) * scale;
    }
    (void)font;

    if (align == 1) {
        x -= width * 0.5f;
    } else if (align == 2) {
        x -= width;
    }

    glColor4f(color.r, color.g, color.b, color.a);

    const float pixel = scale;

    glBegin(GL_QUADS);
    float cursor = x;
    for (const char* p = text; p != nullptr && *p != '\0'; ++p) {
        const unsigned char* columns = se3d_gl::glyphColumns(*p);
        if (columns != nullptr) {
            for (int col = 0; col < se3d_gl::kGlyphWidth; ++col) {
                const unsigned char bits = columns[col];
                for (int row = 0; row < se3d_gl::kGlyphHeight; ++row) {
                    if ((bits & (1u << row)) == 0) {
                        continue;
                    }

                    const float px = cursor + col * pixel;
                    const float py = y + row * pixel;
                    glVertex2f(px, py);
                    glVertex2f(px + pixel, py);
                    glVertex2f(px + pixel, py + pixel);
                    glVertex2f(px, py + pixel);
                }
            }
        }
        cursor += (se3d_gl::kGlyphWidth + se3d_gl::kGlyphSpacing) * pixel;
    }
    glEnd();
}

void drawUiOverlay(se3d_ui* ui, int width, int height) {
    if (ui == nullptr) {
        return;
    }

    const int count = se3d_ui_count(ui);
    if (count <= 0) {
        return;
    }

    glViewport(0, 0, width, height);
    glMatrixMode(GL_PROJECTION);
    glLoadIdentity();
    // Pixel space with the origin at the top left.
    glOrtho(0.0, static_cast<double>(width), static_cast<double>(height), 0.0, -1.0, 1.0);
    glMatrixMode(GL_MODELVIEW);
    glLoadIdentity();

    glDisable(GL_DEPTH_TEST);
    glDisable(GL_LIGHTING);
    glDisable(GL_CULL_FACE);
    glEnable(GL_BLEND);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);

    for (int i = 0; i < count; ++i) {
        const se3d_ui_item* item = se3d_ui_item_at(ui, i);
        if (item == nullptr) {
            continue;
        }

        switch (item->kind) {
            case SE3D_UI_PANEL:
                drawUiRect(item->rect.x, item->rect.y, item->rect.w, item->rect.h, item->color);
                break;

            case SE3D_UI_BAR: {
                const float filled = item->rect.w * item->value;
                drawUiRect(item->rect.x, item->rect.y, filled, item->rect.h, item->color);
                break;
            }

            case SE3D_UI_LABEL:
                drawUiText(item->rect.x, item->rect.y, item->text, item->scale,
                           item->color, item->align);
                break;

            default:
                break;
        }
    }

    glDisable(GL_BLEND);
    glEnable(GL_DEPTH_TEST);
}

void drawSceneNodes(se3d_viewport* vp) {
    if (vp->scene == nullptr) {
        // No scene bound yet: keep a simple placeholder visible.
        glPushMatrix();
        glTranslatef(-0.5f, 0.0f, -0.5f);
        glScalef(2.0f, 2.0f, 2.0f);
        drawUnitCube(0.56f, 0.72f, 0.94f, 1.4f, true);
        glPopMatrix();
        return;
    }

    // Use the snapshot taken at the start of the frame. Taking a second snapshot
    // here could see a different node count than worldCache was built for, and
    // reading past worldCache corrupts the heap.
    const int copied = static_cast<int>(vp->nodeCache.size());
    if (copied <= 0 || vp->worldCache.size() < static_cast<size_t>(copied)) {
        return;
    }

    const int selected = se3d_scene_selection(vp->scene);

    // World transforms were composed at the start of the frame.
    const std::vector<se3d_transform>& world = vp->worldCache;

    for (int i = 0; i < copied; ++i) {
        const se3d_node_snapshot& node = vp->nodeCache[i];
        if (!node.active) {
            continue;
        }

        const se3d_transform& t = world[static_cast<size_t>(i)];

        glPushMatrix();
        glTranslatef(t.px, t.py, t.pz);
        glRotatef(t.rz, 0.0f, 0.0f, 1.0f);
        glRotatef(t.ry, 0.0f, 1.0f, 0.0f);
        glRotatef(t.rx, 1.0f, 0.0f, 0.0f);
        glScalef(t.sx, t.sy, t.sz);

        if (node.mesh != SE3D_MESH_NONE) {
            drawMesh(node, i == selected);
        } else {
            float r = 0.0f, g = 0.0f, b = 0.0f;
            kindColor(node.kind, r, g, b);
            drawNodeGizmo(r, g, b, i == selected);
        }

        glPopMatrix();
    }
}

void drawAxisGizmo(int width, int height, float yaw, float pitch) {
    // Small overlay compass in the bottom-right corner.
    const int size = 90;
    glViewport(width - size, 0, size, size);
    glDisable(GL_DEPTH_TEST);

    glMatrixMode(GL_PROJECTION);
    glLoadIdentity();
    glOrtho(-1.35, 1.35, -1.35, 1.35, -10.0, 10.0);

    // Apply only the camera rotation, around a fixed origin: a compass.
    glMatrixMode(GL_MODELVIEW);
    glLoadIdentity();
    // Flip Y because the projection here is Y-up in world space already; the
    // compass reads correctly when the same rotation as the camera is applied.
    float rot[16];
    buildCameraRotation(yaw, pitch, rot);
    glMultMatrixf(rot);

    glLineWidth(2.0f);
    drawAxisLine({0, 0, 0}, {1, 0, 0}, 0.84f, 0.35f, 0.42f);
    drawAxisLine({0, 0, 0}, {0, 1, 0}, 0.44f, 0.76f, 0.44f);
    drawAxisLine({0, 0, 0}, {0, 0, 1}, 0.35f, 0.56f, 0.84f);
    glLineWidth(1.0f);

    glEnable(GL_DEPTH_TEST);
}

void renderFrame(se3d_viewport* vp) {
    if (vp == nullptr || vp->rc == nullptr) {
        return;
    }

    if (!wglMakeCurrent(vp->dc, vp->rc)) {
        return;
    }

    // Snapshot shared state once, so the whole frame is consistent.
    int width = 0;
    int height = 0;
    float yaw = 0.0f, pitch = 0.0f, distance = 10.0f;

    EnterCriticalSection(&vp->lock);
    width = vp->width;
    height = vp->height;
    yaw = vp->yaw;
    pitch = vp->pitch;
    distance = vp->distance;
    vp->dirty = false;
    LeaveCriticalSection(&vp->lock);

    if (width <= 0 || height <= 0) {
        return;
    }

    glViewport(0, 0, width, height);
    glClearColor(0.102f, 0.110f, 0.125f, 1.0f);
    glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);

    // Soft radial backdrop so the empty scene does not look flat.
    glMatrixMode(GL_PROJECTION);
    glLoadIdentity();
    glOrtho(0.0, 1.0, 0.0, 1.0, -1.0, 1.0);
    glMatrixMode(GL_MODELVIEW);
    glLoadIdentity();
    glDisable(GL_DEPTH_TEST);

    glBegin(GL_QUADS);
    glColor3f(0.078f, 0.086f, 0.098f);
    glVertex2f(0.0f, 0.0f);
    glVertex2f(1.0f, 0.0f);
    glColor3f(0.129f, 0.141f, 0.161f);
    glVertex2f(1.0f, 1.0f);
    glVertex2f(0.0f, 1.0f);
    glEnd();

    glEnable(GL_DEPTH_TEST);
    glEnable(GL_BLEND);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    glEnable(GL_LINE_SMOOTH);

    applyProjection(width, height);
    // Orbit target: the tracked node in follow mode, otherwise just above the
    // origin so the scene sits centred.
    V3 cameraTarget{0.0f, 1.0f, 0.0f};
    if (vp->followNode >= 0 && vp->scene != nullptr) {
        se3d_transform follow{};
        se3d_scene_get_transform(vp->scene, vp->followNode, &follow);
        cameraTarget = V3{follow.px, follow.py + vp->followHeight, follow.pz};
    }

    applyCamera(yaw, pitch, distance, cameraTarget);

    // Snapshot nodes once so lighting and geometry agree for the whole frame.
    if (vp->scene != nullptr) {
        const int count = se3d_scene_node_count(vp->scene);
        if (count > 0) {
            vp->nodeCache.resize(static_cast<size_t>(count));
            const int copied = se3d_scene_copy_nodes(vp->scene, vp->nodeCache.data(), count);

            // The scene can shrink between the count and the copy; trust the
            // actual number of copied nodes from here on.
            vp->nodeCache.resize(static_cast<size_t>(copied));

            // Compose parent transforms into world space once per frame.
            vp->worldCache.assign(static_cast<size_t>(copied), se3d_transform{});
            vp->resolved.assign(static_cast<size_t>(copied), 0);
            for (int i = 0; i < copied; ++i) {
                computeWorldTransform(vp->nodeCache, i, vp->worldCache, vp->resolved);
            }

            applyLights(vp->nodeCache, vp->worldCache);

            // Find the first directional light for the shadow projection.
            float shadowLight[3] = {0.35f, -1.0f, 0.35f};
            for (const auto& node : vp->nodeCache) {
                if (node.kind != SE3D_NODE_LIGHT || !node.active ||
                    node.light.type != SE3D_LIGHT_DIRECTIONAL) {
                    continue;
                }

                // Direction from the node's rotation: same formula as the light.
                const int index = static_cast<int>(&node - vp->nodeCache.data());
                const se3d_transform lt = vp->worldCache[static_cast<size_t>(index)];
                const float rx = lt.rx * 3.14159265f / 180.0f;
                const float ry = lt.ry * 3.14159265f / 180.0f;
                shadowLight[0] = std::sin(ry) * std::cos(rx);
                shadowLight[1] = -std::sin(rx);
                shadowLight[2] = -std::cos(ry) * std::cos(rx);
                break;
            }

            vp->shadowDir[0] = shadowLight[0];
            vp->shadowDir[1] = shadowLight[1];
            vp->shadowDir[2] = shadowLight[2];
        } else {
            vp->nodeCache.clear();
            vp->worldCache.clear();
            vp->resolved.clear();
        }
    }

    drawWorldAxes();
    drawSceneNodes(vp);

    // Shadows after the geometry so the ground slab cannot cover them. Depth
    // testing keeps them from drawing over objects that stand above the ground.
    if (vp->scene != nullptr) {
        glDisable(GL_LIGHTING);
        glEnable(GL_DEPTH_TEST);
        glDepthFunc(GL_LEQUAL);
        glEnable(GL_POLYGON_OFFSET_FILL);
        glPolygonOffset(-2.0f, -2.0f);

        for (size_t i = 0; i < vp->nodeCache.size(); ++i) {
            if (vp->nodeCache[i].active) {
                drawProjectedShadow(vp->nodeCache[i], vp->worldCache[i], vp->shadowDir);
            }
        }

        glDisable(GL_POLYGON_OFFSET_FILL);
        glDepthFunc(GL_LESS);
    }

    glDisable(GL_LIGHTING);
    drawAxisGizmo(width, height, yaw, pitch);

    // UI is drawn last, on top of everything, in pixel space.
    if (vp->ui != nullptr) {
        drawUiOverlay(vp->ui, width, height);
    }

    SwapBuffers(vp->dc);
    wglMakeCurrent(nullptr, nullptr);
}

void rendererThread(se3d_viewport* vp) {
    if (!wglMakeCurrent(vp->dc, vp->rc)) {
        setError("wglMakeCurrent failed on render thread");
        vp->running = false;
        return;
    }

    // Report an upper bound on the GL version to help diagnosing drivers.
    const char* renderer = reinterpret_cast<const char*>(glGetString(GL_RENDERER));
    (void)renderer;

    // Procedural meshes are uploaded lazily on the render thread, once the
    // context is guaranteed current.
    se3d_gl::buildAllMeshes();

    vp->ready = true;

    while (vp->running.load(std::memory_order_relaxed)) {
        const auto frameStart = GetTickCount64();
        renderFrame(vp);

        // Measure the real presentation rate for the editor status bar.
        static thread_local int frames = 0;
        static thread_local unsigned long long windowStart = GetTickCount64();
        ++frames;
        const auto now = GetTickCount64();
        if (now - windowStart >= 500) {
            vp->fps.store(static_cast<float>(frames) * 1000.0f / static_cast<float>(now - windowStart),
                          std::memory_order_relaxed);
            frames = 0;
            windowStart = now;
        }

        // Pace the thread near 60 Hz. Windows timer granularity is coarse, so
        // subtract the time actually spent rendering instead of a fixed sleep.
        constexpr unsigned long long kTargetMs = 16;
        const auto frameCost = GetTickCount64() - frameStart;
        if (frameCost < kTargetMs) {
            std::this_thread::sleep_for(std::chrono::milliseconds(kTargetMs - frameCost));
        }
    }

    wglMakeCurrent(nullptr, nullptr);
}

}  // namespace

extern "C" {

se3d_viewport* se3d_viewport_create(void* hwnd, int width, int height) {
    if (hwnd == nullptr) {
        setError("viewport: HWND is null");
        return nullptr;
    }

    auto* vp = new se3d_viewport();
    InitializeCriticalSection(&vp->lock);
    vp->lockReady = true;

    vp->hwnd = static_cast<HWND>(hwnd);
    vp->width = width;
    vp->height = height;
    vp->dc = GetDC(vp->hwnd);

    if (vp->dc == nullptr) {
        setError("viewport: GetDC failed");
        se3d_viewport_destroy(vp);
        return nullptr;
    }

    if (!ensurePixelFormat(vp->dc)) {
        se3d_viewport_destroy(vp);
        return nullptr;
    }

    vp->rc = wglCreateContext(vp->dc);
    if (vp->rc == nullptr) {
        setError("viewport: wglCreateContext failed");
        se3d_viewport_destroy(vp);
        return nullptr;
    }

    vp->running = true;
    vp->thread = std::thread(rendererThread, vp);

    // Give the render thread a moment to make its context current; without
    // this the first UI-side resize can race the very first frame.
    for (int i = 0; i < 100 && !vp->ready.load(); ++i) {
        std::this_thread::sleep_for(std::chrono::milliseconds(5));
    }

    if (!vp->ready.load()) {
        setError(g_error[0] != '\0' ? g_error : "viewport: render thread did not start");
        se3d_viewport_destroy(vp);
        return nullptr;
    }

    return vp;
}

void se3d_viewport_destroy(se3d_viewport* vp) {
    if (vp == nullptr) {
        return;
    }

    vp->running = false;
    if (vp->thread.joinable()) {
        vp->thread.join();
    }

    // Never let the render thread keep a stale scene pointer alive.
    vp->scene = nullptr;
    vp->nodeCache.clear();

    // Mesh data is CPU-side only, but release it with the owner thread.
    if (vp->rc != nullptr) {
        wglMakeCurrent(vp->dc, vp->rc);
        se3d_gl::releaseAllMeshes();
        wglMakeCurrent(nullptr, nullptr);
    }

    if (vp->rc != nullptr) {
        wglMakeCurrent(nullptr, nullptr);
        wglDeleteContext(vp->rc);
        vp->rc = nullptr;
    }

    if (vp->dc != nullptr && vp->hwnd != nullptr) {
        ReleaseDC(vp->hwnd, vp->dc);
        vp->dc = nullptr;
    }

    if (vp->lockReady) {
        DeleteCriticalSection(&vp->lock);
        vp->lockReady = false;
    }

    delete vp;
}

void se3d_viewport_render(se3d_viewport* vp) {
    // Rendering happens continuously on the dedicated thread; this is a no-op
    // kept in the API so the host can force an extra frame if it ever needs to.
    (void)vp;
}

void se3d_viewport_resize(se3d_viewport* vp, int width, int height) {
    if (vp == nullptr || !vp->lockReady) {
        return;
    }

    if (width < 1) width = 1;
    if (height < 1) height = 1;

    EnterCriticalSection(&vp->lock);
    vp->width = width;
    vp->height = height;
    vp->dirty = true;
    LeaveCriticalSection(&vp->lock);
}

void se3d_viewport_orbit(se3d_viewport* vp, float dx, float dy) {
    if (vp == nullptr || !vp->lockReady) {
        return;
    }

    EnterCriticalSection(&vp->lock);
    vp->yaw -= dx * 0.01f;
    // Vertical orbit is inverted on purpose: dragging down looks up, which is
    // what the editor's users expect.
    vp->pitch += dy * 0.01f;
    if (vp->pitch > 1.4f) vp->pitch = 1.4f;
    if (vp->pitch < -1.4f) vp->pitch = -1.4f;
    vp->dirty = true;
    LeaveCriticalSection(&vp->lock);
}

void se3d_viewport_zoom(se3d_viewport* vp, float delta) {
    if (vp == nullptr || !vp->lockReady) {
        return;
    }

    EnterCriticalSection(&vp->lock);
    vp->distance *= (delta > 0.0f) ? 0.9f : 1.1f;
    if (vp->distance < 2.5f) vp->distance = 2.5f;
    if (vp->distance > 40.0f) vp->distance = 40.0f;
    vp->dirty = true;
    LeaveCriticalSection(&vp->lock);
}

void se3d_viewport_reset_camera(se3d_viewport* vp) {
    if (vp == nullptr || !vp->lockReady) {
        return;
    }

    EnterCriticalSection(&vp->lock);
    vp->yaw = -0.62f;
    vp->pitch = 0.48f;
    vp->distance = 9.5f;
    vp->dirty = true;
    LeaveCriticalSection(&vp->lock);
}

void se3d_viewport_set_scene(se3d_viewport* vp, void* scene) {
    if (vp == nullptr) {
        return;
    }
    // The scene pointer is only read on the render thread and the editor keeps
    // the scene alive for the whole session, so no extra synchronisation here.
    vp->scene = static_cast<se3d_scene*>(scene);
}

void se3d_viewport_set_ui(se3d_viewport* vp, void* ui) {
    if (vp == nullptr) {
        return;
    }
    vp->ui = static_cast<se3d_ui*>(ui);
}

void se3d_viewport_follow(se3d_viewport* vp, void* scene, int nodeIndex,
                          float distance, float height) {
    if (vp == nullptr) {
        return;
    }

    if (scene != nullptr) {
        vp->scene = static_cast<se3d_scene*>(scene);
    }

    vp->followNode = nodeIndex;
    vp->followHeight = height;

    if (distance > 0.0f) {
        EnterCriticalSection(&vp->lock);
        vp->distance = distance;
        LeaveCriticalSection(&vp->lock);
    }
}

int se3d_viewport_is_ready(se3d_viewport* vp) {    return (vp != nullptr && vp->ready.load()) ? 1 : 0;
}

void se3d_viewport_size(se3d_viewport* vp, int* width, int* height) {
    if (vp == nullptr) {
        if (width != nullptr) *width = 0;
        if (height != nullptr) *height = 0;
        return;
    }

    EnterCriticalSection(&vp->lock);
    if (width != nullptr) *width = vp->width;
    if (height != nullptr) *height = vp->height;
    LeaveCriticalSection(&vp->lock);
}

float se3d_viewport_fps(se3d_viewport* vp) {    return vp != nullptr ? vp->fps.load(std::memory_order_relaxed) : 0.0f;
}

const char* se3d_viewport_error(void) {
    return g_error;
}

}  // extern "C"
