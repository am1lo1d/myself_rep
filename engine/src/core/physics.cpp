// SE3D physics solver (M7).
//
// Bodies are axis aligned boxes and spheres. The solver runs a few relaxation
// iterations per fixed step, which keeps stacked boxes stable enough for a
// game while staying small and dependency free.

#include "se3d/physics.h"

#include <algorithm>
#include <cmath>
#include <vector>

#define WIN32_LEAN_AND_MEAN
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>

namespace {

constexpr int   kIterations = 4;
constexpr float kRestitution = 0.05f;
constexpr float kFriction = 0.35f;
constexpr float kSleepVelocity = 0.02f;

struct Body {
    int   node = -1;
    int   kind = SE3D_COLLIDER_NONE;
    float hx = 0.5f, hy = 0.5f, hz = 0.5f;

    // Centre of the body in world space.
    float cx = 0.0f, cy = 0.0f, cz = 0.0f;

    float vx = 0.0f, vy = 0.0f, vz = 0.0f;

    bool  isStatic = false;
    float invMass = 1.0f;

    // The node transform is authored with the origin at the base, so the body
    // keeps the offset between the node position and the body centre.
    float baseOffsetY = 0.0f;
    float grounded = 0.0f;
};

}  // namespace

struct se3d_physics {
    se3d_scene*       scene = nullptr;
    std::vector<Body> bodies;
    float             gravity = 9.81f;
    int               contacts = 0;
    CRITICAL_SECTION  lock{};
    bool              lockReady = false;
};

namespace {

se3d_physics* g_physics = nullptr;

struct PhysicsLock {
    explicit PhysicsLock(se3d_physics* p) : physics(p) {
        EnterCriticalSection(&physics->lock);
    }
    ~PhysicsLock() { LeaveCriticalSection(&physics->lock); }
    se3d_physics* physics;
};

// Rebuilds a body from the scene node, including its collider.
bool readBody(se3d_physics* physics, int node, Body& out) {
    se3d_collider collider{};
    se3d_scene_get_collider(physics->scene, node, &collider);
    if (collider.kind == SE3D_COLLIDER_NONE) {
        return false;
    }

    se3d_transform t{};
    se3d_scene_get_transform(physics->scene, node, &t);

    out.node = node;
    out.kind = collider.kind;
    out.isStatic = collider.isStatic != 0;
    out.invMass = out.isStatic || collider.mass <= 0.0f ? 0.0f : 1.0f / collider.mass;

    if (collider.kind == SE3D_COLLIDER_SPHERE) {
        out.hx = collider.halfX;
        out.hy = collider.halfX;
        out.hz = collider.halfX;
    } else {
        out.hx = collider.halfX;
        out.hy = collider.halfY;
        out.hz = collider.halfZ;
    }

    out.cy = t.py + out.hy;
    out.cx = t.px;
    out.cz = t.pz;
    out.baseOffsetY = out.hy;

    return true;
}

void writeBack(se3d_physics* physics, const Body& body) {
    se3d_transform t{};
    se3d_scene_get_transform(physics->scene, body.node, &t);
    t.px = body.cx;
    t.py = body.cy - body.baseOffsetY;
    t.pz = body.cz;
    se3d_scene_set_transform(physics->scene, body.node, &t);
}

// Axis aligned overlap test for two boxes.
bool boxesOverlap(const Body& a, const Body& b,
                  float& overlapX, float& overlapY, float& overlapZ) {
    const float dx = std::fabs(a.cx - b.cx);
    const float dy = std::fabs(a.cy - b.cy);
    const float dz = std::fabs(a.cz - b.cz);

    overlapX = a.hx + b.hx - dx;
    overlapY = a.hy + b.hy - dy;
    overlapZ = a.hz + b.hz - dz;

    return overlapX > 0.0f && overlapY > 0.0f && overlapZ > 0.0f;
}

void resolveBoxes(Body& a, Body& b) {
    float ox = 0.0f, oy = 0.0f, oz = 0.0f;
    if (!boxesOverlap(a, b, ox, oy, oz)) {
        return;
    }

    // Push apart along the axis with the smallest penetration.
    if (oy <= ox && oy <= oz) {
        const float direction = a.cy < b.cy ? -1.0f : 1.0f;
        const float total = a.invMass + b.invMass;
        if (total <= 0.0f) {
            return;
        }

        const float shareA = a.invMass / total;
        const float shareB = b.invMass / total;

        a.cy += direction * oy * shareA;
        b.cy -= direction * oy * shareB;

        // Cancel vertical velocity along the contact and mark the top body as
        // grounded so scripts can check it.
        if (direction < 0.0f) {
            if (a.vy < 0.0f) a.vy = -a.vy * kRestitution;
            a.grounded = 1.0f;
        } else {
            if (b.vy < 0.0f) b.vy = -b.vy * kRestitution;
            b.grounded = 1.0f;
        }
        return;
    }

    if (ox <= oz) {
        const float direction = a.cx < b.cx ? -1.0f : 1.0f;
        const float total = a.invMass + b.invMass;
        if (total <= 0.0f) {
            return;
        }

        a.cx += direction * ox * (a.invMass / total);
        b.cx -= direction * ox * (b.invMass / total);
        a.vx *= (1.0f - kFriction);
        b.vx *= (1.0f - kFriction);
        return;
    }

    const float direction = a.cz < b.cz ? -1.0f : 1.0f;
    const float total = a.invMass + b.invMass;
    if (total <= 0.0f) {
        return;
    }

    a.cz += direction * oz * (a.invMass / total);
    b.cz -= direction * oz * (b.invMass / total);
    a.vz *= (1.0f - kFriction);
    b.vz *= (1.0f - kFriction);
}

}  // namespace

