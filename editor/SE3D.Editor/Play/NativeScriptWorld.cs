using System.Runtime.InteropServices;
using SE3D.Editor.Services;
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
