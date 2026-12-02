using SE3D.Nc;

// se3dnc - command line front end for the nc language.
//
//   se3dnc build <file.nc> [--out <file.g.cs>]
//   se3dnc check <file.nc>
//   se3dnc tokens <file.nc>

// nc sources are UTF-8; make sure Russian comments and string literals survive
// the round trip and the console can print them.
Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.InputEncoding = System.Text.Encoding.UTF8;

if (args.Length < 2)
{
    PrintUsage();
    return 1;
}

var command = args[0];
var path = args[1];

if (!File.Exists(path))
{
    Console.Error.WriteLine($"error: file not found: {path}");
    return 2;
}

var source = File.ReadAllText(path);
var className = Path.GetFileNameWithoutExtension(path);

switch (command)
{
    case "check":
    {
        var result = NcCompiler.Compile(source, className);
        if (!result.Success)
        {
            Console.Error.WriteLine(FormatDiagnostics(path, result));
            return 1;
        }
        Console.WriteLine($"{path}: ok");
        return 0;
    }

    case "build":
    {
        var result = NcCompiler.Compile(source, className);
        if (!result.Success)
        {
            Console.Error.WriteLine(FormatDiagnostics(path, result));
            return 1;
        }

        var outputPath = GetOption(args, "--out")
                         ?? Path.ChangeExtension(path, ".g.cs");

        File.WriteAllText(outputPath, result.Source, new System.Text.UTF8Encoding(false));
        Console.WriteLine($"{path} -> {outputPath}");
        return 0;
    }

    case "tokens":
    {
        var lexer = new Lexer(source);
        foreach (var token in lexer.Tokenize())
        {
            Console.WriteLine($"{token.Line,4}:{token.Column,-4} {token.Kind,-10} {token.Text}");
        }
        return 0;
    }

    default:
        PrintUsage();
        return 1;
}

static string? GetOption(string[] arguments, string name)
{
    for (var i = 0; i < arguments.Length - 1; i++)
    {
        if (arguments[i] == name)
        {
            return arguments[i + 1];
        }
    }
    return null;
}

static string FormatDiagnostics(string path, NcCompileResult result)
{
    var lines = result.Diagnostics
        .Select(d => $"{path}:{d.Line}:{d.Column}: {d}");
    return string.Join("\n", lines);
}

static void PrintUsage()
{
    Console.WriteLine("""
        se3dnc - the SE3D script language compiler

        usage:
          se3dnc build <file.nc> [--out <file.g.cs>]   compile to C#
          se3dnc check <file.nc>                       validate only
          se3dnc tokens <file.nc>                      dump lexer tokens
        """);
}
