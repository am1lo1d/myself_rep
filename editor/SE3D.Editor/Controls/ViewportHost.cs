using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using SE3D.Editor.Services;

namespace SE3D.Editor.Controls;

/// <summary>
/// Native OpenGL viewport hosted inside WPF (M1).
/// Owns a Win32 child window and lets the C++ renderer draw into it on its own
/// thread. Falls back to <see cref="ViewportSurface"/> (managed placeholder) if
/// the native renderer cannot start, so the editor never shows an empty hole.
/// </summary>
public sealed class ViewportHost : HwndHost
{
    private const string Dll = "se3d";

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_viewport_create(IntPtr hwnd, int width, int height);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_viewport_destroy(IntPtr viewport);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_viewport_resize(IntPtr viewport, int width, int height);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_viewport_orbit(IntPtr viewport, float dx, float dy);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_viewport_zoom(IntPtr viewport, float delta);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_viewport_reset_camera(IntPtr viewport);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_viewport_set_scene(IntPtr viewport, IntPtr scene);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_viewport_is_ready(IntPtr viewport);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern float se3d_viewport_fps(IntPtr viewport);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_viewport_error();

    private const int WS_CHILD = 0x40000000;
    private const int WS_VISIBLE = 0x10000000;
    private const int WS_CLIPCHILDREN = 0x02000000;
    private const int WS_CLIPSIBLINGS = 0x04000000;
    private const int CS_OWNDC = 0x0020;

    private IntPtr _hwnd;
    private IntPtr _viewport;
    private bool _nativeOk;
    private bool _orbiting;
    private Point _lastMouse;

    /// <summary>
    /// Serialises calls into the native viewport against its destruction.
    /// WPF can deliver size/input messages while teardown runs on another path,
    /// so every native call goes through this lock.
    /// </summary>
    private readonly object _viewportLock = new();

    /// <summary>Raised when the native renderer could not be created.</summary>
    public event Action<string>? NativeFailed;

    public bool IsNativeRunning => _nativeOk;

    /// <summary>Native viewport handle, for UI and follow bindings.</summary>
    public IntPtr ViewportHandle => _viewport;

    /// <summary>Frame rate reported by the native renderer, or 0 when unavailable.</summary>
    public double NativeFps
        => _viewport != IntPtr.Zero ? se3d_viewport_fps(_viewport) : 0.0;

    protected override HandleRef BuildWindowCore(HandleRef hwndParent)
    {
        _hwnd = CreateChildWindow(hwndParent.Handle);

        if (_hwnd == IntPtr.Zero)
        {
            NativeFailed?.Invoke("CreateWindowEx failed");
            return new HandleRef(this, IntPtr.Zero);
        }

        try
        {
            _viewport = se3d_viewport_create(_hwnd, 16, 16);
            if (_viewport == IntPtr.Zero)
            {
                var msg = Marshal.PtrToStringAnsi(se3d_viewport_error()) ?? "unknown error";
                NativeFailed?.Invoke(msg);
            }
            else if (se3d_viewport_is_ready(_viewport) == 0)
            {
                NativeFailed?.Invoke("renderer did not become ready");
                se3d_viewport_destroy(_viewport);
                _viewport = IntPtr.Zero;
            }
            else
            {
                _nativeOk = true;
            }
        }
        catch (Exception ex)
        {
            NativeFailed?.Invoke(ex.Message);
            _viewport = IntPtr.Zero;
        }

        return new HandleRef(this, _hwnd);
    }

    protected override void DestroyWindowCore(HandleRef hwnd)
    {
        // Clear the handle under the lock first so no size/input callback can
        // reach the native object after it is freed.
        IntPtr viewport;
        lock (_viewportLock)
        {
            viewport = _viewport;
            _viewport = IntPtr.Zero;
            _nativeOk = false;
        }

        if (viewport != IntPtr.Zero)
        {
            se3d_viewport_destroy(viewport);
        }

        if (hwnd.Handle != IntPtr.Zero)
        {
            DestroyWindow(hwnd.Handle);
        }
    }

    protected override void OnWindowPositionChanged(Rect rcBoundingBox)
    {
        base.OnWindowPositionChanged(rcBoundingBox);

        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        // HwndHost does the positioning; we only forward the logical size so the
        // renderer's projection matches the actual surface.
        var dpi = VisualTreeHelper.GetDpi(this);
        var w = (int)Math.Max(1, rcBoundingBox.Width * dpi.DpiScaleX);
        var h = (int)Math.Max(1, rcBoundingBox.Height * dpi.DpiScaleY);

        // Guard: WPF may call this during teardown, after the native viewport has
        // been destroyed. Calling into a freed handle crashes the CLR.
        lock (_viewportLock)
        {
            if (_viewport != IntPtr.Zero && _nativeOk)
            {
                se3d_viewport_resize(_viewport, w, h);
            }
        }
    }

