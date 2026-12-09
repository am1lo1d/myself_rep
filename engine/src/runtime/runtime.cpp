// SE3D play-mode runtime (M4).
//
// Design
// ------
// * Fixed timestep (120 Hz) with an accumulator: simulation is deterministic
//   regardless of how fast the editor repaints.
// * A dedicated thread advances the sim and writes transforms back into the
//   scene, which already has a lock, so the render thread reads consistent data
//   with no extra synchronisation.
// * State is captured on start and restored on stop, so play is non-destructive.
// * Physics is deliberately simple (capsule-vs-ground + AABBs). A real solver
//   replaces it without changing this API.

#include "se3d/runtime.h"
#include "se3d/physics.h"

#define WIN32_LEAN_AND_MEAN
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <mmsystem.h>

#pragma comment(lib, "winmm.lib")

#include <atomic>
#include <cmath>
#include <thread>
#include <vector>

namespace {

constexpr float kFixedStep = 1.0f / 120.0f;
constexpr float kMaxFrameTime = 0.25f;   // clamp: never simulate a huge stall
constexpr float kPlayerRadius = 0.35f;
constexpr float kPlayerHeight = 1.7f;
constexpr float kMoveSpeed = 5.0f;       // m/s
constexpr float kJumpVelocity = 6.2f;
constexpr float kTerminalVelocity = -40.0f;

bool keyDown(const unsigned char* keys, int key) {
    return key >= 0 && key < 256 && keys[key] != 0;
}

}  // namespace

struct se3d_runtime {
    se3d_scene* scene = nullptr;

    std::atomic<bool> playing{false};
    std::atomic<bool> paused{false};
    std::atomic<bool> threadRunning{false};
    std::thread       thread;

    // --- player -----------------------------------------------------------
    std::atomic<int>  player{-1};
    std::atomic<bool> playerGrounded{false};
    float             velocityY = 0.0f;
    float             lastYaw = 0.0f;

    std::atomic<float> gravity{9.81f};

    // --- input (written by UI thread, read by sim thread) -----------------
    CRITICAL_SECTION inputLock{};
    unsigned char    keysDown[256]{};
    unsigned char    keysPressed[256]{};
    unsigned char    keysReleased[256]{};

    // --- state snapshot for restore ---------------------------------------
    struct SavedNode {
        se3d_transform transform;
        bool           active;
    };
    std::vector<SavedNode> saved;

    std::atomic<float> stepMs{0.0f};

    /// <summary>Physics solver, built on start when the scene has colliders.</summary>
    se3d_physics* physics = nullptr;
};

