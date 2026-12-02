"""Play-mode runtime smoke test. Run: python tools/test_runtime.py"""
import ctypes
import os
import time

dll = ctypes.CDLL(os.path.join(os.path.dirname(__file__), "..", "bin", "se3d.dll"))


class Transform(ctypes.Structure):
    _fields_ = [
        ("px", ctypes.c_float), ("py", ctypes.c_float), ("pz", ctypes.c_float),
        ("rx", ctypes.c_float), ("ry", ctypes.c_float), ("rz", ctypes.c_float),
        ("sx", ctypes.c_float), ("sy", ctypes.c_float), ("sz", ctypes.c_float),
    ]


dll.se3d_scene_create.restype = ctypes.c_void_p
dll.se3d_scene_destroy.argtypes = [ctypes.c_void_p]
dll.se3d_scene_add_node.restype = ctypes.c_int
dll.se3d_scene_add_node.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_char_p, ctypes.c_int]
dll.se3d_scene_set_transform.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.POINTER(Transform)]
dll.se3d_scene_get_transform.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.POINTER(Transform)]
dll.se3d_scene_set_mesh.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_int]
dll.se3d_runtime_create.restype = ctypes.c_void_p
dll.se3d_runtime_create.argtypes = [ctypes.c_void_p]
dll.se3d_runtime_start.argtypes = [ctypes.c_void_p]
dll.se3d_runtime_stop.argtypes = [ctypes.c_void_p]
dll.se3d_runtime_destroy.argtypes = [ctypes.c_void_p]
dll.se3d_runtime_set_player.argtypes = [ctypes.c_void_p, ctypes.c_int]
dll.se3d_runtime_key.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_int]
dll.se3d_runtime_is_playing.restype = ctypes.c_int
dll.se3d_runtime_is_playing.argtypes = [ctypes.c_void_p]
dll.se3d_runtime_grounded.restype = ctypes.c_int
dll.se3d_runtime_grounded.argtypes = [ctypes.c_void_p, ctypes.c_int]

scene = dll.se3d_scene_create()
assert scene

ground = dll.se3d_scene_add_node(scene, -1, b"Ground", 0)
dll.se3d_scene_set_mesh(scene, ground, 3)  # plane

player = dll.se3d_scene_add_node(scene, -1, b"Player", 0)
dll.se3d_scene_set_mesh(scene, player, 1)  # cube

start = Transform(0, 5, 0, 0, 0, 0, 1, 1, 1)  # start in the air
dll.se3d_scene_set_transform(scene, player, ctypes.byref(start))

rt = dll.se3d_runtime_create(scene)
assert rt, "runtime create failed"
print("runtime created")

dll.se3d_runtime_set_player(rt, player)

# Let the runtime thread come up.
time.sleep(0.1)

dll.se3d_runtime_start(rt)
print("playing:", dll.se3d_runtime_is_playing(rt))

# Fall for a bit.
time.sleep(0.6)
now = Transform()
dll.se3d_scene_get_transform(scene, player, ctypes.byref(now))
print(f"after fall: y={now.py:.3f} grounded={dll.se3d_runtime_grounded(rt, player)}")
assert now.py < 5.0, "player should have fallen"

# Let it land.
time.sleep(2.0)
dll.se3d_scene_get_transform(scene, player, ctypes.byref(now))
print(f"after landing: y={now.py:.3f} grounded={dll.se3d_runtime_grounded(rt, player)}")
assert abs(now.py) < 0.05, f"player should rest on the ground, got {now.py}"

# Walk forward with W.
dll.se3d_runtime_key(rt, ord('W'), 1)
time.sleep(0.5)
dll.se3d_runtime_key(rt, ord('W'), 0)
moved = Transform()
dll.se3d_scene_get_transform(scene, player, ctypes.byref(moved))
print(f"after walking: x={moved.px:.3f} z={moved.pz:.3f}")
assert abs(moved.pz) > 0.1, "W should move the player forward"

# Stop restores the original transform.
dll.se3d_runtime_stop(rt)
restored = Transform()
dll.se3d_scene_get_transform(scene, player, ctypes.byref(restored))
print(f"after stop: y={restored.py:.3f}")
assert abs(restored.py - 5.0) < 0.001, "stop must restore the pre-play state"

dll.se3d_runtime_destroy(rt)
dll.se3d_scene_destroy(scene)
print("OK: play runtime verified (gravity, landing, walking, restore)")
