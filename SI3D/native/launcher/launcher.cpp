// SE3D launcher / splash window (M0).
//
// Responsibilities:
//   * show a borderless animated splash ("SE3D / Super Easy 3D");
//   * run a short fake "engine boot" progress;
//   * launch the editor (SE3D.Editor.exe) and exit.
//
// Pure Win32 + GDI+. No external dependencies.

#define WIN32_LEAN_AND_MEAN
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <objidl.h>
#include <gdiplus.h>
#include <shellapi.h>

#include <cmath>
#include <cstdio>
#include <string>

#include "se3d/version.h"

#pragma comment(lib, "gdiplus.lib")
#pragma comment(lib, "shell32.lib")

using namespace Gdiplus;

namespace {

constexpr int   kWidth  = 720;
constexpr int   kHeight = 420;
constexpr float kPi     = 3.14159265358979323846f;
constexpr UINT_PTR kTimerId    = 1;
constexpr UINT     kFrameMs    = 16;
constexpr float    kSplashSecs = 2.4f;

// Palette (kept in sync with the editor theme).
const Color kBg          (255, 0x1B, 0x1D, 0x21);
const Color kBgDeep      (255, 0x15, 0x16, 0x19);
const Color kText        (255, 0xE6, 0xE8, 0xEB);
const Color kTextDim     (255, 0x8A, 0x90, 0x99);
const Color kAccent      (255, 0x4C, 0x9A, 0xFF);
const Color kAccentSoft  (255, 0x2B, 0x5A, 0x99);
const Color kTrack       (255, 0x2A, 0x2D, 0x34);
const Color kStroke      (255, 0x33, 0x37, 0x3F);

struct AppState {
    HWND    hwnd        = nullptr;
    ULONGLONG startMs   = 0;
    float   progress    = 0.0f;
    bool    launching   = false;
    std::wstring editorPath;
    std::wstring projectPath;
};

AppState g_app;

ULONG_PTR g_gdiplusToken = 0;

float clamp01(float v) { return v < 0.0f ? 0.0f : (v > 1.0f ? 1.0f : v); }
float smoothstep(float t) { t = clamp01(t); return t * t * (3.0f - 2.0f * t); }
float lerpf(float a, float b, float t) { return a + (b - a) * t; }

// --- math helpers for the rotating wireframe cube -------------------------

struct V3 { float x, y, z; };

V3 rotate(V3 v, float ax, float ay) {
    // Y
    float cy = std::cos(ay), sy = std::sin(ay);
    V3 r{v.x * cy + v.z * sy, v.y, -v.x * sy + v.z * cy};
    // X
    float cx = std::cos(ax), sx = std::sin(ax);
    return V3{r.x, r.y * cx - r.z * sx, r.y * sx + r.z * cx};
}

// --- drawing ---------------------------------------------------------------

void drawBackground(Graphics& g, const RectF& r) {
    LinearGradientBrush bg(PointF(r.X, r.Y), PointF(r.X, r.Y + r.Height),
                           kBgDeep, kBg);
    g.FillRectangle(&bg, r);

    // Subtle vignette ring around center.
    GraphicsPath glow;
    glow.AddEllipse(r.X + r.Width * 0.5f - 260.0f, r.Y + 60.0f, 520.0f, 300.0f);
    PathGradientBrush pg(&glow);
    pg.SetCenterColor(Color(38, 0x4C, 0x9A, 0xFF));
    Color surround[] = {Color(0, 0, 0, 0)};
    int count = 1;
    pg.SetSurroundColors(surround, &count);
    g.FillPath(&pg, &glow);
}

void drawCube(Graphics& g, const RectF& r, float rotation, float opacity) {
    const V3 verts[8] = {
        {-1, -1, -1}, {1, -1, -1}, {1, 1, -1}, {-1, 1, -1},
        {-1, -1, 1},  {1, -1, 1},  {1, 1, 1},  {-1, 1, 1},
    };
    const int edges[12][2] = {
        {0,1},{1,2},{2,3},{3,0},
        {4,5},{5,6},{6,7},{7,4},
        {0,4},{1,5},{2,6},{3,7},
    };

    const float cx = r.X + r.Width * 0.5f;
    const float cy = r.Y + 128.0f;
    const float scale = 62.0f;
    const float dist = 4.2f;

    PointF proj[8];
    float depth[8];
    for (int i = 0; i < 8; ++i) {
        V3 v = rotate(verts[i], rotation * 0.63f, rotation);
        float persp = dist / (dist + v.z * 0.55f);
        proj[i] = PointF(cx + v.x * scale * persp, cy + v.y * scale * persp);
        depth[i] = v.z;
    }

    Pen pen(Color(static_cast<BYTE>(150 * opacity), 0x4C, 0x9A, 0xFF), 1.6f);
    pen.SetLineJoin(LineJoinRound);
    for (int e = 0; e < 12; ++e) {
        const int a = edges[e][0];
        const int b = edges[e][1];
        // Fade the edges that are further away.
        float fade = 0.45f + 0.55f * (1.0f - clamp01((depth[a] + depth[b]) * 0.25f + 0.5f));
        pen.SetColor(Color(static_cast<BYTE>(150 * opacity * fade), 0x4C, 0x9A, 0xFF));
        g.DrawLine(&pen, proj[a], proj[b]);
    }
}

void drawTextBlock(Graphics& g, const RectF& r, float timeSec) {
    // "SE3D" wordmark, letter-spaced.
    FontFamily family(L"Segoe UI");
    Font title(&family, 54.0f, FontStyleBold, UnitPixel);
    Font sub(&family, 15.0f, FontStyleRegular, UnitPixel);
    Font tiny(&family, 11.5f, FontStyleRegular, UnitPixel);

    SolidBrush textBrush(kText);
    SolidBrush dimBrush(kTextDim);
    SolidBrush accentBrush(kAccent);

    // Measure the pieces so "SE3D" is optically centered with the accent "3".
    // Note: "SE" then "3" then "D", because the "3" is drawn in accent colour.
    const float pad = 1.5f;
    RectF seBox, threeBox, dBox;
    g.MeasureString(L"SE", -1, &title, PointF(0, 0), &seBox);
    g.MeasureString(L"3", -1, &title, PointF(0, 0), &threeBox);
    g.MeasureString(L"D", -1, &title, PointF(0, 0), &dBox);

    const float totalW = seBox.Width + threeBox.Width + dBox.Width - pad * 2.0f;
    const float startX = r.X + (r.Width - totalW) * 0.5f;
    const float baselineY = r.Y + 206.0f;

    StringFormat fmt;
    fmt.SetAlignment(StringAlignmentNear);
    fmt.SetLineAlignment(StringAlignmentNear);

    float cursor = startX;
    g.DrawString(L"SE", -1, &title, PointF(cursor, baselineY), &fmt, &textBrush);
    cursor += seBox.Width - pad;
    g.DrawString(L"3", -1, &title, PointF(cursor, baselineY), &fmt, &accentBrush);
    cursor += threeBox.Width - pad;
    g.DrawString(L"D", -1, &title, PointF(cursor, baselineY), &fmt, &textBrush);

    StringFormat centered;
    centered.SetAlignment(StringAlignmentCenter);

    RectF tagline(r.X, r.Y + 272.0f, r.Width, 24.0f);
    g.DrawString(L"super easy 3D", -1, &sub, tagline, &centered, &dimBrush);

    // Status line (right-bottom) and version (left-bottom).
    const wchar_t* status = g_app.progress < 0.35f ? L"loading engine..."
                          : g_app.progress < 0.75f ? L"preparing workspace..."
                                                    : L"starting editor...";
    RectF statusRect(r.X + 40.0f, r.Y + r.Height - 46.0f, 320.0f, 20.0f);
    StringFormat leftFmt;
    leftFmt.SetAlignment(StringAlignmentNear);
    g.DrawString(status, -1, &tiny, statusRect, &leftFmt, &dimBrush);

    wchar_t ver[64];
    swprintf_s(ver, L"%hs", SE3D_VERSION_STRING);
    RectF verRect(r.X + r.Width - 40.0f - 200.0f, r.Y + r.Height - 46.0f, 200.0f, 20.0f);
    StringFormat rightFmt;
    rightFmt.SetAlignment(StringAlignmentFar);
    g.DrawString(ver, -1, &tiny, verRect, &rightFmt, &dimBrush);

    (void)timeSec;
}

void drawProgress(Graphics& g, const RectF& r) {
    const float barW = r.Width - 80.0f;
    const float barH = 4.0f;
    const float x = r.X + 40.0f;
    const float y = r.Y + r.Height - 26.0f;

    SolidBrush track(kTrack);
    g.FillRectangle(&track, RectF(x, y, barW, barH));

    const float w = barW * smoothstep(g_app.progress);
    if (w > 0.5f) {
        LinearGradientBrush fill(PointF(x, y), PointF(x + w, y), kAccentSoft, kAccent);
        g.FillRectangle(&fill, RectF(x, y, w, barH));

        // Glowing head.
        SolidBrush glow(Color(90, 0x9C, 0xC8, 0xFF));
        g.FillEllipse(&glow, RectF(x + w - 3.0f, y - 2.0f, 8.0f, 8.0f));
    }
}

void paint(HWND hwnd) {
    PAINTSTRUCT ps;
    HDC hdc = BeginPaint(hwnd, &ps);

    RECT client;
    GetClientRect(hwnd, &client);
    const int cw = client.right - client.left;
    const int ch = client.bottom - client.top;

    // Double buffer.
    HDC mem = CreateCompatibleDC(hdc);
    HBITMAP bmp = CreateCompatibleBitmap(hdc, cw, ch);
    HGDIOBJ oldBmp = SelectObject(mem, bmp);

    {
        Graphics g(mem);
        g.SetSmoothingMode(SmoothingModeAntiAlias);
        g.SetTextRenderingHint(TextRenderingHintClearTypeGridFit);
        g.SetPixelOffsetMode(PixelOffsetModeHighQuality);

        RectF r(0.0f, 0.0f, static_cast<float>(cw), static_cast<float>(ch));
        drawBackground(g, r);

        const float t = static_cast<float>(GetTickCount64() - g_app.startMs) / 1000.0f;
        const float intro = smoothstep(t / 0.45f);

        drawCube(g, r, t * 0.9f, intro);
        drawTextBlock(g, r, t);
        drawProgress(g, r);

        // Border.
        Pen border(kStroke, 1.0f);
        g.DrawRectangle(&border, r.X + 0.5f, r.Y + 0.5f, r.Width - 1.0f, r.Height - 1.0f);
    }

    BitBlt(hdc, 0, 0, cw, ch, mem, 0, 0, SRCCOPY);
    SelectObject(mem, oldBmp);
    DeleteObject(bmp);
    DeleteDC(mem);
    EndPaint(hwnd, &ps);
}

// --- editor discovery / launch --------------------------------------------

std::wstring exeDirectory() {
    wchar_t path[MAX_PATH]{};
    GetModuleFileNameW(nullptr, path, MAX_PATH);
    std::wstring p(path);
    const size_t slash = p.find_last_of(L"\\/");
    return slash == std::wstring::npos ? L"." : p.substr(0, slash);
}

std::wstring findEditor() {
    const std::wstring base = exeDirectory();
    const wchar_t* candidates[] = {
        L"SE3D.Editor.exe",
        L"Editor\\SE3D.Editor.exe",
        L"..\\editor\\SE3D.Editor\\bin\\Debug\\net9.0-windows\\SE3D.Editor.exe",
        L"..\\editor\\SE3D.Editor\\bin\\Release\\net9.0-windows\\SE3D.Editor.exe",
        L"..\\SE3D.Editor.exe",
    };
    for (const wchar_t* rel : candidates) {
        std::wstring full = base + L"\\" + rel;
        if (GetFileAttributesW(full.c_str()) != INVALID_FILE_ATTRIBUTES) {
            wchar_t buf[MAX_PATH]{};
            if (GetFullPathNameW(full.c_str(), MAX_PATH, buf, nullptr)) {
                return std::wstring(buf);
            }
            return full;
        }
    }
    return {};
}

void launchEditor() {
    if (g_app.launching) {
        return;
    }
    g_app.launching = true;

    if (g_app.editorPath.empty()) {
        MessageBoxW(g_app.hwnd,
                    L"SE3D.Editor.exe was not found.\n\n"
                    L"Build the editor first:\n    .\\build.ps1\n\n"
                    L"or run .\\run.ps1 from the repository root.",
                    L"SE3D", MB_OK | MB_ICONWARNING);
        DestroyWindow(g_app.hwnd);
        return;
    }

    std::wstring cmd = L"\"" + g_app.editorPath + L"\"";
    if (!g_app.projectPath.empty()) {
        cmd += L" --project \"" + g_app.projectPath + L"\"";
    }

    STARTUPINFOW si{};
    si.cb = sizeof(si);
    PROCESS_INFORMATION pi{};
    std::wstring mutableCmd = cmd;

    BOOL ok = CreateProcessW(nullptr, mutableCmd.data(), nullptr, nullptr, FALSE,
                             0, nullptr, exeDirectory().c_str(), &si, &pi);
    if (ok) {
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        DestroyWindow(g_app.hwnd);
    } else {
        MessageBoxW(g_app.hwnd, L"Failed to start SE3D.Editor.exe.", L"SE3D",
                    MB_OK | MB_ICONERROR);
        DestroyWindow(g_app.hwnd);
    }
}

// --- window ----------------------------------------------------------------

LRESULT CALLBACK wndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam) {
    switch (msg) {
    case WM_CREATE:
        g_app.hwnd = hwnd;
        SetTimer(hwnd, kTimerId, kFrameMs, nullptr);
        return 0;

    case WM_TIMER: {
        const float t = static_cast<float>(GetTickCount64() - g_app.startMs) / 1000.0f;
        const float p = clamp01(t / kSplashSecs);
        // Ease the fake boot progress so it never sits still.
        g_app.progress = p * 0.92f + smoothstep(p) * 0.08f;
        InvalidateRect(hwnd, nullptr, FALSE);
        if (p >= 1.0f) {
            KillTimer(hwnd, kTimerId);
            launchEditor();
        }
        return 0;
    }

    case WM_PAINT:
        paint(hwnd);
        return 0;

    case WM_ERASEBKGND:
        return 1;

    case WM_LBUTTONDOWN:
        // Allow dragging the borderless window.
        ReleaseCapture();
        SendMessageW(hwnd, WM_NCLBUTTONDOWN, HTCAPTION, 0);
        return 0;

    case WM_KEYDOWN:
        if (wParam == VK_ESCAPE) {
            DestroyWindow(hwnd);
        } else if (wParam == VK_RETURN || wParam == VK_SPACE) {
            KillTimer(hwnd, kTimerId);
            launchEditor();
        }
        return 0;

    case WM_DESTROY:
        PostQuitMessage(0);
        return 0;
    }
    return DefWindowProcW(hwnd, msg, wParam, lParam);
}

}  // namespace

