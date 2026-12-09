using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using SE3D.ScriptHost;

namespace SE3D.Player;

/// <summary>
/// Standalone game player.
///
/// Loads a scene, compiles the attached nc scripts and runs them against the
/// native world. This is the runtime half of the editor's Play mode, without
/// any editor UI.
/// </summary>
public sealed class GameWindow : Window
{
    private const string Dll = "se3d";

    [StructLayout(LayoutKind.Sequential)]
    private struct Transform
    {
        public float Px, Py, Pz;
        public float Rx, Ry, Rz;
        public float Sx, Sy, Sz;
    }

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_scene_create();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_destroy(IntPtr scene);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_load(IntPtr scene, IntPtr path);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_scene_error();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_node_count(IntPtr scene);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_scene_node_name(IntPtr scene, int index);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_scene_get_script(IntPtr scene, int index);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_get_transform(IntPtr scene, int index, out Transform t);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_set_transform(IntPtr scene, int index, ref Transform t);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_set_active(IntPtr scene, int index, int active);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_node_active(IntPtr scene, int index);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_scene_get_tags(IntPtr scene, int index);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_has_tag(IntPtr scene, int index, IntPtr tag);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_duplicate_node(IntPtr scene, int index, IntPtr name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_viewport_create(IntPtr hwnd, int width, int height);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_viewport_destroy(IntPtr viewport);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_viewport_resize(IntPtr viewport, int width, int height);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_viewport_set_scene(IntPtr viewport, IntPtr scene);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern float se3d_viewport_fps(IntPtr viewport);

    // --- UI layer ---------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct UiRect
    {
        public float X, Y, W, H;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UiColorNative
    {
        public float R, G, B, A;
    }

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_ui_create();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_ui_destroy(IntPtr ui);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_ui_begin(IntPtr ui, int width, int height);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_ui_label(IntPtr ui, float x, float y, IntPtr text,
        float scale, UiColorNative color, int align);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_ui_panel(IntPtr ui, UiRect rect, UiColorNative color);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_ui_bar(IntPtr ui, UiRect rect, float value,
        UiColorNative fill, UiColorNative background);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_viewport_set_ui(IntPtr viewport, IntPtr ui);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_viewport_follow(IntPtr viewport, IntPtr scene,
        int nodeIndex, float distance, float height);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_viewport_size(IntPtr viewport, out int width, out int height);

    private IntPtr _scene = IntPtr.Zero;
    private IntPtr _viewport = IntPtr.Zero;
    private IntPtr _ui = IntPtr.Zero;
    private GameWorld? _world;

    private ScriptRunner? _runner;
    private readonly ScriptCompiler _compiler = new();

    private System.Windows.Threading.DispatcherTimer? _timer;
    private long _lastTick = Environment.TickCount64;
    private float _fps;

    public GameWindow(string scenePath)
    {
        Title = "SE3D Game";
        Width = 1280;
        Height = 720;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = System.Windows.Media.Brushes.Black;

        // The engine viewport covers the whole client area, so remove the frame
        // and caption: otherwise the GL surface and the UI are offset from what
        // the user sees. Esc closes the game.
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResizeWithGrip;

        Loaded += (_, _) => Start(scenePath);
        Closed += (_, _) => Shutdown();

        if (Environment.GetEnvironmentVariable("SE3D_GAME_LOG") == "1")
        {
            Console.WriteLine($"SE3D player starting: {scenePath}");
        }
    }

    private void Start(string scenePath)
    {

        _scene = se3d_scene_create();
        if (_scene == IntPtr.Zero)
        {
            MessageBox.Show("Cannot create the scene.", "SE3D Game");
            return;
        }

        var pathPtr = Marshal.StringToHGlobalAnsi(scenePath);
        try
        {
            if (se3d_scene_load(_scene, pathPtr) != 0)
            {
                var error = Marshal.PtrToStringAnsi(se3d_scene_error()) ?? "unknown";
                MessageBox.Show($"Cannot load scene:\n{scenePath}\n\n{error}", "SE3D Game");
                return;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(pathPtr);
        }

        // Attach the renderer.
        var hwnd = new WindowInteropHelper(this).Handle;
        _viewport = se3d_viewport_create(hwnd, (int)Width, (int)Height);
        if (_viewport != IntPtr.Zero)
        {
            se3d_viewport_set_scene(_viewport, _scene);

            // UI overlay owned by the engine.
            _ui = se3d_ui_create();
            if (_ui != IntPtr.Zero)
            {
                se3d_viewport_set_ui(_viewport, _ui);
            }

            // Third person follow on the player node.
            var player = FindNodeIndex("Player");
            if (player >= 0)
            {
                se3d_viewport_follow(_viewport, _scene, player, 14f, 2f);
            }
        }

        // Start scripts.
        _world = new GameWorld(this, _scene);
        _runner = new ScriptRunner(_world);

        var sceneDir = Path.GetDirectoryName(scenePath) ?? string.Empty;
        var started = CompileAndStart(sceneDir);

        _lastTick = Environment.TickCount64;
        _timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(16),
        };
        _timer.Tick += OnTick;
        _timer.Start();

        Title = $"SE3D Game - {started} script(s)";
    }

    private int FindNodeIndex(string name)
    {
        if (_scene == IntPtr.Zero)
        {
            return -1;
        }

        var count = se3d_scene_node_count(_scene);
        for (var i = 0; i < count; i++)
        {
            var nodeName = Marshal.PtrToStringAnsi(se3d_scene_node_name(_scene, i));
            if (string.Equals(nodeName, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private int CompileAndStart(string sceneDir)
    {
        if (_scene == IntPtr.Zero || _runner is null)
        {
            return 0;
        }

        var count = se3d_scene_node_count(_scene);
        var started = 0;

        for (var i = 0; i < count; i++)
        {
            var scriptPath = Marshal.PtrToStringAnsi(se3d_scene_get_script(_scene, i));
            if (string.IsNullOrWhiteSpace(scriptPath))
            {
                continue;
            }

            var fullPath = Path.IsPathRooted(scriptPath)
                ? scriptPath
                : Path.GetFullPath(Path.Combine(sceneDir, "..", scriptPath));

            // Scripts are stored relative to the project root, one level above
            // the scenes folder.
            if (!File.Exists(fullPath))
            {
                var projectRoot = Path.GetFullPath(Path.Combine(sceneDir, ".."));
                fullPath = Path.Combine(projectRoot, scriptPath);
            }

            if (!File.Exists(fullPath))
            {
                Console.WriteLine($"[se3d] script not found: {scriptPath}");
                continue;
            }

            var source = File.ReadAllText(fullPath);
            var className = Path.GetFileNameWithoutExtension(fullPath);
            var compiled = _compiler.Compile(source, className,
                $"{fullPath}:{File.GetLastWriteTimeUtc(fullPath).Ticks}");

            if (!compiled.Success)
            {
                Console.WriteLine($"[se3d] script failed: {className}");
                Console.WriteLine(compiled.ErrorText);
                continue;
            }

            var instance = _runner.Attach(compiled, i, 0f);
            if (instance is not null)
            {
                if (instance.Behaviour.Settings.Get("action_rate") is SE3D.Runtime.NcValue rate &&
                    rate.AsFloat() > 0f)
                {
                    instance.ActionRate = rate.AsFloat();
                }
                started++;
            }
        }

        return started;
    }

    /// <summary>
    /// Polls the physical keyboard once per frame.
    ///
    /// The OpenGL surface is its own native child window, so WPF key events do
    /// not reliably reach the window. Reading key state directly is simple and
    /// works regardless of which child has focus.
    /// </summary>
    private void PollKeys()
    {
        if (_runner is null)
        {
            return;
        }

        foreach (var (virtualKey, ncName) in KeyMap)
        {
            var down = (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

            if (down && !_keysDown.Contains(ncName))
            {
                _keysDown.Add(ncName);
                _runner.InputHost.SetKey(ncName, true);
            }
            else if (!down && _keysDown.Remove(ncName))
            {
                _runner.InputHost.SetKey(ncName, false);
            }
        }

        PollMouse();

        if ((GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0)
        {
            Close();
        }
    }

    /// <summary>Mouse buttons and relative motion while grabbed.</summary>
    private void PollMouse()
    {
        if (_runner is null)
        {
            return;
        }

        foreach (var (virtualKey, name) in MouseMap)
        {
            var down = (GetAsyncKeyState(virtualKey) & 0x8000) != 0;
            var key = $"mouse.{name}";

            if (down && !_mouseDown.Contains(key))
            {
                _mouseDown.Add(key);
                _runner.InputHost.SetMouseButton(name, true);
            }
            else if (!down && _mouseDown.Remove(key))
            {
                _runner.InputHost.SetMouseButton(name, false);
            }
        }

        // Relative motion only when a script asked for it.
        if (!_runner.InputHost.MouseGrabbed)
        {
            return;
        }

        if (GetCursorPos(out var point))
        {
            var centerX = (int)(Left + ActualWidth / 2);
            var centerY = (int)(Top + ActualHeight / 2);

            var dx = point.X - centerX;
            var dy = point.Y - centerY;

            if (dx != 0 || dy != 0)
            {
                _runner.InputHost.AddMouseDelta(dx, dy);
                SetCursorPos(centerX, centerY);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    private static readonly (int Vk, string Name)[] MouseMap =
    {
        (0x01, "left"),
        (0x02, "right"),
        (0x04, "middle"),
    };

    private readonly HashSet<string> _mouseDown = new(StringComparer.OrdinalIgnoreCase);

    private const int VK_ESCAPE = 0x1B;

    /// <summary>Virtual key to the nc key name scripts expect.</summary>
    private static readonly (int Vk, string Name)[] KeyMap = BuildKeyMap();

    private static (int, string)[] BuildKeyMap()
    {
        var map = new List<(int, string)>();

        // A..Z
        for (var i = 0; i < 26; i++)
        {
            map.Add((0x41 + i, $"kb.{(char)('A' + i)}"));
        }

        map.Add((0x20, "kb.Space"));
        map.Add((0x0D, "kb.Enter"));
        map.Add((0x10, "kb.Shift"));
        map.Add((0x11, "kb.Control"));
        map.Add((0x25, "kb.Left"));
        map.Add((0x26, "kb.Up"));
        map.Add((0x27, "kb.Right"));
        map.Add((0x28, "kb.Down"));

        return map.ToArray();
    }

    private readonly HashSet<string> _keysDown = new(StringComparer.OrdinalIgnoreCase);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    /// <summary>Copies the scripted UI into the native overlay for this frame.</summary>
    private void PushUi()
    {
        if (_ui == IntPtr.Zero || _world is null)
        {
            return;
        }

        var width = (int)(ActualWidth * 1.0);
        var height = (int)(ActualHeight * 1.0);
        if (width <= 0 || height <= 0)
        {
            width = (int)Width;
            height = (int)Height;
        }

        // Use the real render surface size so widget pixels match the framebuffer.
        if (_viewport != IntPtr.Zero)
        {
            se3d_viewport_size(_viewport, out var surfaceWidth, out var surfaceHeight);
            if (surfaceWidth > 0 && surfaceHeight > 0)
            {
                width = surfaceWidth;
                height = surfaceHeight;
            }
        }

        se3d_ui_begin(_ui, width, height);

        foreach (var item in _world.UiItems)
        {
            var color = new UiColorNative
            {
                R = item.Color.R, G = item.Color.G, B = item.Color.B, A = item.Color.A,
            };

            switch (item.Kind)
            {
                case 0:
                {
                    var textPtr = Marshal.StringToHGlobalAnsi(item.Text ?? string.Empty);
                    try
                    {
                        se3d_ui_label(_ui, item.X, item.Y, textPtr, item.Scale, color, item.Align);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(textPtr);
                    }
                    break;
                }

                case 1:
                    se3d_ui_panel(_ui, new UiRect { X = item.X, Y = item.Y, W = item.W, H = item.H }, color);
                    break;

                case 2:
                {
                    var background = new UiColorNative
                    {
                        R = item.Background.R, G = item.Background.G,
                        B = item.Background.B, A = item.Background.A,
                    };
                    se3d_ui_bar(_ui, new UiRect { X = item.X, Y = item.Y, W = item.W, H = item.H },
                        item.Value, color, background);
                    break;
                }
            }
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_runner is null)
        {
            return;
        }

        var now = Environment.TickCount64;
        var delta = (now - _lastTick) / 1000f;
        _lastTick = now;

        if (delta > 0.25f)
        {
            delta = 0.25f;
        }

        // A fresh UI list every frame, so scripts describe the overlay from
        // scratch instead of appending forever.
        _world?.UiClear();

        PollKeys();
        _runner.Update(delta);

        // Push the UI scripts described this frame into the native layer.
        PushUi();

        // Show the player position in the title so input can be verified
        // without a debugger.
        if (Environment.GetEnvironmentVariable("SE3D_GAME_DEBUG") == "1" && _world is not null)
        {
            var p = _world.GetPosition(_world.FindNode("Player"));
            Title = $"SE3D Game - W={(_keysDown.Contains("kb.W") ? 1 : 0)} " +
                    $"pos=({p.X:0.0}, {p.Y:0.0}, {p.Z:0.0}) ";
        }
        _fps = _viewport != IntPtr.Zero ? se3d_viewport_fps(_viewport) : 0f;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);

        if (_viewport != IntPtr.Zero)
        {
            var scale = System.Windows.Media.VisualTreeHelper.GetDpi(this);
            se3d_viewport_resize(_viewport,
                (int)Math.Max(1, sizeInfo.NewSize.Width * scale.DpiScaleX),
                (int)Math.Max(1, sizeInfo.NewSize.Height * scale.DpiScaleY));
        }
    }

    private void Shutdown()
    {
        _timer?.Stop();
        _timer = null;

        try
        {
            _runner?.Stop();
        }
        catch
        {
            // Shutting down anyway.
        }

        _runner = null;
        _world = null;

        if (_viewport != IntPtr.Zero)
        {
            se3d_viewport_destroy(_viewport);
            _viewport = IntPtr.Zero;
        }

        if (_ui != IntPtr.Zero)
        {
            se3d_ui_destroy(_ui);
            _ui = IntPtr.Zero;
        }

        if (_scene != IntPtr.Zero)
        {
            se3d_scene_destroy(_scene);
            _scene = IntPtr.Zero;
        }
    }

    public float Fps => _fps;
}
