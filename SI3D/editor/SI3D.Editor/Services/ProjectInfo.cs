using System.IO;
using System.Text.Json;

namespace SI3D.Editor.Services;

/// <summary>
/// A SI3D project on disk: <c>project.json</c> plus an entry scene.
/// Layout is intentionally trivial so projects stay readable and hand-editable.
/// </summary>
public sealed class ProjectInfo
{
    public string RootPath { get; init; } = string.Empty;
    public string Name { get; init; } = "Untitled";
    public string EntryScene { get; init; } = string.Empty;

    /// <summary>Absolute path of the entry scene, or empty when not configured.</summary>
    public string EntryScenePath => string.IsNullOrEmpty(EntryScene)
        ? string.Empty
        : Path.GetFullPath(Path.Combine(RootPath, EntryScene.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>Reads &lt;root&gt;/project.json. Returns null when it is missing or invalid.</summary>
    public static ProjectInfo? Load(string rootPath)
    {
        try
        {
            if (!Directory.Exists(rootPath))
            {
                return null;
            }

            var manifest = Path.Combine(rootPath, "project.json");
            if (!File.Exists(manifest))
            {
                return null;
            }

            using var stream = File.OpenRead(manifest);
            using var doc = JsonDocument.Parse(stream);
            var root = doc.RootElement;

            var name = root.TryGetProperty("name", out var nameElement)
                ? nameElement.GetString() ?? "Untitled"
                : Path.GetFileName(rootPath.TrimEnd(Path.DirectorySeparatorChar));

            var entry = root.TryGetProperty("entryScene", out var entryElement)
                ? entryElement.GetString() ?? string.Empty
                : string.Empty;

            return new ProjectInfo
            {
                RootPath = Path.GetFullPath(rootPath),
                Name = name,
                EntryScene = entry,
            };
        }
        catch (Exception ex)
        {
            LogService.Warn($"ProjectInfo.Load failed: {ex.Message}");
            return null;
        }
    }
}
