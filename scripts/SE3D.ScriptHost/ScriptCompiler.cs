using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SE3D.Nc;

namespace SE3D.ScriptHost;

/// <summary>Result of compiling one .nc file.</summary>
public sealed record ScriptCompileResult(
    bool Success,
    string ClassName,
    Assembly? Assembly,
    IReadOnlyList<string> Errors)
{
    public string ErrorText => string.Join("\n", Errors);
}

/// <summary>
/// Turns .nc files into live script types at runtime.
///
/// Pipeline: source -> nc compiler -> C# text -> Roslyn -> in-memory assembly.
/// Nothing touches disk, so pressing Play never waits on msbuild.
///
/// This host is deliberately independent of the editor: the game runtime will
/// reuse the same class.
/// </summary>
public sealed class ScriptCompiler
{
    private readonly ConcurrentDictionary<string, ScriptCompileResult> _cache = new();

    /// <summary>Extra assembly names the generated code may reference.</summary>
    private static readonly string[] DefaultImports =
    {
        "System.Runtime",
        "System.Console",
        "System.Collections",
        "System.Linq",
        "netstandard",
    };

    private readonly List<MetadataReference> _references;

    public ScriptCompiler()
    {
        _references = BuildReferences();
    }

    /// <summary>
    /// Compiles the .nc source. <paramref name="cacheKey"/> is usually the full
    /// file path plus a content hash, so editing a script recompiles it.
    /// </summary>
    public ScriptCompileResult Compile(string source, string className, string cacheKey)
    {
        if (_cache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        var result = CompileCore(source, className);
        _cache[cacheKey] = result;
        return result;
    }

    public void ClearCache() => _cache.Clear();

    private ScriptCompileResult CompileCore(string source, string className)
    {
        var ncResult = NcCompiler.Compile(source, className);
        if (!ncResult.Success)
        {
            return new ScriptCompileResult(false, className, null,
                ncResult.Diagnostics.Select(d => d.ToString()).ToArray());
        }

        var syntaxTree = CSharpSyntaxTree.ParseText(
            ncResult.Source,
            new CSharpParseOptions(LanguageVersion.Latest),
            path: $"{className}.g.cs");

        var assemblyName = $"{className}_{Guid.NewGuid():N}";

        var options = new CSharpCompilationOptions(
            OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Release,
            allowUnsafe: false,
            nullableContextOptions: NullableContextOptions.Enable);

        var compilation = CSharpCompilation.Create(
            assemblyName,
            new[] { syntaxTree },
            _references,
            options);

        using var stream = new MemoryStream();
        var emit = compilation.Emit(stream);

        if (!emit.Success)
        {
            var errors = emit.Diagnostics
                .Where(d => d.Severity == DiagnosticSeverity.Error)
                .Select(d => d.ToString())
                .ToArray();

            return new ScriptCompileResult(false, className, null, errors);
        }

        stream.Position = 0;
        var assembly = Assembly.Load(stream.ToArray());
        return new ScriptCompileResult(true, className, assembly, Array.Empty<string>());
    }

    /// <summary>
    /// References every assembly already loaded in the process plus the core
    /// runtime. This keeps the generated code able to see SE3D.Runtime types
    /// and anything the game already uses.
    /// </summary>
    private static List<MetadataReference> BuildReferences()
    {
        var references = new List<MetadataReference>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string? location)
        {
            if (string.IsNullOrEmpty(location) || !File.Exists(location))
            {
                return;
            }
            if (!seen.Add(location))
            {
                return;
            }

            try
            {
                references.Add(MetadataReference.CreateFromFile(location));
            }
            catch
            {
                // Skip assemblies that cannot be read as metadata.
            }
        }

        // Core runtime that ships with the app.
        var tpa = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
        if (!string.IsNullOrEmpty(tpa))
        {
            foreach (var path in tpa.Split(Path.PathSeparator))
            {
                Add(path);
            }
        }

        // Everything already loaded, which includes SE3D.Runtime.
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (!assembly.IsDynamic)
            {
                Add(assembly.Location);
            }
        }

        // SE3D.Runtime itself, in case it is not in TPA.
        Add(typeof(SE3D.Runtime.NcBehaviour).Assembly.Location);

        return references;
    }
}
