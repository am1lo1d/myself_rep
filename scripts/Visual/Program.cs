// Verifies the visual editor both ways, including nesting:
//   blocks -> nc        (generation)
//   nc -> blocks -> nc  (round trip, structure preserved)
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

// --- 1. nested blocks to nc -----------------------------------------------

var script = new VisualScript { ClassName = "Nesting" };

var start = new VisualSection { Event = VisualEvent.OnStart };
start.Blocks.Add(new ConsoleBlock { Message = "go" });
script.Sections.Add(start);

var update = new VisualSection { Event = VisualEvent.OnUpdate };

var ifBlock = new IfBlock { Condition = "score.public >= 5" };
ifBlock.Children.Add(new ConsoleBlock { Message = "victory" });
ifBlock.ElseChildren.Add(new ConsoleBlock { Message = "keep going" });
ifBlock.ElseCondition = "score.public >= 3";
update.Blocks.Add(ifBlock);

var loop = new LoopBlock { Count = 3 };
loop.Children.Add(new TransformBlock { X = 0, Y = 0, Z = 1, Relative = true });
update.Blocks.Add(loop);

var each = new ForEachBlock { Tag = "tag.enemy" };
each.Children.Add(new ObjectBlock { Kind = "destroy", Target = "self" });
update.Blocks.Add(each);

var input = new InputBlock { Key = "kb.Space", Kind = "click" };
input.Children.Add(new MotionBlock { Kind = "jump", Amount = 8 });
update.Blocks.Add(input);

script.Sections.Add(update);

var generated = script.ToNc();
Console.WriteLine("--- generated nc ---");
Console.WriteLine(generated);

Check(generated.Contains("if (score.public >= 5)"), "if header emitted");
Check(generated.Contains("elif (score.public >= 3)"), "elif header emitted");
Check(generated.Contains("loop(3)"), "loop emitted");
Check(generated.Contains("for_each(tag.enemy)"), "for_each emitted");
Check(generated.Contains("console(\"victory\")"), "nested then body emitted");
Check(generated.Contains("console(\"keep going\")"), "nested elif body emitted");

var compiled = NcCompiler.Compile(generated, "Nesting");
Check(compiled.Success, "nested nc compiles");
if (!compiled.Success)
{
    Console.WriteLine(compiled.DiagnosticsText);
}

// --- 2. parse back and check nesting survives ------------------------------

var parsed = NcToVisual.Parse(generated);
var allBlocks = parsed.Sections.SelectMany(s => AllBlocks(s.Blocks)).ToList();

var parsedIf = allBlocks.OfType<IfBlock>().FirstOrDefault();
Check(parsedIf is not null, "if block recovered");
Check(parsedIf?.Children.Count == 1, "if children recovered");
Check(parsedIf?.ElseChildren.Count == 1, "elif children recovered");
Check(parsedIf?.ElseCondition == "score.public >= 3", "elif condition recovered");

var parsedLoop = allBlocks.OfType<LoopBlock>().FirstOrDefault();
Check(parsedLoop is not null && parsedLoop.Count == 3, "loop count recovered");
Check(parsedLoop?.Children.Count == 1, "loop children recovered");

var parsedEach = allBlocks.OfType<ForEachBlock>().FirstOrDefault();
Check(parsedEach?.Tag == "tag.enemy", "for_each tag recovered");
Check(parsedEach?.Children.Count == 1, "for_each children recovered");

var parsedInput = allBlocks.OfType<InputBlock>().FirstOrDefault();
Check(parsedInput?.Children.Count == 1, "input children recovered");

// --- 3. round trip compiles ----------------------------------------------

var regenerated = parsed.ToNc();
var recompiled = NcCompiler.Compile(regenerated, "Nesting");
Check(recompiled.Success, "round tripped nested nc compiles");
Check(regenerated.Contains("loop(3)"), "loop preserved");
Check(regenerated.Contains("if (score.public >= 5)"), "if preserved");

Console.WriteLine();
if (failures == 0)
{
    Console.WriteLine("all visual editor checks passed");
    return 0;
}

Console.WriteLine($"{failures} check(s) failed");
return 1;

static IEnumerable<VisualBlock> AllBlocks(IEnumerable<VisualBlock> blocks)
{
    foreach (var block in blocks)
    {
        yield return block;

        foreach (var nested in AllBlocks(block.Children))
        {
            yield return nested;
        }

        if (block is IfBlock ifBlock)
        {
            foreach (var nested in AllBlocks(ifBlock.ElseChildren))
            {
                yield return nested;
            }
        }
    }
}
