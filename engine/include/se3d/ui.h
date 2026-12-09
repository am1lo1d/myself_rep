#pragma once

// SE3D immediate-mode UI (M9).
//
// A small retained UI layer the renderer draws as a 2D overlay. Games and the
// editor both describe UI through this API; nothing here knows about a specific
// game, so it is reusable engine code.
//
// Design:
//   * every widget is a record in a flat list rebuilt each frame;
//   * positions are in screen pixels, origin at the top left;
//   * the renderer draws text with its built-in font, so there are no asset
//     dependencies;
//   * scripts reach it through the nc `ui.*` namespace.

#include "se3d.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct se3d_ui se3d_ui;

typedef enum se3d_ui_kind {
    SE3D_UI_LABEL = 0,
    SE3D_UI_PANEL = 1,
    SE3D_UI_BAR = 2      // progress / health bar
} se3d_ui_kind;

typedef struct se3d_ui_rect {
    float x, y, w, h;
} se3d_ui_rect;

typedef struct se3d_ui_color {
    float r, g, b, a;
} se3d_ui_color;

// One drawable UI element. Built by the game each frame.
typedef struct se3d_ui_item {
    int            kind;       // se3d_ui_kind
    se3d_ui_rect   rect;
    se3d_ui_color  color;      // text colour or fill colour
    float          value;      // 0..1 for bars
    float          scale;      // text scale, 1 = normal
    int            align;      // 0 left, 1 center, 2 right
    const char*    text;       // UTF-8, copied by the UI layer
} se3d_ui_item;


SE3D_API se3d_ui* se3d_ui_create(void);
SE3D_API void     se3d_ui_destroy(se3d_ui* ui);

// Clears the frame list. Call at the start of every frame, before adding items.
SE3D_API void se3d_ui_begin(se3d_ui* ui, int screenWidth, int screenHeight);

// Adds a widget. Text is copied, so the caller may reuse its buffer.
SE3D_API void se3d_ui_label(se3d_ui* ui, float x, float y, const char* text,
                            float scale, se3d_ui_color color, int align);

SE3D_API void se3d_ui_panel(se3d_ui* ui, se3d_ui_rect rect, se3d_ui_color color);

SE3D_API void se3d_ui_bar(se3d_ui* ui, se3d_ui_rect rect, float value,
                          se3d_ui_color fill, se3d_ui_color background);

// Renderer access: read the items built this frame.
SE3D_API int                  se3d_ui_count(se3d_ui* ui);
SE3D_API const se3d_ui_item*  se3d_ui_item_at(se3d_ui* ui, int index);
SE3D_API int                  se3d_ui_screen_width(se3d_ui* ui);
SE3D_API int                  se3d_ui_screen_height(se3d_ui* ui);

#ifdef __cplusplus
}  // extern "C"
#endif
