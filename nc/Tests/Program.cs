using SE3D.Nc;

namespace SE3D.Nc.Tests;

/// <summary>
/// Self-checking test runner for the nc 0.2 language.
/// No test framework dependency: the build gate is the process exit code.
/// </summary>
internal static class Program
{
    private static int _failures;

    private static int Main()
    {
        Run("empty file compiles", EmptyFile);
        Run("lexer tokenises punctuated code", LexerBasics);
        Run("player example compiles", PlayerExample);
        Run("coin example compiles", CoinExample);
        Run("transform carries mode and space", TransformModes);
        Run("visibility becomes public/private", Visibility);
        Run("functions are declared", Functions);
        Run("invalid code reports a diagnostic", InvalidCode);
        Run("unclosed block is reported", UnclosedBlock);
        Run("unknown section is reported", UnknownSection);

        Console.WriteLine();
        if (_failures == 0)
        {
            Console.WriteLine("all nc tests passed");
            return 0;
        }

        Console.WriteLine($"{_failures} test(s) failed");
        return 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            Console.WriteLine($"  ok   {name}");
        }
        catch (Exception ex)
        {
            _failures++;
            Console.WriteLine($"  FAIL {name}: {ex.Message}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static string ReadExample(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "examples", name);
        return File.ReadAllText(Path.GetFullPath(path));
    }

    private static void EmptyFile()
    {
        var result = NcCompiler.Compile(string.Empty, "Empty");
        Assert(result.Success, "empty file should compile");
        Assert(result.Source.Contains("class Empty"), "class name should be emitted");
    }

    private static void LexerBasics()
    {
        var tokens = new Lexer("catch(on_btn(kb.W, hold)) { transform(move.out, pos(0, 1, 0)); }").Tokenize();
        Assert(tokens.Any(t => t.Text == "catch"), "catch token");
        Assert(tokens.Any(t => t.Text == "on_btn"), "on_btn token");
        Assert(tokens.Any(t => t.Kind == TokenKind.Number && t.Text == "1"), "number token");
        Assert(tokens[^1].Kind == TokenKind.EndOfFile, "ends with EOF");
    }

    private static void PlayerExample()
    {
        var result = NcCompiler.Compile(ReadExample("Player.nc"), "Player");
        Assert(result.Success, result.DiagnosticsText);
        Assert(result.Source.Contains("Transform(TransformMode.Move, CoordSpace.Out"),
            "move.out should map to Move/Out");
        Assert(result.Source.Contains("OnNcUpdate()"), "catch emits update handler");
        Assert(result.Source.Contains("OnNcStart()"), "start handler emitted");
        Assert(result.Source.Contains("MainCamera = \"MainCamera\""), "main_cam bound");
        Assert(result.Source.Contains("LinkedObject = \"Player\""), "link bound");

        // Each catch keeps its own guard, and there is exactly one OnNcUpdate.
        var updateCount = System.Text.RegularExpressions.Regex
            .Matches(result.Source, @"void OnNcUpdate\(\)").Count;
        Assert(updateCount == 1, $"only one OnNcUpdate must exist, found {updateCount}");

        Assert(result.Source.Contains("InputHeld(\"kb.W\")"), "W guard");
        Assert(result.Source.Contains("InputHeld(\"kb.D\")"), "D guard");
    }

    private static void CoinExample()
    {
        var result = NcCompiler.Compile(ReadExample("CoinCollector.nc"), "CoinCollector");
        Assert(result.Success, result.DiagnosticsText);
        Assert(result.Source.Contains("OnNcMsg"), "message handler emitted");
        Assert(result.Source.Contains("OnNcTrigger"), "trigger handler emitted");
        Assert(result.Source.Contains("OnNcCollision"), "collision handler emitted");
        Assert(result.Source.Contains("OnNcFortime"), "timer handler emitted");
        Assert(result.Source.Contains("SetPublic(\"score\""), "public variable");
        Assert(result.Source.Contains("SetPrivate(\"picked\""), "private variable");
    }

    private static void TransformModes()
    {
        var source = """
            on_start {
                transform(static.self, pos(0, 1, 0));
                transform(move.out, pos(0, 0, 1));
                transform(static, pos(1, 2, 3));
            }
            """;

        var result = NcCompiler.Compile(source, "T");
        Assert(result.Success, result.DiagnosticsText);
        Assert(result.Source.Contains("TransformMode.Static, CoordSpace.Self"), "static.self");
        Assert(result.Source.Contains("TransformMode.Move, CoordSpace.Out"), "move.out");
        Assert(result.Source.Contains("TransformMode.Static, CoordSpace.Out"), "bare static defaults to out");
    }

    private static void Visibility()
    {
        var source = """
            on_start {
                hp.private = 3;
                hp.private += 1;
                score.public = 10;
                score.public -= 2;
            }
            """;

        var result = NcCompiler.Compile(source, "V");
        Assert(result.Success, result.DiagnosticsText);
        Assert(result.Source.Contains("SetPrivate(\"hp\"", StringComparison.Ordinal), "private assignment");
        Assert(result.Source.Contains("SetPublic(\"score\"", StringComparison.Ordinal), "public assignment");
    }

    private static void Functions()
    {
        var source = """
            func heal(amount) {
                hp.public += amount;
                return hp.public;
            }

            on_start {
                heal(5);
            }
            """;

        var result = NcCompiler.Compile(source, "F");
        Assert(result.Success, result.DiagnosticsText);
        Assert(result.Source.Contains("private NcValue heal(NcValue amount)"), "function signature");
        Assert(result.Source.Contains("return Public("), "return statement");
    }

    private static void InvalidCode()
    {
        var result = NcCompiler.Compile("on_start { transform( }", "Bad");
        Assert(!result.Success, "invalid code must not compile");
        Assert(result.Diagnostics.Count > 0, "at least one diagnostic");
        Assert(result.Diagnostics.All(d => d.Line > 0), "diagnostics carry a line");
    }

    private static void UnclosedBlock()
    {
        var result = NcCompiler.Compile("on_start { console(\"x\");", "Bad");
        Assert(!result.Success, "unclosed block must fail");
        Assert(result.Diagnostics.Any(d => d.Code == "NC0202"), "unterminated block code");
    }

    private static void UnknownSection()
    {
        var result = NcCompiler.Compile("whatever { }", "Bad");
        Assert(!result.Success, "unknown section must fail");
        Assert(result.Diagnostics.Any(d => d.Code == "NC0100"), "unknown section code");
    }
}
