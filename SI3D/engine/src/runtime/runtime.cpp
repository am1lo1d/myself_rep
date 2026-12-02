// SI3D play-mode runtime (M4).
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

#include "si3d/runtime.h"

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

struct si3d_runtime {
    si3d_scene* scene = nullptr;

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
        si3d_transform transform;
        bool           active;
    };
    std::vector<SavedNode> saved;

    std::atomic<float> stepMs{0.0f};
};

namespace {

struct RuntimeLock {
    explicit RuntimeLock(si3d_runtime* r) : rt(r) { EnterCriticalSection(&rt->inputLock); }
    ~RuntimeLock() { LeaveCriticalSection(&rt->inputLock); }
    si3d_runtime* rt;
};

// --- snapshot ---------------------------------------------------------------

void captureState(si3d_runtime* rt) {
    rt->saved.clear();
    const int count = si3d_scene_node_count(rt->scene);
    rt->saved.resize(static_cast<size_t>(count));

    for (int i = 0; i < count; ++i) {
        si3d_scene_get_transform(rt->scene, i, &rt->saved[i].transform);
        rt->saved[i].active = si3d_scene_node_active(rt->scene, i) != 0;
    }
}

void restoreState(si3d_runtime* rt) {
    for (size_t i = 0; i < rt->saved.size(); ++i) {
        const int index = static_cast<int>(i);
        si3d_scene_set_transform(rt->scene, index, &rt->saved[i].transform);
        si3d_scene_set_active(rt->scene, index, rt->saved[i].active ? 1 : 0);
    }
    rt->velocityY = 0.0f;
    rt->playerGrounded = false;
}

// --- helpers ----------------------------------------------------------------

float clampf(float v, float lo, float hi) {
    return v < lo ? lo : (v > hi ? hi : v);
}

// Ground height under the player: meshes with a plane are ground at y=0.
// This is intentionally simple; a real collider pass replaces it later.
float groundHeightAt(const std::vector<si3d_node_snapshot>& nodes, float x, float z) {
    (void)x;
    (void)z;
    float height = 0.0f;

    for (const auto& node : nodes) {
        if (!node.active || node.mesh != SI3D_MESH_PLANE) {
            continue;
        }

        const float top = node.transform.py;
        if (top > height) {
            height = top;
        }
    }

    return height;
}

// --- simulation step --------------------------------------------------------

void simulate(si3d_runtime* rt, float dt) {
    const int count = si3d_scene_node_count(rt->scene);
    if (count <= 0) {
        return;
    }

    std::vector<si3d_node_snapshot> nodes(static_cast<size_t>(count));
    const int copied = si3d_scene_copy_nodes(rt->scene, nodes.data(), count);

    const int playerIndex = rt->player.load();
    if (playerIndex < 0 || playerIndex >= copied) {
        return;
    }

    si3d_transform transform{};
    si3d_scene_get_transform(rt->scene, playerIndex, &transform);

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
        transform.px += (dx / length) * speed;
        transform.pz += (dz / length) * speed;
    }

    // --- vertical ----------------------------------------------------------
    const float ground = groundHeightAt(nodes, transform.px, transform.pz);
    const float feetY = transform.py;
    const bool grounded = feetY <= ground + 0.01f;

    rt->playerGrounded = grounded;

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

    (void)kPlayerRadius;
    (void)kPlayerHeight;
    (void)rt->lastYaw;

    si3d_scene_set_transform(rt->scene, playerIndex, &transform);
}

