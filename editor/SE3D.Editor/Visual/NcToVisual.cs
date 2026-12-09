using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;
using SE3D.Editor.Visual;

namespace SE3D.Editor.Visual;

/// <summary>
/// Reads nc source back into visual blocks, preserving nesting.
///
/// This keeps the visual editor a real companion to nc: open a hand written
/// script, get a Scratch-like tree you can rearrange, and the text stays the
/// source of truth. Unknown lines are dropped from the tree but the original
/// file is never modified by opening it.
/// </summary>
public static class NcToVisual
{
    public static VisualScript Parse(string source)
    {
        var script = new VisualScript();
        var lines = Normalise(source);

        var index = 0;
        while (index < lines.Count)
        {
            var line = lines[index];

            if (TrySectionHeader(line, out var evt))
            {
                var section = new VisualSection { Event = evt };
                script.Sections.Add(section);
                index = ParseNestedBody(lines, index + 1, section.Blocks);
                continue;
            }

            var catchMatch = Regex.Match(line,
                @"^catch\(\s*on_(btn|mouse)\(\s*([^,]+?)\s*,\s*([^)]+?)\s*\)\s*\)\s*\{");
            if (catchMatch.Success)
            {
                var input = new InputBlock
                {
                    Source = catchMatch.Groups[1].Value == "mouse"
                        ? InputSource.Mouse
                        : InputSource.Keyboard,
                    Key = catchMatch.Groups[2].Value.Trim(),
                    Kind = catchMatch.Groups[3].Value.Trim(),
                };

                var section = new VisualSection { Event = VisualEvent.OnUpdate };
                section.Blocks.Add(input);
                script.Sections.Add(section);

                // The header line already opened the block, so parse body lines
                // starting from the next one with depth 1.
                index = ParseNestedBody(lines, index + 1, input.Children);
                continue;
            }

            // Skip settings, scene_obj, initc, func headers and their bodies.
            if (StartsSectionBody(line))
            {
                index = SkipBlock(lines, index + 1);
                continue;
            }

            index++;
        }

        if (script.Sections.Count == 0)
        {
            script.Sections.Add(new VisualSection { Event = VisualEvent.OnStart });
        }

        return script;
    }

    /// <summary>Strips comments and blank lines, keeps the rest verbatim.</summary>
    private static List<string> Normalise(string source)
    {
        var result = new List<string>();

        foreach (var raw in source.Replace("\r\n", "\n").Split('\n'))
        {
            var line = StripComment(raw).TrimEnd();
            if (line.Trim().Length > 0)
            {
                result.Add(line.Trim());
            }
        }

        return result;
    }

    private static bool TrySectionHeader(string line, out VisualEvent evt)
    {
        evt = VisualEvent.OnUpdate;

        if (!line.Contains('{'))
        {
            return false;
        }

        if (line.StartsWith("on_start", StringComparison.Ordinal)) { evt = VisualEvent.OnStart; return true; }
        if (line.StartsWith("on_update", StringComparison.Ordinal)) { evt = VisualEvent.OnUpdate; return true; }
        if (line.StartsWith("on_tick", StringComparison.Ordinal)) { evt = VisualEvent.OnTick; return true; }
        if (line.StartsWith("on_stop", StringComparison.Ordinal)) { evt = VisualEvent.OnStop; return true; }

        return false;
    }

    private static bool StartsSectionBody(string line)
    {
        return line.StartsWith("settings", StringComparison.Ordinal) ||
               line.StartsWith("scene_obj", StringComparison.Ordinal) ||
               line.StartsWith("initc", StringComparison.Ordinal) ||
               line.StartsWith("func ", StringComparison.Ordinal) ||
               line.StartsWith("settings {", StringComparison.Ordinal);
    }

