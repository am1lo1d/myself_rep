namespace SE3D.Nc;

public sealed record NcCompileResult(
    bool Success,
    string Source,
    IReadOnlyList<NcDiagnostic> Diagnostics)
{
    public string DiagnosticsText => string.Join("\n", Diagnostics.Select(d => d.ToString()));
}

/// <summary>
/// Front door of the nc compiler: source text in, C# text out.
///
/// This is the whole language pipeline. It is pure (no file I/O, no engine
/// dependency) so it can run in the editor, in a CLI, or in tests.
/// </summary>
public static class NcCompiler
{
    public const string Version = "0.1";

    public static NcCompileResult Compile(string source, string className)
    {
        var lexer = new Lexer(source);
        var tokens = lexer.Tokenize();

        var parser = new NcParser(tokens);
        var file = parser.ParseFile();

        if (parser.HasErrors)
        {
            return new NcCompileResult(false, string.Empty, parser.Diagnostics);
        }

        var generator = new CodeGenerator();
        var code = generator.Generate(file, className);
        return new NcCompileResult(true, code, Array.Empty<NcDiagnostic>());
    }
}
