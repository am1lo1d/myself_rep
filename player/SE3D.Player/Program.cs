using System.IO;
using System.Windows;

namespace SE3D.Player;

/// <summary>
/// Entry point of a built game.
///
/// Usage: SE3D.Player.exe &lt;project.json&gt; | &lt;scene.scene.json&gt;
/// A packaged game passes the scene path directly.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var scene = ResolveScene(args);
        if (scene is null)
        {
            MessageBox.Show(
                "Usage:\n  SE3D.Player.exe <project.json>\n  SE3D.Player.exe <scene.scene.json>",
                "SE3D Game");
            return 1;
        }

        var app = new Application();
        app.Run(new GameWindow(scene));
        return 0;
    }

    private static string? ResolveScene(string[] args)
    {
        if (args.Length == 0)
        {
            // Packaged games place a manifest next to the exe as game.json, or
            // a bare scene, so a double click still works.
            var dir = AppContext.BaseDirectory;
            var manifestPath = Path.Combine(dir, "game.json");
            if (File.Exists(manifestPath))
            {
                var entryFromManifest = ReadEntryScene(manifestPath);
                if (entryFromManifest is not null)
                {
                    return Path.GetFullPath(Path.Combine(dir,
                        entryFromManifest.Replace('/', '\\')));
                }
            }

            foreach (var candidate in new[] { "main.scene.json" })
            {
                var path = Path.Combine(dir, candidate);
                if (File.Exists(path))
                {
                    return path;
                }
            }
            return null;
        }

        var argument = args[0];
        if (!File.Exists(argument))
        {
            return null;
        }

        // A project.json points at its entry scene.
        if (Path.GetFileName(argument).Equals("project.json", StringComparison.OrdinalIgnoreCase))
        {
            var entry = ReadEntryScene(argument);
            if (entry is not null)
            {
                return Path.GetFullPath(Path.Combine(
                    Path.GetDirectoryName(argument)!, entry.Replace('/', '\\')));
            }
        }

        return Path.GetFullPath(argument);
    }

    private static string? ReadEntryScene(string projectPath)
    {
        try
        {
            using var stream = File.OpenRead(projectPath);
            using var doc = System.Text.Json.JsonDocument.Parse(stream);
            return doc.RootElement.TryGetProperty("entryScene", out var entry)
                ? entry.GetString()
                : null;
        }
        catch
        {
            return null;
        }
    }
}
