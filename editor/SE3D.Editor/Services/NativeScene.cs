using System.Runtime.InteropServices;
using SE3D.Editor.Models;

namespace SE3D.Editor.Services;

/// <summary>
/// Managed wrapper around the native scene graph (se3d.dll).
/// The editor mirrors the native nodes into <see cref="SceneNode"/> objects so
/// panels keep working with INotifyPropertyChanged, while the renderer reads the
/// authoritative native copy every frame.
/// </summary>
public static class NativeScene
{
    private const string Dll = "se3d";

    [StructLayout(LayoutKind.Sequential)]
    public struct Transform
    {
        public float Px, Py, Pz;
        public float Rx, Ry, Rz;
        public float Sx, Sy, Sz;

        public static Transform Identity => new() { Sx = 1, Sy = 1, Sz = 1 };
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NativeMaterial
    {
        public float R, G, B;
        public float Metallic;
        public float Roughness;
        public float Emissive;
        public float Opacity;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NativeLight
    {
        public int Type;
        public float R, G, B;
        public float Intensity;
        public float Range;
        public float SpotAngle;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NativeCollider
    {
        public int Kind;
        public float HalfX, HalfY, HalfZ;
        public int IsStatic;
        public float Mass;
    }

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_scene_create();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_destroy(IntPtr scene);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_clear(IntPtr scene);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_add_node(IntPtr scene, int parent, IntPtr name, int kind);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_node_count(IntPtr scene);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_node_parent(IntPtr scene, int index);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_node_kind(IntPtr scene, int index);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_node_active(IntPtr scene, int index);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_set_active(IntPtr scene, int index, int active);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_scene_node_name(IntPtr scene, int index);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_set_name(IntPtr scene, int index, IntPtr name);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_get_transform(IntPtr scene, int index, out Transform t);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_set_transform(IntPtr scene, int index, ref Transform t);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_scene_get_script(IntPtr scene, int index);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_set_script(IntPtr scene, int index, IntPtr path);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_scene_get_tags(IntPtr scene, int index);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_set_tags(IntPtr scene, int index, IntPtr tags);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_set_selection(IntPtr scene, int index);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_set_mesh(IntPtr scene, int index, int mesh);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_get_mesh(IntPtr scene, int index);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_set_material(IntPtr scene, int index, ref NativeMaterial m);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_get_material(IntPtr scene, int index, out NativeMaterial m);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_set_light(IntPtr scene, int index, ref NativeLight l);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_set_collider(IntPtr scene, int index, ref NativeCollider c);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_get_collider(IntPtr scene, int index, out NativeCollider c);    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void se3d_scene_get_light(IntPtr scene, int index, out NativeLight l);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_remove_node(IntPtr scene, int index);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_save(IntPtr scene, IntPtr path);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int se3d_scene_load(IntPtr scene, IntPtr path);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr se3d_scene_error();

    private static IntPtr _scene = IntPtr.Zero;

    public static bool IsAvailable => _scene != IntPtr.Zero;

    public static IntPtr Handle => _scene;

    /// <summary>Creates the native scene. Safe to call more than once.</summary>
    public static bool Initialize()
    {
        if (_scene != IntPtr.Zero)
        {
            return true;
        }

        try
        {
            _scene = se3d_scene_create();
        }
        catch (Exception ex)
        {
            LogService.Warn($"NativeScene: {ex.Message}");
            _scene = IntPtr.Zero;
        }

        return _scene != IntPtr.Zero;
    }

    public static void Shutdown()
    {
        if (_scene == IntPtr.Zero)
        {
            return;
        }

        se3d_scene_destroy(_scene);
        _scene = IntPtr.Zero;
    }

    public static int AddNode(int parent, string name, SceneNodeKind kind)
    {
        if (_scene == IntPtr.Zero)
        {
            return -1;
        }

        var namePtr = Marshal.StringToHGlobalAnsi(name);
        try
        {
            return se3d_scene_add_node(_scene, parent, namePtr, (int)kind);
        }
        finally
        {
            Marshal.FreeHGlobal(namePtr);
        }
    }

    public static int NodeCount => _scene != IntPtr.Zero ? se3d_scene_node_count(_scene) : 0;

    public static int GetParent(int index)
        => _scene != IntPtr.Zero ? se3d_scene_node_parent(_scene, index) : -1;

    public static int GetNodeKind(int index)
        => _scene != IntPtr.Zero ? se3d_scene_node_kind(_scene, index) : 0;

    public static string GetName(int index)
    {
        if (_scene == IntPtr.Zero)
        {
            return string.Empty;
        }
        return Marshal.PtrToStringAnsi(se3d_scene_node_name(_scene, index)) ?? string.Empty;
    }

    public static void SetName(int index, string name)
    {
        if (_scene == IntPtr.Zero)
        {
            return;
        }
        var namePtr = Marshal.StringToHGlobalAnsi(name);
        try
        {
            se3d_scene_set_name(_scene, index, namePtr);
        }
        finally
        {
            Marshal.FreeHGlobal(namePtr);
        }
    }

    public static bool GetActive(int index) => _scene != IntPtr.Zero && se3d_scene_node_active(_scene, index) != 0;

    public static void SetActive(int index, bool active)
    {
        if (_scene != IntPtr.Zero)
        {
            se3d_scene_set_active(_scene, index, active ? 1 : 0);
        }
    }

    public static Transform GetTransform(int index)
    {
        if (_scene == IntPtr.Zero)
        {
            return Transform.Identity;
        }
        se3d_scene_get_transform(_scene, index, out var t);
        return t;
    }

    public static void SetTransform(int index, Transform t)
    {
        if (_scene != IntPtr.Zero)
        {
            se3d_scene_set_transform(_scene, index, ref t);
        }
    }

    public static void SetSelection(int index)
    {
        if (_scene != IntPtr.Zero)
        {
            se3d_scene_set_selection(_scene, index);
        }
    }

    public static void SetMesh(int index, int mesh)
    {
        if (_scene != IntPtr.Zero)
        {
            se3d_scene_set_mesh(_scene, index, mesh);
        }
    }

    public static int GetMesh(int index)
        => _scene != IntPtr.Zero ? se3d_scene_get_mesh(_scene, index) : 0;

    public static string GetScript(int index)
    {
        if (_scene == IntPtr.Zero)
        {
            return string.Empty;
        }
        return Marshal.PtrToStringAnsi(se3d_scene_get_script(_scene, index)) ?? string.Empty;
    }

    public static string GetTags(int index)
    {
        if (_scene == IntPtr.Zero)
        {
            return string.Empty;
        }
        return Marshal.PtrToStringAnsi(se3d_scene_get_tags(_scene, index)) ?? string.Empty;
    }

    public static void SetTags(int index, string tags)
    {
        if (_scene == IntPtr.Zero)
        {
            return;
        }

        var ptr = Marshal.StringToHGlobalAnsi(tags ?? string.Empty);
        try
        {
            se3d_scene_set_tags(_scene, index, ptr);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    public static void SetScript(int index, string path)
    {
        if (_scene == IntPtr.Zero)
        {
            return;
        }

        var pathPtr = Marshal.StringToHGlobalAnsi(path ?? string.Empty);
        try
        {
            se3d_scene_set_script(_scene, index, pathPtr);
        }
        finally
        {
            Marshal.FreeHGlobal(pathPtr);
        }
    }

    public static void SetMaterial(int index, NativeMaterial material)
    {
        if (_scene != IntPtr.Zero)
        {
            se3d_scene_set_material(_scene, index, ref material);
        }
    }

    public static NativeMaterial GetMaterial(int index)
    {
        if (_scene == IntPtr.Zero)
        {
            return default;
        }
        se3d_scene_get_material(_scene, index, out var m);
        return m;
    }

    public static void SetLight(int index, NativeLight light)
    {
        if (_scene != IntPtr.Zero)
        {
            se3d_scene_set_light(_scene, index, ref light);
        }
    }

    public static NativeLight GetLight(int index)
    {
        if (_scene == IntPtr.Zero)
        {
            return default;
        }
        se3d_scene_get_light(_scene, index, out var l);
        return l;
    }

    public static int RemoveNode(int index)
        => _scene != IntPtr.Zero ? se3d_scene_remove_node(_scene, index) : 0;

    public static void SetCollider(int index, NativeCollider collider)
    {
        if (_scene != IntPtr.Zero)
        {
            se3d_scene_set_collider(_scene, index, ref collider);
        }
    }

    public static NativeCollider GetCollider(int index)
    {
        if (_scene == IntPtr.Zero)
        {
            return default;
        }
        se3d_scene_get_collider(_scene, index, out var c);
        return c;
    }

    public static bool Save(string path)
    {
        if (_scene == IntPtr.Zero)
        {
            return false;
        }

        var pathPtr = Marshal.StringToHGlobalAnsi(path);
        try
        {
            var ok = se3d_scene_save(_scene, pathPtr) == 0;
            if (!ok)
            {
                LogService.Error($"Scene save failed: {LastError}");
            }
            return ok;
        }
        finally
        {
            Marshal.FreeHGlobal(pathPtr);
        }
    }

    public static bool Load(string path)
    {
        if (_scene == IntPtr.Zero)
        {
            return false;
        }

        var pathPtr = Marshal.StringToHGlobalAnsi(path);
        try
        {
            var ok = se3d_scene_load(_scene, pathPtr) == 0;
            if (!ok)
            {
                LogService.Error($"Scene load failed: {LastError}");
            }
            return ok;
        }
        finally
        {
            Marshal.FreeHGlobal(pathPtr);
        }
    }

    public static void Clear()
    {
        if (_scene != IntPtr.Zero)
        {
            se3d_scene_clear(_scene);
        }
    }

    public static string LastError
        => _scene != IntPtr.Zero
            ? Marshal.PtrToStringAnsi(se3d_scene_error()) ?? string.Empty
            : "native scene unavailable";
}
