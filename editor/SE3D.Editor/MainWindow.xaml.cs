using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using SE3D.Editor.Play;
using SE3D.Editor.Services;

namespace SE3D.Editor;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        TitleScene.Text = $"{EditorState.Current.ProjectName} - untitled";

        Loaded += (_, _) =>
        {
            UpdateEngineStatus();
            LoadStartupProject();
            ConfigureViewport();

            // Panels subscribe to EditorState themselves, but a scene loaded
            // before they were constructed needs one explicit nudge.
            RaiseSceneReloaded();
            LogService.Info("Editor UI ready");
        };

        InputBindings.Add(new KeyBinding(new RelayCommand(_ => OnSaveScene(this, new RoutedEventArgs())),
            Key.S, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new RelayCommand(_ => OnOpenScene(this, new RoutedEventArgs())),
            Key.O, ModifierKeys.Control));
        Closing += OnWindowClosing;

        // Play mode owns the keyboard while it runs.
        PreviewKeyDown += OnWindowPreviewKeyDown;
        PreviewKeyUp += OnWindowPreviewKeyUp;
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_playInput is { Active: true } && e.Key != Key.None)
        {
            var (virtualKey, name) = ToVirtualKey(e.Key);
            if (virtualKey > 0)
            {
                // Feed both the native player controller and nc scripts.
                ScriptPlayService.SetKey($"kb.{name}", true);
            }

            if (virtualKey > 0 && _playInput.HandleKey(virtualKey, true))
            {
                e.Handled = true;
            }
        }
    }

    private void OnWindowPreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (_playInput is { Active: true } && e.Key != Key.None)
        {
            var (virtualKey, name) = ToVirtualKey(e.Key);
            if (virtualKey > 0)
            {
                ScriptPlayService.SetKey($"kb.{name}", false);
                _playInput.HandleKey(virtualKey, false);
            }
        }
    }

    /// <summary>
    /// WPF key -> Win32 virtual key. Play mode uses virtual-key codes so the
    /// same values work for the native viewport and the WPF window.
    /// </summary>
    private static (int VirtualKey, string Name) ToVirtualKey(Key key) => key switch
    {
        >= Key.A and <= Key.Z => (0x41 + (key - Key.A), key.ToString()),
        Key.Space => (0x20, "Space"),
        Key.LeftShift or Key.RightShift => (0x10, "Shift"),
        Key.LeftCtrl or Key.RightCtrl => (0x11, "Ctrl"),
        Key.Up => (0x26, "Up"),
        Key.Down => (0x28, "Down"),
        Key.Left => (0x25, "Left"),
        Key.Right => (0x27, "Right"),
        Key.Escape => (0x1B, "Escape"),
        _ => (0, key.ToString()),
    };

    private void UpdateEngineStatus()
    {
        if (EngineBridge.IsAvailable)
        {
            EngineDot.Fill = (Brush)FindResource("Brush.Success");
            EngineStatusText.Text = $"Engine: {EngineBridge.EngineVersion}";
        }
        else
        {
            EngineDot.Fill = (Brush)FindResource("Brush.Warn");
            EngineStatusText.Text = "Engine: UI-only mode (se3d.dll not loaded)";
        }
    }

    private void LoadStartupProject()
    {
        var project = ProjectPaths.ResolveStartupProject();
        if (project is null)
        {
            LogService.Info("No project manifest found - using the built-in sample scene");
            return;
        }

        var state = EditorState.Current;
        state.ProjectName = project.Name;
        state.ProjectPath = project.RootPath;

        UpdateTitle();

        if (!string.IsNullOrEmpty(project.EntryScenePath) && File.Exists(project.EntryScenePath))
        {
            if (state.LoadScene(project.EntryScenePath))
            {
                RaiseSceneReloaded();
                UpdateTitle();
            }
        }
        else
        {
            LogService.Info($"Project '{project.Name}' has no entry scene - keeping the default scene");
        }
    }

    private void UpdateTitle()
    {
        var state = EditorState.Current;
        var scene = string.IsNullOrEmpty(state.ScenePath)
            ? "untitled"
            : System.IO.Path.GetFileNameWithoutExtension(state.ScenePath).Replace(".scene", string.Empty);
        TitleScene.Text = $"{scene} - {state.ProjectName}";
    }

    private void ConfigureViewport()
    {
        ViewportHostControl.NativeFailed += reason =>
        {
            // Keep the editor usable: fall back to the managed placeholder view.
            LogService.Warn($"Native viewport unavailable ({reason}) - using WPF fallback");
            ViewportBackendLabel.Text = "  ·  WPF fallback";
            ViewportHostControl.Visibility = Visibility.Collapsed;
            ViewportFallback.Visibility = Visibility.Visible;
            ViewportFallback.FpsUpdated += fps => FpsText.Text = $"{fps:0} fps";
        };

        if (ViewportHostControl.IsNativeRunning)
        {
            ViewportHostControl.BindScene(NativeScene.Handle);
            LogService.Info("Native OpenGL viewport active");
            ViewportBackendLabel.Text = "  ·  OpenGL";
        }

        StartFpsPolling();
    }

    private void StartFpsPolling()
    {
        // Script frame loop: drives on_update / on_tick while playing.
        _scriptTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(16),
        };

        _scriptTimer.Tick += (_, _) =>
        {
            if (!ScriptPlayService.IsRunning || PlayRuntime.IsPaused)
            {
                return;
            }

            var now = Environment.TickCount64;
            var delta = (now - _lastScriptTick) / 1000f;
            _lastScriptTick = now;

            // Clamp so a stall does not fast forward scripts.
            if (delta > 0.25f)
            {
                delta = 0.25f;
            }

            ScriptPlayService.Update(delta);

            // Forward scripted UI to the viewport overlay.
            if (ViewportHostControl.IsNativeRunning)
            {
                ScriptPlayService.PushUi(
                    ViewportHostControl.ViewportHandle,
                    (int)ViewportHostControl.ActualWidth,
                    (int)ViewportHostControl.ActualHeight);
            }
        };

        _scriptTimer.Start();

        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500),
        };

        timer.Tick += (_, _) =>
        {
            if (ViewportHostControl.IsNativeRunning)
            {
                FpsText.Text = $"{ViewportHostControl.NativeFps:0} fps";
            }

            if (PlayRuntime.IsPlaying)
            {
                PlayStatsLabel.Text =
                    $"{(PlayRuntime.IsPaused ? "paused" : "sim")} - " +
                    $"{PlayRuntime.BodyCount} bodies - {PlayRuntime.StepMilliseconds:0.00} ms - " +
                    $"{ScriptPlayService.ScriptCount} scripts";
            }
        };

        timer.Start();
    }

    // --- window chrome ----------------------------------------------------

    private void OnTitleBarDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    // --- play mode --------------------------------------------------------

    private Play.PlayInput? _playInput;
    private System.Windows.Threading.DispatcherTimer? _scriptTimer;
    private long _lastScriptTick = Environment.TickCount64;

    private void OnPlay(object sender, RoutedEventArgs e)
    {
        var state = EditorState.Current;

        // The player is the node named "Player", or the current selection.
        var player = FindNodeByName(state.SceneRoot, "Player") ?? state.SelectedNode;
        var playerIndex = player?.Index ?? -1;

        PlayRuntime.Start(playerIndex);
        if (!PlayRuntime.IsPlaying)
        {
            LogService.Error("Play mode failed to start");
            PlayButton.IsChecked = false;
            return;
        }

        _playInput ??= new Play.PlayInput();
        _playInput.EscapePressed -= OnPlayEscape;
        _playInput.EscapePressed += OnPlayEscape;
        _playInput.Active = true;

        // Compile and start every attached nc script.
        var started = ScriptPlayService.Start(state.SceneRoot);

        PlayButton.IsChecked = true;
        PauseButton.IsEnabled = true;
        StepButton.IsEnabled = true;
        StopButton.IsEnabled = true;
        PauseButton.IsChecked = false;

        PlayBadge.Visibility = Visibility.Visible;
        PlayStatsLabel.Visibility = Visibility.Visible;
        PlayHint.Visibility = Visibility.Visible;

        LogService.Info($"Play mode started (player: {player?.Name ?? "none"}, " +
                        $"{PlayRuntime.BodyCount} bodies, {started} scripts)");
    }

    /// <summary>Escape during play stops the session (like Unity).</summary>
    private void OnPlayEscape()
    {
        Dispatcher.BeginInvoke(() => OnStop(this, new RoutedEventArgs()));
    }

    private void OnPause(object sender, RoutedEventArgs e)
    {
        if (!PlayRuntime.IsPlaying)
        {
            return;
        }

        var paused = PauseButton.IsChecked == true;
        PlayRuntime.SetPaused(paused);
        LogService.Info(paused ? "Play mode paused" : "Play mode resumed");
    }

    private void OnStep(object sender, RoutedEventArgs e)
    {
        if (!PlayRuntime.IsPlaying)
        {
            return;
        }

        PlayRuntime.SetPaused(true);
        PauseButton.IsChecked = true;
        PlayRuntime.StepOnce();
    }

    private void OnStop(object sender, RoutedEventArgs e)
    {
        // Scripts must stop before the native scene is restored, so their last
        // transforms do not fight the snapshot restore.
        ScriptPlayService.Stop();

        if (PlayRuntime.IsPlaying)
        {
            PlayRuntime.Stop();
            LogService.Info("Play mode stopped - scene restored");
        }

        if (_playInput is not null)
        {
            _playInput.Active = false;
        }

        PlayButton.IsChecked = false;
        PauseButton.IsChecked = false;
        PauseButton.IsEnabled = false;
        StepButton.IsEnabled = false;
        StopButton.IsEnabled = false;

        PlayBadge.Visibility = Visibility.Collapsed;
        PlayStatsLabel.Visibility = Visibility.Collapsed;
        PlayHint.Visibility = Visibility.Collapsed;
    }

    // --- scene persistence ------------------------------------------------

    private void OnSaveScene(object sender, RoutedEventArgs e)
    {
        var state = EditorState.Current;
        var path = state.ScenePath;

        if (string.IsNullOrEmpty(path))
        {
            path = PickSceneForSave();
            if (path is null)
            {
                return;
            }
        }

        if (state.SaveScene(path))
        {
            TitleScene.Text = $"{System.IO.Path.GetFileNameWithoutExtension(path)} - {state.ProjectName}";
        }
    }

    private void OnOpenScene(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Open scene",
            Filter = "SE3D scene (*.scene.json;*.json)|*.scene.json;*.json|All files (*.*)|*.*",
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        if (EditorState.Current.LoadScene(dialog.FileName))
        {
            TitleScene.Text = $"{System.IO.Path.GetFileNameWithoutExtension(dialog.FileName)} - {EditorState.Current.ProjectName}";
            // The hierarchy mirrors a new collection, so rebuild it.
            RaiseSceneReloaded();
        }
    }

    private string? PickSceneForSave()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Save scene",
            Filter = "SE3D scene (*.scene.json)|*.scene.json|JSON (*.json)|*.json",
            FileName = "Main.scene.json",
            DefaultExt = ".scene.json",
        };

        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (PlayRuntime.IsPlaying)
        {
            PlayRuntime.Stop();
        }

        _playInput?.Dispose();
        _playInput = null;

        if (!EditorState.Current.IsDirty)
        {
            return;
        }

        var result = MessageBox.Show(
            "The scene has unsaved changes. Save before closing?",
            "SE3D", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);

        if (result == MessageBoxResult.Cancel)
        {
            e.Cancel = true;
        }
        else if (result == MessageBoxResult.Yes)
        {
            OnSaveScene(this, new RoutedEventArgs());
        }
    }

    private void RaiseSceneReloaded() => SceneReloaded?.Invoke();

    /// <summary>Raised after a scene file replaces the whole hierarchy.</summary>
    public event Action? SceneReloaded;

    private static Models.SceneNode? FindNodeByName(
        IEnumerable<Models.SceneNode> nodes, string name)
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

    /// <summary>
    /// Packages the current project into a standalone game folder.
    /// Runs tools/pack.ps1 so the export logic lives in one place.
    /// </summary>
    private void OnBuildGame(object sender, RoutedEventArgs e)
    {
        var state = EditorState.Current;
        if (string.IsNullOrWhiteSpace(state.ProjectPath))
        {
            MessageBox.Show("No project is loaded.", "Build Game",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // Save first so the packaged scene matches what the user sees.
        if (state.IsDirty && !string.IsNullOrWhiteSpace(state.ScenePath))
        {
            state.SaveScene(state.ScenePath);
        }

        var script = System.IO.Path.Combine(AppContext.BaseDirectory,
            "..", "..", "..", "tools", "pack.ps1");

        // Shipped editor has tools next to the repo root; fall back to it.
        var candidates = new[]
        {
            System.IO.Path.GetFullPath(script),
            System.IO.Path.Combine(state.ProjectPath, "..", "..", "tools", "pack.ps1"),
        };

        string? packScript = null;
        foreach (var candidate in candidates)
        {
            if (System.IO.File.Exists(candidate))
            {
                packScript = candidate;
                break;
            }
        }

        if (packScript is null)
        {
            MessageBox.Show(
                "tools/pack.ps1 was not found. Run it from the repository:\n\n" +
                ".\\tools\\pack.ps1 -Project <project folder>",
                "Build Game", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var output = System.IO.Path.Combine(state.ProjectPath, "..", "..", "dist", state.ProjectName);

        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{packScript}\" " +
                            $"-Project \"{state.ProjectPath}\" -Output \"{System.IO.Path.GetFullPath(output)}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            using var process = System.Diagnostics.Process.Start(psi);
            process?.WaitForExit(180_000);

            if (process is not null && process.ExitCode == 0)
            {
                LogService.Info($"Game built: {System.IO.Path.GetFullPath(output)}");
                MessageBox.Show($"Game built:\n{System.IO.Path.GetFullPath(output)}",
                    "Build Game", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                LogService.Error("Game build failed, see the console");
                MessageBox.Show("Game build failed. See the console panel.",
                    "Build Game", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        catch (Exception ex)
        {
            LogService.Error($"Build Game failed: {ex.Message}");
        }
    }

    private void OnAbout(object sender, RoutedEventArgs e)    {
        MessageBox.Show(
            $"SE3D - Super Easy 3D\nEngine {EngineBridge.EngineVersion} · M2 scene graph\n\n" +
            "A 3D engine and editor that make game creation ridiculously simple.",
            "About SE3D", MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
