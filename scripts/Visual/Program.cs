// Verifies the visual editor both ways:
//   blocks -> nc        (generation)
//   nc -> blocks -> nc  (round trip, nothing lost)
using SE3D.Editor.Visual;
using SE3D.Nc;

var failures = 0;

void Check(bool condition, string message)
{
    if (condition)
    {
        Console.WriteLine($"  ok   {message}");
    }
    else
    {
        failures++;
        Console.WriteLine($"  FAIL {message}");
    }
}

// --- 1. blocks to nc -------------------------------------------------------

var script = new VisualScript { ClassName = "VisualDemo" };

var start = new VisualSection { Event = VisualEvent.OnStart };
start.Blocks.Add(new ConsoleBlock { Message = "hello from the visual editor" });
script.Sections.Add(start);

var update = new VisualSection { Event = VisualEvent.OnUpdate };
update.Blocks.Add(new TransformBlock { X = 0, Y = 0, Z = 1, Relative = true });
update.Blocks.Add(new InputBlock { Key = "kb.Space", Kind = "click" });
script.Sections.Add(update);

var generated = script.ToNc();
Console.WriteLine("--- generated nc ---");
Console.WriteLine(generated);

var compiled = NcCompiler.Compile(generated, "VisualDemo");
Check(compiled.Success, "generated nc compiles");
if (!compiled.Success)
{
    Console.WriteLine(compiled.DiagnosticsText);
}
Check(compiled.Source.Contains("Transform(TransformMode.Move, CoordSpace.Out"),
    "transform block reaches C#");

// --- 2. nc back to blocks --------------------------------------------------

var parsed = NcToVisual.Parse(generated);
Check(parsed.Sections.Count >= 2, $"parsed {parsed.Sections.Count} sections");

var allBlocks = parsed.Sections.SelectMany(s => s.Blocks).ToList();
Check(allBlocks.OfType<ConsoleBlock>().Any(), "console block recovered");
Check(allBlocks.OfType<TransformBlock>().Any(), "transform block recovered");
Check(allBlocks.OfType<InputBlock>().Any(), "input block recovered");

var transform = allBlocks.OfType<TransformBlock>().FirstOrDefault();
Check(transform is not null && Math.Abs(transform.Z - 1f) < 0.001f && transform.Relative,
    "transform values recovered");

// --- 3. round trip is stable ----------------------------------------------

var regenerated = parsed.ToNc();
var recompiled = NcCompiler.Compile(regenerated, "VisualDemo");
Check(recompiled.Success, "round tripped nc compiles");

Check(regenerated.Contains("console(\"hello from the visual editor\")"),
    "console text preserved");
Check(regenerated.Contains("transform(move.out, pos(0, 0, 1))"),
    "transform preserved");
Check(regenerated.Contains("catch(on_btn(kb.Space, click))"),
    "input trigger preserved");

// --- 4. hand written script ----------------------------------------------

Console.WriteLine();
Console.WriteLine("--- parsing a hand written script ---");
var handWritten = File.ReadAllText("examples/Player.nc");
var fromHand = NcToVisual.Parse(handWritten);
var handBlocks = fromHand.Sections.SelectMany(s => s.Blocks).ToList();
Console.WriteLine($"  sections={fromHand.Sections.Count} blocks={handBlocks.Count}");
Check(fromHand.Sections.Count > 0, "hand written script yields sections");
Check(handBlocks.OfType<InputBlock>().Any(), "hand written input blocks recognised");

var fromHandNc = fromHand.ToNc();
var fromHandCompiled = NcCompiler.Compile(fromHandNc, "Player");
Check(fromHandCompiled.Success, "rebuilt hand written script compiles");

Console.WriteLine();
if (failures == 0)
{
    Console.WriteLine("all visual editor checks passed");
    return 0;
}

Console.WriteLine($"{failures} check(s) failed");
return 1;
