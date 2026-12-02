using System.Windows;
using System.Windows.Media;
using SI3D.Editor.Services;

namespace SI3D.Editor;

public partial class App : Application
{
    private static readonly string CrashLogPath =
        System.IO.Path.Combine(AppContext.BaseDirectory, "si3d-crash.log");

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        ProjectPaths.ApplyCommandLine(e.Args);
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            WriteCrash("AppDomain", args.ExceptionObject as Exception);
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            WriteCrash("TaskScheduler", args.Exception);
        };

        // Try to bring the native C++ core up. Failure is not fatal yet:
        // the UI must stay usable while the engine is being built.
        EngineBridge.Initialize();

        LogService.Info($"SI3D Editor started (engine v{EngineBridge.EngineVersion})");

        DispatcherUnhandledException += (_, args) =>
        {
            WriteCrash("Dispatcher", args.Exception);
            LogService.Error(args.Exception.Message);
            MessageBox.Show(args.Exception.ToString(), "SI3D — unexpected error",
                MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
    }

    private static void WriteCrash(string source, Exception? ex)
    {
        try
        {
            var text = $"[{DateTime.Now:O}] {source}: {ex}\n\n";
            System.IO.File.AppendAllText(CrashLogPath, text);
        }
        catch
        {
            // Never let logging itself break the app.
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        EngineBridge.Shutdown();
        base.OnExit(e);
    }
}
