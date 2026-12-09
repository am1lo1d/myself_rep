"""UI layer smoke test: widget list is built and readable.

Run: python tools/test_ui.py
"""
import ctypes
import os

dll = ctypes.CDLL(os.path.join(os.path.dirname(__file__), "..", "bin", "se3d.dll"))


class Rect(ctypes.Structure):
    _fields_ = [("x", ctypes.c_float), ("y", ctypes.c_float),
                ("w", ctypes.c_float), ("h", ctypes.c_float)]


class Color(ctypes.Structure):
    _fields_ = [("r", ctypes.c_float), ("g", ctypes.c_float),
                ("b", ctypes.c_float), ("a", ctypes.c_float)]


class Item(ctypes.Structure):
    _fields_ = [
        ("kind", ctypes.c_int),
        ("rect", Rect),
        ("color", Color),
        ("value", ctypes.c_float),
        ("scale", ctypes.c_float),
        ("align", ctypes.c_int),
        ("text", ctypes.c_char_p),
    ]


dll.se3d_ui_create.restype = ctypes.c_void_p
dll.se3d_ui_destroy.argtypes = [ctypes.c_void_p]
dll.se3d_ui_begin.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_int]
dll.se3d_ui_label.argtypes = [ctypes.c_void_p, ctypes.c_float, ctypes.c_float,
                              ctypes.c_char_p, ctypes.c_float, Color, ctypes.c_int]
dll.se3d_ui_panel.argtypes = [ctypes.c_void_p, Rect, Color]
dll.se3d_ui_bar.argtypes = [ctypes.c_void_p, Rect, ctypes.c_float, Color, Color]
dll.se3d_ui_count.restype = ctypes.c_int
dll.se3d_ui_count.argtypes = [ctypes.c_void_p]
dll.se3d_ui_item_at.restype = ctypes.POINTER(Item)
dll.se3d_ui_item_at.argtypes = [ctypes.c_void_p, ctypes.c_int]
dll.se3d_ui_screen_width.restype = ctypes.c_int
dll.se3d_ui_screen_width.argtypes = [ctypes.c_void_p]
dll.se3d_ui_screen_height.restype = ctypes.c_int
dll.se3d_ui_screen_height.argtypes = [ctypes.c_void_p]

white = Color(1, 1, 1, 1)
dim = Color(0, 0, 0, 0.6)
green = Color(0.3, 0.9, 0.4, 1)

ui = dll.se3d_ui_create()
assert ui, "ui create failed"

dll.se3d_ui_begin(ui, 1280, 720)
assert dll.se3d_ui_screen_width(ui) == 1280
assert dll.se3d_ui_screen_height(ui) == 720

dll.se3d_ui_panel(ui, Rect(20, 20, 240, 80), dim)
dll.se3d_ui_label(ui, 32, 32, b"Score: 120", 2.0, white, 0)
dll.se3d_ui_bar(ui, Rect(32, 60, 200, 14), 0.65, green, dim)

count = dll.se3d_ui_count(ui)
print("items:", count)
# panel + label + bar background + bar
assert count == 4, f"expected 4 items, got {count}"

first = dll.se3d_ui_item_at(ui, 0).contents
assert first.kind == 1, "first item is a panel"
assert abs(first.rect.w - 240) < 0.01

label = dll.se3d_ui_item_at(ui, 1).contents
assert label.kind == 0, "second item is a label"
assert label.text == b"Score: 120", label.text
assert abs(label.scale - 2.0) < 0.01

bar = dll.se3d_ui_item_at(ui, 3).contents
assert bar.kind == 2, "bar item"
assert abs(bar.value - 0.65) < 0.01

# Beginning a frame clears the list.
dll.se3d_ui_begin(ui, 1280, 720)
assert dll.se3d_ui_count(ui) == 0, "begin must clear items"

# Long text is copied, not referenced.
text = ctypes.create_string_buffer(b"copied text")
dll.se3d_ui_label(ui, 0, 0, text, 1.0, white, 0)
ctypes.memset(text, ord("X"), 11)
kept = dll.se3d_ui_item_at(ui, 0).contents
assert kept.text == b"copied text", "text must be copied"

dll.se3d_ui_destroy(ui)
print("OK: UI builds widgets, copies text, resets each frame")
