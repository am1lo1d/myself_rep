"""Native scene round-trip smoke test (M2). Run: python tools/test_scene.py"""
import ctypes
import os
import tempfile

dll = ctypes.CDLL(os.path.join(os.path.dirname(__file__), "..", "bin", "si3d.dll"))


class Transform(ctypes.Structure):
    _fields_ = [
        ("px", ctypes.c_float), ("py", ctypes.c_float), ("pz", ctypes.c_float),
        ("rx", ctypes.c_float), ("ry", ctypes.c_float), ("rz", ctypes.c_float),
        ("sx", ctypes.c_float), ("sy", ctypes.c_float), ("sz", ctypes.c_float),
    ]


dll.si3d_scene_create.restype = ctypes.c_void_p
dll.si3d_scene_add_node.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_char_p, ctypes.c_int]
dll.si3d_scene_add_node.restype = ctypes.c_int
dll.si3d_scene_node_count.argtypes = [ctypes.c_void_p]
dll.si3d_scene_node_parent.argtypes = [ctypes.c_void_p, ctypes.c_int]
dll.si3d_scene_node_name.restype = ctypes.c_char_p
dll.si3d_scene_node_name.argtypes = [ctypes.c_void_p, ctypes.c_int]
dll.si3d_scene_set_transform.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.POINTER(Transform)]
dll.si3d_scene_get_transform.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.POINTER(Transform)]
dll.si3d_scene_save.argtypes = [ctypes.c_void_p, ctypes.c_char_p]
dll.si3d_scene_load.argtypes = [ctypes.c_void_p, ctypes.c_char_p]
dll.si3d_scene_error.restype = ctypes.c_char_p
dll.si3d_scene_destroy.argtypes = [ctypes.c_void_p]

scene = dll.si3d_scene_create()
assert scene, "create failed"

root = dll.si3d_scene_add_node(scene, -1, b"Root", 0)
child = dll.si3d_scene_add_node(scene, root, b"Child", 2)
assert root == 0 and child == 1, (root, child)

t = Transform(1, 2, 3, 10, 20, 30, 2, 2, 2)
assert dll.si3d_scene_save(scene, b"") != 0  # empty path must fail

tmp = os.path.join(tempfile.gettempdir(), "si3d_test.scene.json")

dll.si3d_scene_set_transform(scene, child, ctypes.byref(t))
assert dll.si3d_scene_save(scene, tmp.encode()) == 0, dll.si3d_scene_error()

print("---- saved scene ----")
print(open(tmp, encoding="utf-8").read())

# Reload into a fresh scene.
scene2 = dll.si3d_scene_create()
assert dll.si3d_scene_load(scene2, tmp.encode()) == 0, dll.si3d_scene_error()

count = dll.si3d_scene_node_count(scene2)
assert count == 2, count
assert dll.si3d_scene_node_parent(scene2, 1) == 0
assert dll.si3d_scene_node_name(scene2, 1) == b"Child"

out = Transform()
dll.si3d_scene_get_transform(scene2, 1, ctypes.byref(out))
assert (out.px, out.py, out.pz) == (1, 2, 3), out
assert (out.rx, out.ry, out.rz) == (10, 20, 30), out
assert (out.sx, out.sy, out.sz) == (2, 2, 2), out

dll.si3d_scene_destroy(scene)
dll.si3d_scene_destroy(scene2)
print("OK: scene save/load round-trip verified")