    /// <summary>
    /// Parses statements until the matching closing brace. Returns the index of
    /// the line after the closing brace.
    /// </summary>
    private static int ParseBlock(List<string> lines, int start, ObservableCollection<VisualBlock> target)
    {
        var depth = 1;
        var index = start;

        while (index < lines.Count)
        {
            var line = lines[index];

            depth += Count(line, '{');
            depth -= Count(line, '}');

            if (depth <= 0)
            {
                return index + 1;
            }

            // Nested control flow: if / loop / for_each.
            var ifMatch = Regex.Match(line, @"^if\s*\((.*?)\)\s*\{");
            if (ifMatch.Success)
            {
                var block = new IfBlock { Condition = ifMatch.Groups[1].Value.Trim() };
                target.Add(block);
                index = ParseNestedBody(lines, index + 1, block.Children);
                continue;
            }

            var elifMatch = Regex.Match(line, @"^elif\s*\((.*?)\)\s*\{");
            if (elifMatch.Success)
            {
                // Attach the elif branch to the last if block.
                var ifBlock = target.OfType<IfBlock>().LastOrDefault();
                if (ifBlock is not null)
                {
                    ifBlock.ElseCondition = elifMatch.Groups[1].Value.Trim();
                    index = ParseNestedBody(lines, index + 1, ifBlock.ElseChildren);
                    continue;
                }
                index = SkipBlock(lines, index + 1);
                continue;
            }

            var loopMatch = Regex.Match(line, @"^loop\s*\(\s*(\d+)\s*\)\s*\{");
            if (loopMatch.Success)
            {
                var block = new LoopBlock
                {
                    Count = int.Parse(loopMatch.Groups[1].Value, CultureInfo.InvariantCulture),
                };
                target.Add(block);
                index = ParseNestedBody(lines, index + 1, block.Children);
                continue;
            }

            var eachMatch = Regex.Match(line, @"^for_each\s*\(\s*([^)]+?)\s*\)\s*\{");
            if (eachMatch.Success)
            {
                var block = new ForEachBlock { Tag = eachMatch.Groups[1].Value.Trim() };
                target.Add(block);
                index = ParseNestedBody(lines, index + 1, block.Children);
                continue;
            }

            // Plain statements.
            var parsed = ParseStatement(line);
            if (parsed is not null)
            {
                target.Add(parsed);
            }

            index++;
        }

        return index;
    }

    /// <summary>
    /// Parses a block body whose opening brace was already consumed by the
    /// caller. Uses the same nested control flow handling as ParseBlock.
    /// </summary>
    private static int ParseNestedBody(List<string> lines, int start,
        ObservableCollection<VisualBlock> target)
    {
        var index = start;

        while (index < lines.Count)
        {
            var line = lines[index];

            // A closing brace at this level ends the block.
            if (line.StartsWith('}'))
            {
                return index + 1;
            }

            // Nested control flow: the recursion consumes its own closing brace,
            // so the brace of the header line is not counted here.
            var ifMatch = Regex.Match(line, @"^if\s*\((.*?)\)\s*\{");
            if (ifMatch.Success)
            {
                var block = new IfBlock { Condition = ifMatch.Groups[1].Value.Trim() };
                target.Add(block);
                index = ParseNestedBody(lines, index + 1, block.Children);
                continue;
            }

            var elifMatch = Regex.Match(line, @"^elif\s*\((.*?)\)\s*\{");
            if (elifMatch.Success)
            {
                var ifBlock = target.OfType<IfBlock>().LastOrDefault();
                if (ifBlock is not null)
                {
                    ifBlock.ElseCondition = elifMatch.Groups[1].Value.Trim();
                    index = ParseNestedBody(lines, index + 1, ifBlock.ElseChildren);
                    continue;
                }
                index = SkipBlock(lines, index + 1);
                continue;
            }

            var loopMatch = Regex.Match(line, @"^loop\s*\(\s*(\d+)\s*\)\s*\{");
            if (loopMatch.Success)
            {
                var block = new LoopBlock
                {
                    Count = int.Parse(loopMatch.Groups[1].Value, CultureInfo.InvariantCulture),
                };
                target.Add(block);
                index = ParseNestedBody(lines, index + 1, block.Children);
                continue;
            }

            var eachMatch = Regex.Match(line, @"^for_each\s*\(\s*([^)]+?)\s*\)\s*\{");
            if (eachMatch.Success)
            {
                var block = new ForEachBlock { Tag = eachMatch.Groups[1].Value.Trim() };
                target.Add(block);
                index = ParseNestedBody(lines, index + 1, block.Children);
                continue;
            }

            var parsed = ParseStatement(line);
            if (parsed is not null)
            {
                target.Add(parsed);
            }

            index++;
        }

        return index;
    }

