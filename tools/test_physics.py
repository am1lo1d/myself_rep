"""Physics smoke test: a cube falls, lands and settles.

Run: python tools/test_physics.py
"""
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


class Collider(ctypes.Structure):
    _fields_ = [
        ("kind", ctypes.c_int),
        ("halfX", ctypes.c_float), ("halfY", ctypes.c_float), ("halfZ", ctypes.c_float),
        ("isStatic", ctypes.c_int),
        ("mass", ctypes.c_float),
    ]


dll.se3d_scene_create.restype = ctypes.c_void_p
dll.se3d_scene_destroy.argtypes = [ctypes.c_void_p]
dll.se3d_scene_add_node.restype = ctypes.c_int
dll.se3d_scene_add_node.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_char_p, ctypes.c_int]
dll.se3d_scene_set_transform.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.POINTER(Transform)]
dll.se3d_scene_get_transform.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.POINTER(Transform)]
dll.se3d_scene_set_collider.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.POINTER(Collider)]
dll.se3d_scene_set_mesh.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_int]

dll.se3d_physics_create.restype = ctypes.c_void_p
dll.se3d_physics_create.argtypes = [ctypes.c_void_p]
dll.se3d_physics_destroy.argtypes = [ctypes.c_void_p]
dll.se3d_physics_build.argtypes = [ctypes.c_void_p]
dll.se3d_physics_step.argtypes = [ctypes.c_void_p, ctypes.c_float]
dll.se3d_physics_body_count.restype = ctypes.c_int
dll.se3d_physics_body_count.argtypes = [ctypes.c_void_p]
dll.se3d_physics_contact_count.restype = ctypes.c_int
dll.se3d_physics_contact_count.argtypes = [ctypes.c_void_p]

scene = dll.se3d_scene_create()
assert scene

# Static ground slab.
ground = dll.se3d_scene_add_node(scene, -1, b"Ground", 0)
dll.se3d_scene_set_mesh(scene, ground, 3)
ground_t = Transform(0, -0.5, 0, 0, 0, 0, 1, 1, 1)
dll.se3d_scene_set_transform(scene, ground, ctypes.byref(ground_t))
ground_c = Collider(1, 20.0, 0.5, 20.0, 1, 0.0)
dll.se3d_scene_set_collider(scene, ground, ctypes.byref(ground_c))

# Dynamic cube starting in the air.
cube = dll.se3d_scene_add_node(scene, -1, b"Cube", 0)
dll.se3d_scene_set_mesh(scene, cube, 1)
cube_t = Transform(0, 5, 0, 0, 0, 0, 1, 1, 1)
dll.se3d_scene_set_transform(scene, cube, ctypes.byref(cube_t))
cube_c = Collider(1, 0.5, 0.5, 0.5, 0, 1.0)
dll.se3d_scene_set_collider(scene, cube, ctypes.byref(cube_c))

physics = dll.se3d_physics_create(scene)
assert physics, "physics create failed"
print("bodies:", dll.se3d_physics_body_count(physics))

start = Transform()
dll.se3d_scene_get_transform(scene, cube, ctypes.byref(start))
print(f"start y = {start.py:.2f}")
assert start.py > 4.0

# Two seconds of fixed steps, matching the runtime rate.
for _ in range(240):
    dll.se3d_physics_step(physics, 1.0 / 120.0)

end = Transform()
dll.se3d_scene_get_transform(scene, cube, ctypes.byref(end))
print(f"end y = {end.py:.3f}")
print(f"contacts = {dll.se3d_physics_contact_count(physics)}")

assert end.py < start.py, "cube should fall"
assert end.py < 1.0, f"cube should land on the ground, y={end.py}"
assert end.py > -0.01, "cube should not sink through the ground"

# The ground slab must not move.
g = Transform()
dll.se3d_scene_get_transform(scene, ground, ctypes.byref(g))
assert abs(g.py + 0.5) < 0.001, "static body moved"

# Resting body should stay put.
rest = end.py
for _ in range(120):
    dll.se3d_physics_step(physics, 1.0 / 120.0)
after = Transform()
dll.se3d_scene_get_transform(scene, cube, ctypes.byref(after))
print(f"after settling y = {after.py:.3f}")
assert abs(after.py - rest) < 0.05, "cube should stay settled"

dll.se3d_physics_destroy(physics)
dll.se3d_scene_destroy(scene)
print("OK: physics falls, lands, settles and keeps static bodies still")
