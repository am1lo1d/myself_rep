using System.Collections.ObjectModel;
using System.IO;
using SE3D.Editor.Models;
using SE3D.Editor.Services;
using SE3D.ScriptHost;

namespace SE3D.Editor.Play;

/// <summary>
/// Drives nc scripts during Play.
///
/// On start it compiles every attached <c>.nc</c> file, binds one instance per
/// node and runs <c>on_start</c>. While playing, the WPF frame ticker calls
/// <see cref="Update"/>, which forwards deltas to the runner and pushes the
/// native transforms back into the editor mirror so the inspector stays honest.
/// </summary>
public static class ScriptPlayService
{
    private static ScriptCompiler? _compiler;
    private static ScriptRunner? _runner;
    private static NativeScriptWorld? _world;
    private static readonly List<(int Node, SceneNode Model)> _bindings = new();

    public static bool IsRunning => _runner is not null;

    public static int ScriptCount => _runner?.Count ?? 0;
    /// <summary>Messages emitted during the last compile, for the console.</summary>
    public static ObservableCollection<string> LastCompileErrors { get; } = new();

    /// <summary>
    /// Compiles and starts every script referenced by the scene.
    /// Returns the number of scripts that started.
    /// </summary>
    public static int Start(ObservableCollection<SceneNode> roots)
    {
        Stop();
        LastCompileErrors.Clear();

        var scene = NativeScene.Handle;
        if (scene == IntPtr.Zero)
        {
            LogService.Warn("Scripts: native scene unavailable");
            return 0;
        }

        _compiler ??= new ScriptCompiler();
        _world = new NativeScriptWorld(scene);
        _runner = new ScriptRunner(_world);

        // Point scripts at the camera named in settings, matching main_cam.
        var cameraNode = FindNodeByName(roots, "Main Camera");
        if (cameraNode is not null)
        {
            _world.SetMainCameraNode(cameraNode.Index);
        }

        var projectRoot = EditorState.Current.ProjectPath;

        var started = 0;
        foreach (var node in Flatten(roots))
        {
            if (string.IsNullOrWhiteSpace(node.ScriptPath))
            {
                continue;
            }

            var fullPath = ResolveScript(projectRoot, node.ScriptPath);
            if (!File.Exists(fullPath))
            {
                var missing = $"Script not found: {node.ScriptPath}";
                LastCompileErrors.Add(missing);
                LogService.Error(missing);
                continue;
            }

            var source = File.ReadAllText(fullPath);
            var className = Path.GetFileNameWithoutExtension(fullPath);
            var cacheKey = $"{fullPath}:{source.GetHashCode()}:{File.GetLastWriteTimeUtc(fullPath).Ticks}";

            var compiled = _compiler.Compile(source, className, cacheKey);
            if (!compiled.Success)
            {
                LogService.Error($"Script '{node.ScriptPath}' failed to compile");
                foreach (var error in compiled.Errors)
                {
                    LastCompileErrors.Add(error);
                    LogService.Error(error);
                }
                continue;
            }

            var instance = _runner.Attach(compiled, node.Index, 0f);
            if (instance is null)
            {
                LogService.Error($"Script '{className}' did not produce a behaviour");
                continue;
            }

            // Read action_rate from the script settings, default 60.
            if (instance.Behaviour.Settings.Get("action_rate") is SE3D.Runtime.NcValue rate)
            {
                var value = rate.AsFloat();
                if (value > 0f)
                {
                    instance.ActionRate = value;
                }
            }

            _bindings.Add((node.Index, node));
            started++;

            LogService.Info($"Script started: {node.ScriptPath} on '{node.Name}'");
        }

        LogService.Info($"Scripts: {started} running");
        return started;
    }

    /// <summary>Per-frame update. Called from the editor frame ticker.</summary>
    public static void Update(float deltaTime)
    {
        if (_runner is null)
        {
            return;
        }

        try
        {
            _runner.Update(deltaTime);
        }
        catch (Exception ex)
        {
            LogService.Error($"Script update failed: {ex.Message}");
            Stop();
            return;
        }
        // Push native transforms back into the editor mirror so the hierarchy
        // and inspector show what the scripts did.
        foreach (var (nodeIndex, model) in _bindings)
        {
            if (_world is null)
            {
                break;
            }

            var (x, y, z) = _world.GetPosition(nodeIndex);
            model.ApplySilentTransform(x, y, z,
                model.RotationX, model.RotationY, model.RotationZ);
        }
    }

    public static void SendMessage(string name)
    {
        _runner?.SendMessage(name);
    }

    public static void SetKey(string key, bool down)
    {
        _runner?.InputHost.SetKey(key, down);
    }

    public static void Stop()
    {
        try
        {
            _runner?.Stop();
        }
        catch (Exception ex)
        {
            LogService.Warn($"Script stop failed: {ex.Message}");
        }

        _runner = null;
        _world = null;
        _bindings.Clear();
    }

    /// <summary>
    /// Pushes the UI scripts described this frame into the native overlay and
    /// binds it to the viewport.
    /// </summary>
    public static void PushUi(IntPtr viewport, int width, int height)
    {
        _world?.PushUi(viewport, width, height);
    }

    private static string ResolveScript(string projectRoot, string relative)    {
        if (Path.IsPathRooted(relative))
        {
            return relative;
        }

        if (string.IsNullOrWhiteSpace(projectRoot))
        {
            return relative;
        }

        return Path.GetFullPath(Path.Combine(projectRoot, relative));
    }

    private static IEnumerable<SceneNode> Flatten(IEnumerable<SceneNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Flatten(node.Children))
            {
                yield return child;
            }
        }
    }

    private static SceneNode? FindNodeByName(IEnumerable<SceneNode> nodes, string name)
    {
        foreach (var node in nodes)
        {
            if (string.Equals(node.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return node;
            }

            var nested = FindNodeByName(node.Children, name);
            if (nested is not null)
            {
                return nested;
            }
        }

        return null;
    }
}