    /// <summary>Skips a block body, returning the line after its closing brace.</summary>
    private static int SkipBlock(List<string> lines, int start)
    {
        var depth = 1;
        for (var i = start; i < lines.Count; ++i)
        {
            depth += Count(lines[i], '{');
            depth -= Count(lines[i], '}');
            if (depth <= 0)
            {
                return i + 1;
            }
        }
        return lines.Count;
    }

    private static int Count(string text, char c)
    {
        var count = 0;
        foreach (var ch in text)
        {
            if (ch == c)
            {
                count++;
            }
        }
        return count;
    }

    private static string StripComment(string line)
    {
        var index = line.IndexOf("//", StringComparison.Ordinal);
        return index >= 0 ? line[..index] : line;
    }

    private static VisualBlock? ParseStatement(string line)
    {
        line = line.Trim().TrimEnd(';').Trim();

        // transform(move.out, pos(0, 0, 1))
        var transform = Regex.Match(line,
            @"^transform\(\s*(static|move)(?:\.(out|self))?\s*,\s*pos\(\s*([-\d.]+)\s*,\s*([-\d.]+)\s*,\s*([-\d.]+)\s*\)\s*\)");
        if (transform.Success)
        {
            return new TransformBlock
            {
                Relative = transform.Groups[1].Value == "move",
                Local = transform.Groups[2].Value == "self",
                X = ParseFloat(transform.Groups[3].Value),
                Y = ParseFloat(transform.Groups[4].Value),
                Z = ParseFloat(transform.Groups[5].Value),
            };
        }

        var jump = Regex.Match(line, @"^jump\(\s*([-\d.]+)\s*\)");
        if (jump.Success)
        {
            return new MotionBlock { Kind = "jump", Amount = ParseFloat(jump.Groups[1].Value) };
        }

        var move = Regex.Match(line, @"^move\(\s*(\w+)\s*,\s*([-\d.]+)\s*\)");
        if (move.Success)
        {
            return new MotionBlock
            {
                Kind = "move",
                Direction = move.Groups[1].Value,
                Amount = ParseFloat(move.Groups[2].Value),
            };
        }

        var console = Regex.Match(line, "^console\\(\\s*\"([^\"]*)\"\\s*\\)");
        if (console.Success)
        {
            return new ConsoleBlock { Message = Unescape(console.Groups[1].Value) };
        }

        var msg = Regex.Match(line, @"^msg\(\s*([\w.]*)\s*\)");
        if (msg.Success)
        {
            return new MessageBlock { Name = msg.Groups[1].Value };
        }

        var setActive = Regex.Match(line, @"^set_active\(\s*([\w.]+)\s*,\s*(true|false)\s*\)");
        if (setActive.Success)
        {
            return new ObjectBlock
            {
                Kind = "set_active",
                Target = setActive.Groups[1].Value,
                Active = setActive.Groups[2].Value == "true",
            };
        }

        var destroy = Regex.Match(line, @"^destroy\(\s*([\w.]+)\s*\)");
        if (destroy.Success)
        {
            return new ObjectBlock { Kind = "destroy", Target = destroy.Groups[1].Value };
        }

        var spawn = Regex.Match(line, @"^spawn\(\s*([\w.]+)");
        if (spawn.Success)
        {
            return new ObjectBlock { Kind = "spawn", Target = spawn.Groups[1].Value };
        }

        return null;
    }

    private static float ParseFloat(string text)
        => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : 0f;

    private static string Unescape(string text)
        => text.Replace("\\\"", "\"").Replace("\\\\", "\\");
}