namespace {

struct RuntimeLock {
    explicit RuntimeLock(se3d_runtime* r) : rt(r) { EnterCriticalSection(&rt->inputLock); }
    ~RuntimeLock() { LeaveCriticalSection(&rt->inputLock); }
    se3d_runtime* rt;
};

// --- snapshot ---------------------------------------------------------------

void captureState(se3d_runtime* rt) {
    rt->saved.clear();
    const int count = se3d_scene_node_count(rt->scene);
    rt->saved.resize(static_cast<size_t>(count));

    for (int i = 0; i < count; ++i) {
        se3d_scene_get_transform(rt->scene, i, &rt->saved[i].transform);
        rt->saved[i].active = se3d_scene_node_active(rt->scene, i) != 0;
    }
}

void restoreState(se3d_runtime* rt) {
    for (size_t i = 0; i < rt->saved.size(); ++i) {
        const int index = static_cast<int>(i);
        se3d_scene_set_transform(rt->scene, index, &rt->saved[i].transform);
        se3d_scene_set_active(rt->scene, index, rt->saved[i].active ? 1 : 0);
    }
    rt->velocityY = 0.0f;
    rt->playerGrounded = false;
}

// --- helpers ----------------------------------------------------------------

float clampf(float v, float lo, float hi) {
    return v < lo ? lo : (v > hi ? hi : v);
}

// Ground height under the player at (x, z).
//
// Considers the y=0 plane and the top of every static box collider, so the
// player can stand on platforms. Returns 0 when nothing is underfoot.
float groundHeightAt(const std::vector<se3d_node_snapshot>& nodes, float x, float z) {
    float height = 0.0f;

    for (size_t i = 0; i < nodes.size(); ++i) {
        const auto& node = nodes[i];
        if (!node.active) {
            continue;
        }

        if (node.mesh == SE3D_MESH_PLANE) {
            if (node.transform.py > height) {
                height = node.transform.py;
            }
        }
    }

    // Platform tops: static box colliders the player can stand on.
    for (size_t i = 0; i < nodes.size(); ++i) {
        const auto& node = nodes[i];
        if (!node.active || node.collider.kind != SE3D_COLLIDER_BOX || !node.collider.isStatic) {
            continue;
        }

        const float halfX = node.collider.halfX * node.transform.sx;
        const float halfZ = node.collider.halfZ * node.transform.sz;

        if (std::fabs(x - node.transform.px) > halfX ||
            std::fabs(z - node.transform.pz) > halfZ) {
            continue;
        }

        const float top = node.transform.py + node.collider.halfY * node.transform.sy * 2.0f;
        if (top > height) {
            height = top;
        }
    }

    return height;
}

// True when moving to (x, z) would enter a static box from the side.
// The player is treated as a small circle. Used to stop walking through walls.
bool blockedAt(const std::vector<se3d_node_snapshot>& nodes, float x, float z,
               float feetY, float playerHeight, float radius) {
    for (size_t i = 0; i < nodes.size(); ++i) {
        const auto& node = nodes[i];
        if (!node.active || node.collider.kind != SE3D_COLLIDER_BOX || !node.collider.isStatic) {
            continue;
        }

        const float halfX = node.collider.halfX * node.transform.sx;
        const float halfZ = node.collider.halfZ * node.transform.sz;
        const float halfY = node.collider.halfY * node.transform.sy;
        const float top = node.transform.py + halfY * 2.0f;
        const float bottom = node.transform.py;

        // Standing on top of it is not a block.
        if (feetY >= top - 0.05f) {
            continue;
        }

        // Jumping over it is not a block either.
        if (bottom >= feetY + playerHeight) {
            continue;
        }

        if (std::fabs(x - node.transform.px) <= halfX + radius &&
            std::fabs(z - node.transform.pz) <= halfZ + radius) {
            return true;
        }
    }

    return false;
}

// --- simulation step --------------------------------------------------------

void simulate(se3d_runtime* rt, float dt) {
    const int count = se3d_scene_node_count(rt->scene);
    if (count <= 0) {
        return;
    }

    std::vector<se3d_node_snapshot> nodes(static_cast<size_t>(count));
    const int copied = se3d_scene_copy_nodes(rt->scene, nodes.data(), count);

    const int playerIndex = rt->player.load();
    if (playerIndex < 0 || playerIndex >= copied) {
        return;
    }

    se3d_transform transform{};
    se3d_scene_get_transform(rt->scene, playerIndex, &transform);

    // --- read input --------------------------------------------------------
    unsigned char pressed[256];
    unsigned char held[256];
    {
        RuntimeLock lock(rt);
        for (int i = 0; i < 256; ++i) {
            pressed[i] = rt->keysDown[i];
            held[i] = rt->keysDown[i];
        }

        // Edge states are consumed by exactly one simulation step.
        for (int i = 0; i < 256; ++i) {
            rt->keysPressed[i] = 0;
            rt->keysReleased[i] = 0;
        }
    }

    const float speed = kMoveSpeed * dt;
    const bool forward = keyDown(held, 'W');
    const bool back = keyDown(held, 'S');
    const bool left = keyDown(held, 'A');
    const bool right = keyDown(held, 'D');
    const bool jump = keyDown(pressed, VK_SPACE) || keyDown(held, VK_SPACE);

    // Movement is relative to the player's yaw so W is always "forward".
    const float yaw = transform.ry * 3.14159265f / 180.0f;
    const float sinYaw = std::sin(yaw);
    const float cosYaw = std::cos(yaw);

    float dx = 0.0f;
    float dz = 0.0f;

    if (forward) { dx += sinYaw; dz += cosYaw; }
    if (back)    { dx -= sinYaw; dz -= cosYaw; }
    if (right)   { dx += cosYaw; dz -= sinYaw; }
    if (left)    { dx -= cosYaw; dz += sinYaw; }

    const float length = std::sqrt(dx * dx + dz * dz);
    if (length > 0.0001f) {
        const float stepX = (dx / length) * speed;
        const float stepZ = (dz / length) * speed;

        // Move one axis at a time so sliding along a wall still works, and do
        // not enter a static box from the side.
        if (!blockedAt(nodes, transform.px + stepX, transform.pz,
                       transform.py, kPlayerHeight, kPlayerRadius)) {
            transform.px += stepX;
        }
        if (!blockedAt(nodes, transform.px, transform.pz + stepZ,
                       transform.py, kPlayerHeight, kPlayerRadius)) {
            transform.pz += stepZ;
        }
    }

    // --- vertical ----------------------------------------------------------
    const float ground = groundHeightAt(nodes, transform.px, transform.pz);
    const float feetY = transform.py;
    const bool grounded = feetY <= ground + 0.01f;

    // The physics solver owns bodies with colliders; the built-in controller
    // only drives nodes without one, so the two never fight.
    const bool physicsOwned =
        se3d_scene_collider_kind(rt->scene, playerIndex) != SE3D_COLLIDER_NONE;

    rt->playerGrounded = grounded;

    if (physicsOwned) {
        se3d_scene_set_transform(rt->scene, playerIndex, &transform);
        return;
    }

    if (grounded) {
        if (!rt->playerGrounded) {
            rt->velocityY = 0.0f;
        }
        if (jump) {
            rt->velocityY = kJumpVelocity;
        }
    }

    rt->velocityY -= rt->gravity.load() * dt;
    rt->velocityY = clampf(rt->velocityY, kTerminalVelocity, kJumpVelocity * 2.0f);

    transform.py += rt->velocityY * dt;

    if (transform.py < ground) {
        transform.py = ground;
        rt->velocityY = 0.0f;
    }

    (void)rt->lastYaw;

    se3d_scene_set_transform(rt->scene, playerIndex, &transform);
}

void runtimeThread(se3d_runtime* rt) {
    // Ask Windows for a 1 ms timer so the fixed step is not quantised to ~16 ms.
    timeBeginPeriod(1);

    ULONGLONG last = GetTickCount64();
    double accumulator = 0.0;

    while (rt->threadRunning.load(std::memory_order_relaxed)) {
        const ULONGLONG now = GetTickCount64();
        double frameTime = static_cast<double>(now - last) / 1000.0;
        last = now;

        if (frameTime > kMaxFrameTime) {
            frameTime = kMaxFrameTime;
        }

        if (rt->playing.load() && !rt->paused.load()) {
            accumulator += frameTime;

            const ULONGLONG start = GetTickCount64();
            int steps = 0;
            while (accumulator >= kFixedStep && steps < 8) {
                simulate(rt, kFixedStep);

                // Physics runs after the controller so collider bodies get the
                // final say on their transform.
                if (rt->physics != nullptr) {
                    se3d_physics_step(rt->physics, kFixedStep);
                }

                accumulator -= kFixedStep;
                ++steps;
            }

            const float ms = static_cast<float>(GetTickCount64() - start);
            // Exponential average so the HUD does not flicker.
            rt->stepMs.store(rt->stepMs.load() * 0.9f + ms * 0.1f);
        } else {
            accumulator = 0.0;
        }

        Sleep(1);
    }

    timeEndPeriod(1);
}

}  // namespace