    // --- input ------------------------------------------------------------

    protected override IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_MOUSEMOVE = 0x0200;
        const int WM_LBUTTONDOWN = 0x0201;
        const int WM_LBUTTONUP = 0x0202;
        const int WM_MBUTTONDOWN = 0x0207;
        const int WM_MBUTTONUP = 0x0208;
        const int WM_MOUSEWHEEL = 0x020A;

        switch (msg)
        {
            case WM_LBUTTONDOWN:
            case WM_MBUTTONDOWN:
                if (msg == WM_MBUTTONDOWN || (GetKeyState(0x12) & 0x8000) != 0) // Alt
                {
                    _orbiting = true;
                    _lastMouse = GetPoint(lParam);
                    SetCapture(_hwnd);
                    handled = true;
                }
                break;

            case WM_LBUTTONUP:
            case WM_MBUTTONUP:
                if (_orbiting)
                {
                    _orbiting = false;
                    ReleaseCapture();
                    handled = true;
                }
                break;

            case WM_MOUSEMOVE:
                lock (_viewportLock)
                {
                    if (_orbiting && _viewport != IntPtr.Zero && _nativeOk)
                    {
                        var p = GetPoint(lParam);
                        var dx = (float)(p.X - _lastMouse.X);
                        var dy = (float)(p.Y - _lastMouse.Y);
                        _lastMouse = p;
                        se3d_viewport_orbit(_viewport, dx, dy);
                        handled = true;
                    }
                }
                break;

            case WM_MOUSEWHEEL:
                lock (_viewportLock)
                {
                    if (_viewport != IntPtr.Zero && _nativeOk)
                    {
                        var delta = (short)((long)wParam >> 16);
                        se3d_viewport_zoom(_viewport, delta);
                        handled = true;
                    }
                }
                break;
        }

        return IntPtr.Zero;
    }

    public void ResetCamera()
    {
        if (_viewport != IntPtr.Zero)
        {
            se3d_viewport_reset_camera(_viewport);
        }
    }

    /// <summary>
    /// Binds the viewport to the native scene graph. The renderer snapshots the
    /// nodes every frame, so later edits show up without extra calls.
    /// </summary>
    public void BindScene(IntPtr scene)
    {
        if (_viewport != IntPtr.Zero && scene != IntPtr.Zero)
        {
            se3d_viewport_set_scene(_viewport, scene);
        }
    }

    private static Point GetPoint(IntPtr lParam)
    {
        var value = lParam.ToInt64();
        return new Point((short)(value & 0xFFFF), (short)((value >> 16) & 0xFFFF));
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(
        int exStyle, string className, string windowName, int style,
        int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr SetCapture(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int key);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassW(ref WNDCLASS wc);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DefWindowProcW(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASS
    {
        public int style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
    }

    private static readonly object ClassLock = new();
    private static bool _classRegistered;

    // The delegate behind the window class must stay alive for the whole
    // process. Without this field the GC collects it and WndProc becomes a
    // dangling pointer, which crashes the CLR on the next window message.
    private static readonly WndProcDelegate StaticWndProcDelegate = StaticWndProc;
    private static readonly IntPtr WndProcPtr =
        Marshal.GetFunctionPointerForDelegate(StaticWndProcDelegate);

    private delegate IntPtr WndProcDelegate(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    private static IntPtr StaticWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam)
    {
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    private static IntPtr CreateChildWindow(IntPtr parent)
    {
        const string className = "SE3DViewportHostClass";

        lock (ClassLock)
        {
            if (!_classRegistered)
            {
                var wc = new WNDCLASS
                {
                    style = CS_OWNDC,
                    lpfnWndProc = WndProcPtr,
                    lpszClassName = className,
                };

                // Remove the class first in case a previous session left it behind.
                UnregisterClassW(className, IntPtr.Zero);
                RegisterClassW(ref wc);
                _classRegistered = true;
            }
        }

        return CreateWindowExW(
            0,
            className,
            "SE3D Viewport",
            WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN | WS_CLIPSIBLINGS,
            0, 0, 16, 16,
            parent, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool UnregisterClassW(string className, IntPtr instance);
}