extern "C" {

se3d_physics* se3d_physics_create(se3d_scene* scene) {
    if (scene == nullptr) {
        return nullptr;
    }

    auto* physics = new se3d_physics();
    physics->scene = scene;
    InitializeCriticalSection(&physics->lock);
    physics->lockReady = true;

    g_physics = physics;
    se3d_physics_build(physics);
    return physics;
}

void se3d_physics_destroy(se3d_physics* physics) {
    if (physics == nullptr) {
        return;
    }

    if (physics->lockReady) {
        DeleteCriticalSection(&physics->lock);
    }

    if (g_physics == physics) {
        g_physics = nullptr;
    }

    delete physics;
}

void se3d_physics_build(se3d_physics* physics) {
    if (physics == nullptr) {
        return;
    }

    PhysicsLock lock(physics);
    physics->bodies.clear();

    const int count = se3d_scene_node_count(physics->scene);
    for (int i = 0; i < count; ++i) {
        Body body;
        if (readBody(physics, i, body)) {
            physics->bodies.push_back(body);
        }
    }
}

void se3d_physics_step(se3d_physics* physics, float deltaTime) {
    if (physics == nullptr || deltaTime <= 0.0f) {
        return;
    }

    PhysicsLock lock(physics);

    // Integrate gravity and velocity.
    for (auto& body : physics->bodies) {
        body.grounded = 0.0f;

        if (body.isStatic) {
            continue;
        }

        body.vy -= physics->gravity * deltaTime;

        // Terminal velocity keeps falling bodies from tunnelling.
        if (body.vy < -30.0f) {
            body.vy = -30.0f;
        }

        body.cx += body.vx * deltaTime;
        body.cy += body.vy * deltaTime;
        body.cz += body.vz * deltaTime;

        // Ground plane at y = 0.
        const float floorY = body.hy;
        if (body.cy < floorY) {
            body.cy = floorY;
            if (body.vy < 0.0f) {
                body.vy = -body.vy * kRestitution;
                if (std::fabs(body.vy) < kSleepVelocity) {
                    body.vy = 0.0f;
                }
            }
            body.grounded = 1.0f;
        }

        // Air drag keeps things settling instead of drifting forever.
        body.vx *= (1.0f - 0.02f);
        body.vz *= (1.0f - 0.02f);
    }

    // Resolve pairs a few times so stacks settle.
    int contacts = 0;
    for (int iteration = 0; iteration < kIterations; ++iteration) {
        for (size_t i = 0; i < physics->bodies.size(); ++i) {
            for (size_t j = i + 1; j < physics->bodies.size(); ++j) {
                Body& a = physics->bodies[i];
                Body& b = physics->bodies[j];

                if (a.isStatic && b.isStatic) {
                    continue;
                }

                float ox = 0.0f, oy = 0.0f, oz = 0.0f;
                if (boxesOverlap(a, b, ox, oy, oz)) {
                    resolveBoxes(a, b);
                    if (iteration == 0) {
                        ++contacts;
                    }
                }
            }
        }
    }

    physics->contacts = contacts;

    // Write results back to the scene.
    for (const auto& body : physics->bodies) {
        if (!body.isStatic) {
            writeBack(physics, body);
        } else {
            // Static bodies still need their authored transform preserved.
            writeBack(physics, body);
        }
    }
}

void se3d_physics_set_gravity(se3d_physics* physics, float gravity) {
    if (physics == nullptr) {
        return;
    }
    PhysicsLock lock(physics);
    physics->gravity = gravity;
}

float se3d_physics_gravity(se3d_physics* physics) {
    return physics != nullptr ? physics->gravity : 0.0f;
}

int se3d_physics_body_count(se3d_physics* physics) {
    if (physics == nullptr) {
        return 0;
    }

    PhysicsLock lock(physics);
    int count = 0;
    for (const auto& body : physics->bodies) {
        if (!body.isStatic) {
            ++count;
        }
    }
    return count;
}

int se3d_physics_contact_count(se3d_physics* physics) {
    return physics != nullptr ? physics->contacts : 0;
}

}  // extern "C"
