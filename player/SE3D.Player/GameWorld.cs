using System.Runtime.InteropServices;
using SE3D.Runtime;
using SE3D.ScriptHost;

namespace SE3D.Player;

/// <summary>
/// <see cref="IScriptWorld"/> backed by the native scene, for the standalone
/// player. Mirrors the editor's implementation without any editor dependency.
/// </summary>
internal sealed class GameWorld : IScriptWorld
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
    private static extern int se3d_scene_node_count(IntPtr scene);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_scene_node_name(IntPtr scene, int index);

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

    private readonly IntPtr _scene;
    private readonly GameWindow _window;
    private int _camera = -1;

    public GameWorld(GameWindow window, IntPtr scene)
    {
        _window = window;
        _scene = scene;
        _camera = FindNode("Main Camera");
    }

    public int FindNode(string name)
    {
        for (var i = 0; i < NodeCount; i++)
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

        var ptr = Marshal.StringToHGlobalAnsi(tag);
        try
        {
            return se3d_scene_has_tag(_scene, node, ptr) != 0;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public IReadOnlyList<string> GetTags(int node)
    {
        if (_scene == IntPtr.Zero || node < 0)
        {
            return Array.Empty<string>();
        }

        var raw = Marshal.PtrToStringAnsi(se3d_scene_get_tags(_scene, node)) ?? string.Empty;
        return raw.Length == 0
            ? Array.Empty<string>()
            : raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public int NodeCount => _scene != IntPtr.Zero ? se3d_scene_node_count(_scene) : 0;

    public int Duplicate(int node, string newName)
    {
        if (_scene == IntPtr.Zero || node < 0)
        {
            return -1;
        }

        var ptr = Marshal.StringToHGlobalAnsi(newName ?? string.Empty);
        try
        {
            return se3d_scene_duplicate_node(_scene, node, ptr);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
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
    }

    public (float X, float Y, float Z) GetMainCameraRotation()
        => _camera >= 0 ? GetRotation(_camera) : (0f, 0f, 0f);

    public void SetMainCameraRotation(float x, float y, float z)
    {
        if (_camera >= 0)
        {
            SetRotation(_camera, x, y, z);
        }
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

    public bool Exists(int node) => _scene != IntPtr.Zero && node >= 0 && node < NodeCount;

    public string GetName(int node)
    {
        if (_scene == IntPtr.Zero || node < 0)
        {
            return string.Empty;
        }
        return Marshal.PtrToStringAnsi(se3d_scene_node_name(_scene, node)) ?? string.Empty;
    }

    public void Console(string message) => System.Console.WriteLine($"[game] {message}");

    // --- UI ---------------------------------------------------------------

    private readonly List<(int Kind, float X, float Y, float W, float H,
        float Value, UiColor Color, UiColor Background, string Text, float Scale, int Align)> _ui = new();

    /// <summary>Widgets requested by scripts this frame.</summary>
    public IReadOnlyList<(int Kind, float X, float Y, float W, float H,
        float Value, UiColor Color, UiColor Background, string Text, float Scale, int Align)>
        UiItems => _ui;

    public void UiClear() => _ui.Clear();

    public void UiLabel(float x, float y, string text, float scale, UiColor color, int align)
        => _ui.Add((0, x, y, 0, 0, 0, color, UiColor.Black, text, scale, align));

    public void UiPanel(float x, float y, float w, float h, UiColor color)
        => _ui.Add((1, x, y, w, h, 0, color, UiColor.Black, string.Empty, 1f, 0));

    public void UiBar(float x, float y, float w, float h, float value,
        UiColor fill, UiColor background)
        => _ui.Add((2, x, y, w, h, value, fill, background, string.Empty, 1f, 0));
}
