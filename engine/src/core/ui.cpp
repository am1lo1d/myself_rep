// SE3D immediate-mode UI store (M9).
//
// Pure data: widgets are pushed each frame and read by the renderer. Keeping it
// free of OpenGL means the UI can be drawn by any backend, including tests.

#include "se3d/ui.h"

#include <string>
#include <vector>

#define WIN32_LEAN_AND_MEAN
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>

struct se3d_ui {
    std::vector<se3d_ui_item> items;
    std::vector<std::string>  texts;   // owns the strings pointed to by items

    int width = 0;
    int height = 0;

    CRITICAL_SECTION lock{};
    bool             lockReady = false;
};

namespace {

struct UiLock {
    explicit UiLock(se3d_ui* ui) : ui(ui) { EnterCriticalSection(&ui->lock); }
    ~UiLock() { LeaveCriticalSection(&ui->lock); }
    se3d_ui* ui;
};

}  // namespace

extern "C" {

se3d_ui* se3d_ui_create(void) {
    auto* ui = new se3d_ui();
    InitializeCriticalSection(&ui->lock);
    ui->lockReady = true;
    return ui;
}

void se3d_ui_destroy(se3d_ui* ui) {
    if (ui == nullptr) {
        return;
    }
    if (ui->lockReady) {
        DeleteCriticalSection(&ui->lock);
    }
    delete ui;
}

void se3d_ui_begin(se3d_ui* ui, int screenWidth, int screenHeight) {
    if (ui == nullptr) {
        return;
    }

    UiLock lock(ui);
    ui->items.clear();
    ui->texts.clear();
    ui->width = screenWidth > 0 ? screenWidth : 0;
    ui->height = screenHeight > 0 ? screenHeight : 0;
}

void se3d_ui_label(se3d_ui* ui, float x, float y, const char* text,
                   float scale, se3d_ui_color color, int align) {
    if (ui == nullptr) {
        return;
    }

    UiLock lock(ui);

    se3d_ui_item item{};
    item.kind = SE3D_UI_LABEL;
    item.rect.x = x;
    item.rect.y = y;
    item.rect.w = 0.0f;
    item.rect.h = 0.0f;
    item.color = color;
    item.scale = scale <= 0.0f ? 1.0f : scale;
    item.align = align;

    ui->texts.emplace_back(text != nullptr ? text : "");
    item.text = ui->texts.back().c_str();
    ui->items.push_back(item);
}

void se3d_ui_panel(se3d_ui* ui, se3d_ui_rect rect, se3d_ui_color color) {
    if (ui == nullptr) {
        return;
    }

    UiLock lock(ui);

    se3d_ui_item item{};
    item.kind = SE3D_UI_PANEL;
    item.rect = rect;
    item.color = color;
    item.scale = 1.0f;
    ui->items.push_back(item);
}

void se3d_ui_bar(se3d_ui* ui, se3d_ui_rect rect, float value,
                 se3d_ui_color fill, se3d_ui_color background) {
    if (ui == nullptr) {
        return;
    }

    UiLock lock(ui);

    se3d_ui_item item{};
    item.kind = SE3D_UI_BAR;
    item.rect = rect;
    item.value = value < 0.0f ? 0.0f : (value > 1.0f ? 1.0f : value);
    item.color = fill;
    item.scale = 1.0f;

    // The background is stored as a second panel placed before the bar so the
    // renderer draws it underneath without a special case.
    se3d_ui_item back{};
    back.kind = SE3D_UI_PANEL;
    back.rect = rect;
    back.color = background;
    back.scale = 1.0f;

    ui->items.push_back(back);
    ui->items.push_back(item);
}

int se3d_ui_count(se3d_ui* ui) {
    if (ui == nullptr) {
        return 0;
    }
    UiLock lock(ui);
    return static_cast<int>(ui->items.size());
}

const se3d_ui_item* se3d_ui_item_at(se3d_ui* ui, int index) {
    if (ui == nullptr) {
        return nullptr;
    }
    UiLock lock(ui);
    if (index < 0 || index >= static_cast<int>(ui->items.size())) {
        return nullptr;
    }
    return &ui->items[static_cast<size_t>(index)];
}

int se3d_ui_screen_width(se3d_ui* ui) {
    return ui != nullptr ? ui->width : 0;
}

int se3d_ui_screen_height(se3d_ui* ui) {
    return ui != nullptr ? ui->height : 0;
}

}  // extern "C"
