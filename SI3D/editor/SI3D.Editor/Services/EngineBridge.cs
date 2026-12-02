using System.Runtime.InteropServices;
using SI3D.Editor.Models;

namespace SI3D.Editor.Services;

/// <summary>
/// Managed face of the native C++ core (bin/si3d.dll).
/// The editor keeps working even when the DLL is missing: see <see cref="IsAvailable"/>.
/// </summary>
public static class EngineBridge
{
    private const string Dll = "si3d";
    private static bool _attempted;
    private static bool _available;

    // --- native surface -----------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeConfig
    {
        public IntPtr AppName;
        public IntPtr ProjectRoot;
        public IntPtr Log;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Vec3
    {
        public float X, Y, Z;

        public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }

        public override string ToString() => $"({X:0.###}, {Y:0.###}, {Z:0.###})";
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void LogCallback(int level, IntPtr message);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern int si3d_init(ref NativeConfig config);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern void si3d_shutdown();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr si3d_version_string();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    public static extern Vec3 si3d_vec3_add(Vec3 a, Vec3 b);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    public static extern Vec3 si3d_vec3_scale(Vec3 v, float s);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    public static extern float si3d_vec3_dot(Vec3 a, Vec3 b);

    // --- managed lifetime --------------------------------------------------

    // Keep delegates/strings rooted so the GC does not free them while native
    // code still holds the pointers.
    private static LogCallback? _logCallback;
    private static IntPtr _appNamePtr;
    private static IntPtr _projectRootPtr;

    public static bool IsAvailable => _available;

    public static string EngineVersion { get; private set; } = "0.0.0";

    public static void Initialize(string? projectRoot = null)
    {
        if (_attempted)
        {
            return;
        }

        _attempted = true;

        try
        {
            _logCallback = (level, message) =>
            {
                var text = Marshal.PtrToStringAnsi(message) ?? string.Empty;
                LogService.Add(MapLevel(level), $"[native] {text}");
            };

            _appNamePtr = Marshal.StringToHGlobalAnsi("SI3D Editor");
            _projectRootPtr = projectRoot is null
                ? IntPtr.Zero
                : Marshal.StringToHGlobalAnsi(projectRoot);

            var config = new NativeConfig
            {
                AppName = _appNamePtr,
                ProjectRoot = _projectRootPtr,
                Log = Marshal.GetFunctionPointerForDelegate(_logCallback),
            };

            var result = si3d_init(ref config);
            if (result != 0)
            {
                LogService.Warn($"EngineBridge: si3d_init returned {result}");
                return;
            }

            EngineVersion = Marshal.PtrToStringAnsi(si3d_version_string()) ?? "0.0.0";
            _available = true;
        }
        catch (DllNotFoundException)
        {
            LogService.Warn("EngineBridge: si3d.dll not found — running in UI-only mode");
        }
        catch (BadImageFormatException ex)
        {
            LogService.Warn($"EngineBridge: si3d.dll architecture mismatch ({ex.Message})");
        }
        catch (Exception ex)
        {
            LogService.Warn($"EngineBridge: init failed ({ex.Message})");
        }
    }

    public static void Shutdown()
    {
        if (!_available)
        {
            return;
        }

        try
        {
            si3d_shutdown();
        }
        catch (Exception ex)
        {
            LogService.Warn($"EngineBridge: shutdown failed ({ex.Message})");
        }
        finally
        {
            _available = false;
            if (_appNamePtr != IntPtr.Zero) Marshal.FreeHGlobal(_appNamePtr);
            if (_projectRootPtr != IntPtr.Zero) Marshal.FreeHGlobal(_projectRootPtr);
        }
    }

    private static LogLevel MapLevel(int level) => level switch
    {
        0 => LogLevel.Trace,
        1 => LogLevel.Info,
        2 => LogLevel.Warn,
        _ => LogLevel.Error,
    };
}
