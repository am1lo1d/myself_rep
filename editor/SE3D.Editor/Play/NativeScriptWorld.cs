using System.Runtime.InteropServices;
using SE3D.Editor.Services;
using SE3D.Runtime;
using SE3D.ScriptHost;

namespace SE3D.Editor.Play;

/// <summary>
/// <see cref="IScriptWorld"/> backed by the native scene.
///
/// This is the bridge between compiled nc scripts and the C++ core: script
/// transforms, activation and lookups go straight into the scene the renderer
/// already draws, so results show up immediately in the viewport.
/// </summary>
internal sealed class NativeScriptWorld : IScriptWorld
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Transform
    {
        public float Px, Py, Pz;
        public float Rx, Ry, Rz;
        public float Sx, Sy, Sz;
    }

    private const string Dll = "se3d";

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_scene_node_name(IntPtr scene, int index);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_node_count(IntPtr scene);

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
    private static extern int se3d_scene_duplicate_node(IntPtr scene, int index, IntPtr newName);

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

    private readonly IntPtr _scene;

    public NativeScriptWorld(IntPtr scene)
    {
        _scene = scene;
    }

    public int FindNode(string name)
    {
        var count = NodeCount;
        for (var i = 0; i < count; i++)
        {
            if (string.Equals(GetName(i), name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }

    public int FindByTag(string tag) => FindNode(tag);

    public IReadOnlyList<int> QueryTag(string tag)
    {
        var result = new List<int>();
        for (var i = 0; i < NodeCount; i++)
        {
            if (HasTag(i, tag))
            {
                result.Add(i);
            }
        }
        return result;
    }

    public bool HasTag(int node, string tag)
    {
        if (_scene == IntPtr.Zero || node < 0 || string.IsNullOrEmpty(tag))
        {
            return false;
        }

        var tagPtr = Marshal.StringToHGlobalAnsi(tag);
        try
        {
            return se3d_scene_has_tag(_scene, node, tagPtr) != 0;
        }
        finally
        {
            Marshal.FreeHGlobal(tagPtr);
        }
    }

    public IReadOnlyList<string> GetTags(int node)
    {
        if (_scene == IntPtr.Zero || node < 0)
        {
            return Array.Empty<string>();
        }

        var raw = Marshal.PtrToStringAnsi(se3d_scene_get_tags(_scene, node)) ?? string.Empty;
        if (raw.Length == 0)
        {
            return Array.Empty<string>();
        }

        return raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public int NodeCount => _scene != IntPtr.Zero ? se3d_scene_node_count(_scene) : 0;

    public int Duplicate(int node, string newName)
    {
        if (_scene == IntPtr.Zero || node < 0)
        {
            return -1;
        }

        var namePtr = Marshal.StringToHGlobalAnsi(newName ?? string.Empty);
        try
        {
            return se3d_scene_duplicate_node(_scene, node, namePtr);
        }
        finally
        {
            Marshal.FreeHGlobal(namePtr);
        }
    }

    public (float X, float Y, float Z) GetPosition(int node)
    {
        if (_scene == IntPtr.Zero || node < 0)
        {
            return (0, 0, 0);
        }
        se3d_scene_get_transform(_scene, node, out var t);
        return (t.Px, t.Py, t.Pz);
    }

    public void SetPosition(int node, float x, float y, float z)
    {
        if (_scene == IntPtr.Zero || node < 0)
        {
            return;
        }
        se3d_scene_get_transform(_scene, node, out var t);
        t.Px = x; t.Py = y; t.Pz = z;
        se3d_scene_set_transform(_scene, node, ref t);
        SceneTouched?.Invoke(node);
    }

    public (float X, float Y, float Z) GetRotation(int node)
    {
        if (_scene == IntPtr.Zero || node < 0)
        {
            return (0, 0, 0);
        }
        se3d_scene_get_transform(_scene, node, out var t);
        return (t.Rx, t.Ry, t.Rz);
    }

    public void SetRotation(int node, float x, float y, float z)
    {
        if (_scene == IntPtr.Zero || node < 0)
        {
            return;
        }
        se3d_scene_get_transform(_scene, node, out var t);
        t.Rx = x; t.Ry = y; t.Rz = z;
        se3d_scene_set_transform(_scene, node, ref t);
        SceneTouched?.Invoke(node);
    }

    public void SetActive(int node, bool active)
    {
        if (_scene != IntPtr.Zero && node >= 0)
        {
            se3d_scene_set_active(_scene, node, active ? 1 : 0);
        }
    }

    public bool IsActive(int node)
        => _scene != IntPtr.Zero && node >= 0 && se3d_scene_node_active(_scene, node) != 0;

    public bool Exists(int node)
        => _scene != IntPtr.Zero && node >= 0 && node < NodeCount;

    public string GetName(int node)
    {
        if (_scene == IntPtr.Zero || node < 0)
        {
            return string.Empty;
        }
        return Marshal.PtrToStringAnsi(se3d_scene_node_name(_scene, node)) ?? string.Empty;
    }

    public void Console(string message) => LogService.Info($"[nc] {message}");

    // --- UI ---------------------------------------------------------------

    private IntPtr _ui = IntPtr.Zero;
    private readonly List<(int Kind, float X, float Y, float W, float H,
        float Value, UiColor Color, UiColor Background, string Text, float Scale, int Align)> _items = new();

    /// <summary>Native UI layer shared with the viewport.</summary>
    public IntPtr UiHandle => _ui;

    public void EnsureUi()
    {
        if (_ui == IntPtr.Zero)
        {
            _ui = se3d_ui_create();
        }
    }

    public void AttachUi(IntPtr viewport) => se3d_viewport_set_ui(viewport, _ui);

    public void UiClear() => _items.Clear();

    public void UiLabel(float x, float y, string text, float scale, UiColor color, int align)
        => _items.Add((0, x, y, 0, 0, 0, color, UiColor.Black, text, scale, align));

    public void UiPanel(float x, float y, float w, float h, UiColor color)
        => _items.Add((1, x, y, w, h, 0, color, UiColor.Black, string.Empty, 1f, 0));

    public void UiBar(float x, float y, float w, float h, float value,
        UiColor fill, UiColor background)
        => _items.Add((2, x, y, w, h, value, fill, background, string.Empty, 1f, 0));

    /// <summary>Pushes collected widgets into the native overlay.</summary>
    public void PushUi(IntPtr viewport, int width, int height)
    {
        EnsureUi();
        if (_ui == IntPtr.Zero)
        {
            return;
        }

        se3d_viewport_set_ui(viewport, _ui);
        se3d_ui_begin(_ui, width, height);

        foreach (var item in _items)
        {
            var color = new UiColorNative
            {
                R = item.Color.R, G = item.Color.G, B = item.Color.B, A = item.Color.A,
            };

            switch (item.Kind)
            {
                case 0:
                {
                    var ptr = Marshal.StringToHGlobalAnsi(item.Text ?? string.Empty);
                    try
                    {
                        se3d_ui_label(_ui, item.X, item.Y, ptr, item.Scale, color, item.Align);
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(ptr);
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

    public void DestroyUi()
    {
        if (_ui != IntPtr.Zero)
        {
            se3d_ui_destroy(_ui);
            _ui = IntPtr.Zero;
        }
    }

    /// <summary>Raised so the editor can refresh its mirror after script edits.</summary>
    public event Action<int>? SceneTouched;

    /// <summary>Index of the node scripts should treat as the main camera.</summary>
    private int _mainCamera = -1;

    public void SetMainCameraNode(int node) => _mainCamera = node;

    public (float X, float Y, float Z) GetMainCameraRotation()
        => _mainCamera >= 0 ? GetRotation(_mainCamera) : (0f, 0f, 0f);

    public void SetMainCameraRotation(float x, float y, float z)
    {
        if (_mainCamera >= 0)
        {
            SetRotation(_mainCamera, x, y, z);
        }
    }


}
