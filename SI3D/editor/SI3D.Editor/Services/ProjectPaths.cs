using System.IO;

namespace SI3D.Editor.Services;

/// <summary>
/// Resolves where the editor should load a project from:
///   1. <c>--project &lt;path&gt;</c> on the command line (the launcher passes this);
///   2. <c>SI3D_PROJECT</c> environment variable;
///   3. otherwise the built-in sample project shipped with the repository.
/// </summary>
public static class ProjectPaths
{
    public static string? RequestedProjectRoot { get; private set; }

    public static void ApplyCommandLine(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] is "--project" or "-p" && i + 1 < args.Length)
            {
                RequestedProjectRoot = args[i + 1];
                return;
            }
        }

        var fromEnvironment = Environment.GetEnvironmentVariable("SI3D_PROJECT");
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            RequestedProjectRoot = fromEnvironment;
        }
    }

    /// <summary>The project to open at startup, or null to fall back to the sample scene.</summary>
    public static ProjectInfo? ResolveStartupProject()
    {
        var candidates = new List<string>();

        if (!string.IsNullOrWhiteSpace(RequestedProjectRoot))
        {
            candidates.Add(RequestedProjectRoot);
        }

        // Walk up from the editor binary looking for a projects/ folder. This
        // keeps the editor working both from bin/Editor and from the build tree.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var depth = 0; dir is not null && depth < 6; depth++, dir = dir.Parent)
        {
            candidates.Add(Path.Combine(dir.FullName, "projects", "SampleScene"));
        }

        foreach (var candidate in candidates)
        {
            var project = ProjectInfo.Load(candidate);
            if (project is not null)
            {
                return project;
            }
        }

        return null;
    }
}