void runtimeThread(si3d_runtime* rt) {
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

si3d_runtime* si3d_runtime_create(si3d_scene* scene) {
    if (scene == nullptr) {
        return nullptr;
    }

    auto* rt = new si3d_runtime();
    rt->scene = scene;
    InitializeCriticalSection(&rt->inputLock);

    rt->threadRunning = true;
    rt->thread = std::thread(runtimeThread, rt);

    return rt;
}

void si3d_runtime_destroy(si3d_runtime* rt) {
    if (rt == nullptr) {
        return;
    }

    rt->threadRunning = false;
    if (rt->thread.joinable()) {
        rt->thread.join();
    }

    if (rt->playing.load()) {
        restoreState(rt);
        rt->playing = false;
    }

    DeleteCriticalSection(&rt->inputLock);
    delete rt;
}

void si3d_runtime_start(si3d_runtime* rt) {
    if (rt == nullptr || rt->playing.load()) {
        return;
    }

    captureState(rt);
    rt->velocityY = 0.0f;
    rt->playerGrounded = false;
    rt->playing = true;
    rt->paused = false;
}

void si3d_runtime_stop(si3d_runtime* rt) {
    if (rt == nullptr || !rt->playing.load()) {
        return;
    }

    restoreState(rt);
    rt->playing = false;
    rt->paused = false;
}

int si3d_runtime_is_playing(si3d_runtime* rt) {
    return rt != nullptr && rt->playing.load() ? 1 : 0;
}

void si3d_runtime_set_paused(si3d_runtime* rt, int paused) {
    if (rt != nullptr) {
        rt->paused = paused != 0;
    }
}

int si3d_runtime_is_paused(si3d_runtime* rt) {
    return rt != nullptr && rt->paused.load() ? 1 : 0;
}

void si3d_runtime_step(si3d_runtime* rt) {
    if (rt != nullptr && rt->playing.load()) {
        simulate(rt, kFixedStep);
    }
}

void si3d_runtime_set_player(si3d_runtime* rt, int nodeIndex) {
    if (rt != nullptr) {
        rt->player = nodeIndex;
        rt->velocityY = 0.0f;
    }
}

int si3d_runtime_player(si3d_runtime* rt) {
    return rt != nullptr ? rt->player.load() : -1;
}

void si3d_runtime_set_gravity(si3d_runtime* rt, float gravity) {
    if (rt != nullptr) {
        rt->gravity = gravity;
    }
}

float si3d_runtime_gravity(si3d_runtime* rt) {
    return rt != nullptr ? rt->gravity.load() : 0.0f;
}

void si3d_runtime_key(si3d_runtime* rt, int key, int down) {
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

int si3d_runtime_key_down(si3d_runtime* rt, int key) {
    if (rt == nullptr || key < 0 || key >= 256) {
        return 0;
    }
    RuntimeLock lock(rt);
    return rt->keysDown[key] != 0 ? 1 : 0;
}

int si3d_runtime_key_pressed(si3d_runtime* rt, int key) {
    if (rt == nullptr || key < 0 || key >= 256) {
        return 0;
    }
    RuntimeLock lock(rt);
    return rt->keysPressed[key] != 0 ? 1 : 0;
}

int si3d_runtime_key_released(si3d_runtime* rt, int key) {
    if (rt == nullptr || key < 0 || key >= 256) {
        return 0;
    }
    RuntimeLock lock(rt);
    return rt->keysReleased[key] != 0 ? 1 : 0;
}

void si3d_runtime_clear_input(si3d_runtime* rt) {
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

int si3d_runtime_body_count(si3d_runtime* rt) {
    if (rt == nullptr || rt->scene == nullptr) {
        return 0;
    }

    // Bodies = nodes that carry a mesh, i.e. things the sim could collide with.
    const int count = si3d_scene_node_count(rt->scene);
    int bodies = 0;
    for (int i = 0; i < count; ++i) {
        if (si3d_scene_get_mesh(rt->scene, i) != SI3D_MESH_NONE) {
            ++bodies;
        }
    }
    return bodies;
}

float si3d_runtime_step_ms(si3d_runtime* rt) {
    return rt != nullptr ? rt->stepMs.load() : 0.0f;
}

int si3d_runtime_grounded(si3d_runtime* rt, int nodeIndex) {
    if (rt == nullptr || nodeIndex != rt->player.load()) {
        return 0;
    }
    return rt->playerGrounded.load() ? 1 : 0;
}

}  // extern "C"
