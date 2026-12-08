// Verifies that the visual editor produces valid nc.
using SE3D.Editor.Visual;
using SE3D.Nc;

var script = new VisualScript { ClassName = "VisualDemo" };

var start = new VisualSection { Event = VisualEvent.OnStart };
start.Blocks.Add(new ConsoleBlock { Message = "hello from the visual editor" });
script.Sections.Add(start);

var update = new VisualSection { Event = VisualEvent.OnUpdate };
update.Blocks.Add(new TransformBlock { X = 0, Y = 0, Z = 1, Relative = true, Local = false });
update.Blocks.Add(new InputBlock { Key = "kb.Space", Kind = "click" });
script.Sections.Add(update);

var nc = script.ToNc();

Console.WriteLine("--- generated nc ---");
Console.WriteLine(nc);

// The generated text must compile with the real nc compiler.
var result = NcCompiler.Compile(nc, "VisualDemo");
if (!result.Success)
{
    Console.WriteLine("FAIL: generated nc does not compile");
    Console.WriteLine(result.DiagnosticsText);
    return 1;
}

Console.WriteLine("--- generated C# (excerpt) ---");
Console.WriteLine(string.Join("\n", result.Source.Split('\n').Take(30)));

if (!result.Source.Contains("Transform(TransformMode.Move, CoordSpace.Out"))
{
    Console.WriteLine("FAIL: transform block did not reach C#");
    return 1;
}

Console.WriteLine();
Console.WriteLine("OK: visual blocks produce valid nc that compiles");
return 0;