extern "C" {

se3d_runtime* se3d_runtime_create(se3d_scene* scene) {
    if (scene == nullptr) {
        return nullptr;
    }

    auto* rt = new se3d_runtime();
    rt->scene = scene;
    InitializeCriticalSection(&rt->inputLock);

    rt->threadRunning = true;
    rt->thread = std::thread(runtimeThread, rt);

    return rt;
}

void se3d_runtime_destroy(se3d_runtime* rt) {
    if (rt == nullptr) {
        return;
    }

    rt->threadRunning = false;
    if (rt->thread.joinable()) {
        rt->thread.join();
    }

    if (rt->physics != nullptr) {
        se3d_physics_destroy(rt->physics);
        rt->physics = nullptr;
    }

    if (rt->playing.load()) {
        restoreState(rt);
        rt->playing = false;
    }

    DeleteCriticalSection(&rt->inputLock);
    delete rt;
}

void se3d_runtime_start(se3d_runtime* rt) {
    if (rt == nullptr || rt->playing.load()) {
        return;
    }

    captureState(rt);
    rt->velocityY = 0.0f;
    rt->playerGrounded = false;

    // Build the physics solver from the scene colliders, if any exist.
    if (rt->physics != nullptr) {
        se3d_physics_destroy(rt->physics);
        rt->physics = nullptr;
    }
    rt->physics = se3d_physics_create(rt->scene);
    if (rt->physics != nullptr) {
        se3d_physics_build(rt->physics);
    }

    rt->playing = true;
    rt->paused = false;
}

void se3d_runtime_stop(se3d_runtime* rt) {
    if (rt == nullptr || !rt->playing.load()) {
        return;
    }

    if (rt->physics != nullptr) {
        se3d_physics_destroy(rt->physics);
        rt->physics = nullptr;
    }

    restoreState(rt);
    rt->playing = false;
    rt->paused = false;
}

int se3d_runtime_is_playing(se3d_runtime* rt) {
    return rt != nullptr && rt->playing.load() ? 1 : 0;
}

void se3d_runtime_set_paused(se3d_runtime* rt, int paused) {
    if (rt != nullptr) {
        rt->paused = paused != 0;
    }
}

int se3d_runtime_is_paused(se3d_runtime* rt) {
    return rt != nullptr && rt->paused.load() ? 1 : 0;
}

void se3d_runtime_step(se3d_runtime* rt) {
    if (rt != nullptr && rt->playing.load()) {
        simulate(rt, kFixedStep);
        if (rt->physics != nullptr) {
            se3d_physics_step(rt->physics, kFixedStep);
        }
    }
}

void se3d_runtime_set_player(se3d_runtime* rt, int nodeIndex) {
    if (rt != nullptr) {
        rt->player = nodeIndex;
        rt->velocityY = 0.0f;
    }
}

int se3d_runtime_player(se3d_runtime* rt) {
    return rt != nullptr ? rt->player.load() : -1;
}

void se3d_runtime_set_gravity(se3d_runtime* rt, float gravity) {
    if (rt != nullptr) {
        rt->gravity = gravity;
    }
}

float se3d_runtime_gravity(se3d_runtime* rt) {
    return rt != nullptr ? rt->gravity.load() : 0.0f;
}

void se3d_runtime_key(se3d_runtime* rt, int key, int down) {
    if (rt == nullptr || key < 0 || key >= 256) {
        return;
    }

    RuntimeLock lock(rt);
    unsigned char* state = &rt->keysDown[key];

    if (down != 0) {
        if (*state == 0) {
            rt->keysPressed[key] = 1;
        }
        *state = 1;
    } else {
        if (*state != 0) {
            rt->keysReleased[key] = 1;
        }
        *state = 0;
    }
}

int se3d_runtime_key_down(se3d_runtime* rt, int key) {
    if (rt == nullptr || key < 0 || key >= 256) {
        return 0;
    }
    RuntimeLock lock(rt);
    return rt->keysDown[key] != 0 ? 1 : 0;
}

int se3d_runtime_key_pressed(se3d_runtime* rt, int key) {
    if (rt == nullptr || key < 0 || key >= 256) {
        return 0;
    }
    RuntimeLock lock(rt);
    return rt->keysPressed[key] != 0 ? 1 : 0;
}

int se3d_runtime_key_released(se3d_runtime* rt, int key) {
    if (rt == nullptr || key < 0 || key >= 256) {
        return 0;
    }
    RuntimeLock lock(rt);
    return rt->keysReleased[key] != 0 ? 1 : 0;
}

void se3d_runtime_clear_input(se3d_runtime* rt) {
    if (rt == nullptr) {
        return;
    }
    RuntimeLock lock(rt);
    for (int i = 0; i < 256; ++i) {
        rt->keysDown[i] = 0;
        rt->keysPressed[i] = 0;
        rt->keysReleased[i] = 0;
    }
}

int se3d_runtime_body_count(se3d_runtime* rt) {
    if (rt == nullptr || rt->scene == nullptr) {
        return 0;
    }

    // Bodies = nodes that carry a mesh, i.e. things the sim could collide with.
    const int count = se3d_scene_node_count(rt->scene);
    int bodies = 0;
    for (int i = 0; i < count; ++i) {
        if (se3d_scene_get_mesh(rt->scene, i) != SE3D_MESH_NONE) {
            ++bodies;
        }
    }
    return bodies;
}

float se3d_runtime_step_ms(se3d_runtime* rt) {
    return rt != nullptr ? rt->stepMs.load() : 0.0f;
}

int se3d_runtime_grounded(se3d_runtime* rt, int nodeIndex) {
    if (rt == nullptr || nodeIndex != rt->player.load()) {
        return 0;
    }
    return rt->playerGrounded.load() ? 1 : 0;
}

}  // extern "C"