int WINAPI wWinMain(HINSTANCE hInstance, HINSTANCE, PWSTR, int nCmdShow) {
    // Parse "--project <path>" and pass it through to the editor.
    int argc = 0;
    LPWSTR* argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    if (argv != nullptr) {
        for (int i = 1; i + 1 < argc; ++i) {
            if (wcscmp(argv[i], L"--project") == 0) {
                g_app.projectPath = argv[i + 1];
            }
        }
        LocalFree(argv);
    }

    GdiplusStartupInput gdiInput;
    if (GdiplusStartup(&g_gdiplusToken, &gdiInput, nullptr) != Ok) {
        return 1;
    }

    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

    const wchar_t* className = L"SE3DSplashWindow";
    WNDCLASSEXW wc{};
    wc.cbSize        = sizeof(wc);
    wc.style         = CS_HREDRAW | CS_VREDRAW;
    wc.lpfnWndProc   = wndProc;
    wc.hInstance     = hInstance;
    wc.hCursor       = LoadCursor(nullptr, IDC_ARROW);
    wc.hbrBackground = nullptr;
    wc.lpszClassName = className;
    RegisterClassExW(&wc);

    // Center on the primary monitor.
    const int screenW = GetSystemMetrics(SM_CXSCREEN);
    const int screenH = GetSystemMetrics(SM_CYSCREEN);
    const int x = (screenW - kWidth) / 2;
    const int y = (screenH - kHeight) / 2;

    g_app.editorPath = findEditor();
    g_app.startMs = GetTickCount64();

    HWND hwnd = CreateWindowExW(
        0, className, L"SE3D", WS_POPUP,
        x, y, kWidth, kHeight, nullptr, nullptr, hInstance, nullptr);
    if (hwnd == nullptr) {
        GdiplusShutdown(g_gdiplusToken);
        return 1;
    }

    // Rounded corners (Win11 would do it by default for frames, but we are borderless).
    const int radius = 14;
    HRGN region = CreateRoundRectRgn(0, 0, kWidth + 1, kHeight + 1, radius, radius);
    SetWindowRgn(hwnd, region, FALSE);

    ShowWindow(hwnd, nCmdShow);
    UpdateWindow(hwnd);

    MSG msg{};
    while (GetMessageW(&msg, nullptr, 0, 0) > 0) {
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }

    GdiplusShutdown(g_gdiplusToken);
    return static_cast<int>(msg.wParam);
}
