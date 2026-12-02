using System.Runtime.InteropServices;
using SI3D.Editor.Services;

namespace SI3D.Editor.Play;

/// <summary>
/// Managed face of the native play-mode runtime (M4).
///
/// The runtime owns simulation and writes transforms straight into the native
/// scene, so the viewport shows play mode without any extra plumbing.
/// </summary>
public static class PlayRuntime
{
    private const string Dll = "si3d";

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr si3d_runtime_create(IntPtr scene);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void si3d_runtime_destroy(IntPtr runtime);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void si3d_runtime_start(IntPtr runtime);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void si3d_runtime_stop(IntPtr runtime);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int si3d_runtime_is_playing(IntPtr runtime);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void si3d_runtime_set_paused(IntPtr runtime, int paused);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int si3d_runtime_is_paused(IntPtr runtime);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void si3d_runtime_step(IntPtr runtime);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void si3d_runtime_set_player(IntPtr runtime, int nodeIndex);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void si3d_runtime_set_gravity(IntPtr runtime, float gravity);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void si3d_runtime_key(IntPtr runtime, int key, int down);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void si3d_runtime_clear_input(IntPtr runtime);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int si3d_runtime_body_count(IntPtr runtime);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern float si3d_runtime_step_ms(IntPtr runtime);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int si3d_runtime_grounded(IntPtr runtime, int nodeIndex);

    private static IntPtr _runtime = IntPtr.Zero;

    public static bool IsAvailable => _runtime != IntPtr.Zero;

    public static bool IsPlaying => _runtime != IntPtr.Zero && si3d_runtime_is_playing(_runtime) != 0;

    public static bool IsPaused => _runtime != IntPtr.Zero && si3d_runtime_is_paused(_runtime) != 0;

    /// <summary>Creates the runtime bound to the native scene. Idempotent.</summary>
    public static bool EnsureCreated()
    {
        if (_runtime != IntPtr.Zero)
        {
            return true;
        }

        var scene = NativeScene.Handle;
        if (scene == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            _runtime = si3d_runtime_create(scene);
        }
        catch (Exception ex)
        {
            LogService.Warn($"PlayRuntime: {ex.Message}");
            _runtime = IntPtr.Zero;
        }

        return _runtime != IntPtr.Zero;
    }

    public static void Destroy()
    {
        if (_runtime == IntPtr.Zero)
        {
            return;
        }

        si3d_runtime_destroy(_runtime);
        _runtime = IntPtr.Zero;
    }

    public static void Start(int playerNodeIndex)
    {
        if (!EnsureCreated())
        {
            LogService.Error("PlayRuntime: native runtime unavailable");
            return;
        }

        si3d_runtime_set_player(_runtime, playerNodeIndex);
        si3d_runtime_start(_runtime);
    }

    public static void Stop()
    {
        if (_runtime != IntPtr.Zero)
        {
            si3d_runtime_stop(_runtime);
        }
    }

    public static void SetPaused(bool paused)
    {
        if (_runtime != IntPtr.Zero)
        {
            si3d_runtime_set_paused(_runtime, paused ? 1 : 0);
        }
    }

    public static void StepOnce()
    {
        if (_runtime != IntPtr.Zero)
        {
            si3d_runtime_step(_runtime);
        }
    }

    public static void SetGravity(float gravity)
    {
        if (_runtime != IntPtr.Zero)
        {
            si3d_runtime_set_gravity(_runtime, gravity);
        }
    }

    public static void SetKey(int virtualKey, bool down)
    {
        if (_runtime != IntPtr.Zero)
        {
            si3d_runtime_key(_runtime, virtualKey, down ? 1 : 0);
        }
    }

    public static void ClearInput()
    {
        if (_runtime != IntPtr.Zero)
        {
            si3d_runtime_clear_input(_runtime);
        }
    }

    public static int BodyCount
        => _runtime != IntPtr.Zero ? si3d_runtime_body_count(_runtime) : 0;

    public static float StepMilliseconds
        => _runtime != IntPtr.Zero ? si3d_runtime_step_ms(_runtime) : 0f;

    public static bool IsGrounded(int nodeIndex)
        => _runtime != IntPtr.Zero && si3d_runtime_grounded(_runtime, nodeIndex) != 0;
}
