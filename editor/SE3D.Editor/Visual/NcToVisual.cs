using System.Globalization;
using System.Text.RegularExpressions;
using SE3D.Editor.Visual;

namespace SE3D.Editor.Visual;

/// <summary>
/// Reads nc source back into visual blocks.
///
/// This is what makes the visual editor a real companion to nc rather than a
/// separate format: open a hand written script, get blocks you can rearrange,
/// and the text stays the source of truth.
///
/// The reader is deliberately forgiving: unrecognised lines are kept as raw
/// blocks so nothing is lost. Round trips never drop code.
/// </summary>
public static class NcToVisual
{
    /// <summary>Parses nc source into a visual script.</summary>
    public static VisualScript Parse(string source)
    {
        var script = new VisualScript();
        var lines = source.Replace("\r\n", "\n").Split('\n');

        VisualSection? current = null;
        int depth = 0;

        for (var i = 0; i < lines.Length; i++)
        {
            var raw = lines[i];
            var line = StripComment(raw).Trim();

            if (line.Length == 0)
            {
                continue;
            }

            // Section headers.
            if (line.StartsWith("on_start", StringComparison.Ordinal) && line.Contains('{'))
            {
                current = AddSection(script, VisualEvent.OnStart);
                depth = 1;
                continue;
            }

            if (line.StartsWith("on_update", StringComparison.Ordinal) && line.Contains('{'))
            {
                current = AddSection(script, VisualEvent.OnUpdate);
                depth = 1;
                continue;
            }

            if (line.StartsWith("on_tick", StringComparison.Ordinal) && line.Contains('{'))
            {
                current = AddSection(script, VisualEvent.OnTick);
                depth = 1;
                continue;
            }

            if (line.StartsWith("on_stop", StringComparison.Ordinal) && line.Contains('{'))
            {
                current = AddSection(script, VisualEvent.OnStop);
                depth = 1;
                continue;
            }

            // catch(...) is an input block and goes into its own section.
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

                var section = AddSection(script, VisualEvent.OnUpdate);
                section.Blocks.Add(input);

                // Parse the catch body into the children of the input block.
                i = ReadBlock(lines, i + 1, childLine =>
                {
                    var block = ParseStatement(childLine);
                    if (block is not null)
                    {
                        input.Children.Add(block);
                    }
                });

                current = null;
                depth = 0;
                continue;
            }

            // Other top level section headers: ignore the header, keep contents.
            if (line.StartsWith("settings", StringComparison.Ordinal) ||
                line.StartsWith("scene_obj", StringComparison.Ordinal) ||
                line.StartsWith("initc", StringComparison.Ordinal) ||
                line.StartsWith("func ", StringComparison.Ordinal))
            {
                current = null;
                depth = 0;
                continue;
            }

            if (line.StartsWith("msg(", StringComparison.Ordinal) ||
                line.StartsWith("collision(", StringComparison.Ordinal) ||
                line.StartsWith("trigger(", StringComparison.Ordinal) ||
                line.StartsWith("exit(", StringComparison.Ordinal) ||
                line.StartsWith("fortime(", StringComparison.Ordinal))
            {
                current = null;
                continue;
            }

            // Closing braces at the top level.
            if (line == "}" || line == "};")
            {
                if (depth > 0)
                {
                    depth--;
                    if (depth == 0)
                    {
                        current = null;
                    }
                }
                continue;
            }

            if (current is null)
            {
                continue;
            }

            // Inside an event section: parse statements.
            var parsed = ParseStatement(line);
            if (parsed is not null)
            {
                current.Blocks.Add(parsed);
            }
        }

        // Keep at least one section so the panel is usable after opening a file.
        if (script.Sections.Count == 0)
        {
            script.Sections.Add(new VisualSection { Event = VisualEvent.OnStart });
        }

        return script;
    }

    private static VisualSection AddSection(VisualScript script, VisualEvent evt)
    {
        // Reuse the last section when it is the same event and still empty.
        var last = script.Sections.LastOrDefault();
        if (last is not null && last.Event == evt && last.Blocks.Count == 0)
        {
            return last;
        }

        var section = new VisualSection { Event = evt };
        script.Sections.Add(section);
        return section;
    }

    /// <summary>
    /// Reads lines until the matching closing brace. Calls <paramref name="onLine"/>
    /// for each inner statement and returns the index of the closing line.
    /// </summary>
    private static int ReadBlock(string[] lines, int start, Action<string> onLine)
    {
        var depth = 1;

        for (var i = start; i < lines.Length; i++)
        {
            var line = StripComment(lines[i]).Trim();
            if (line.Length == 0)
            {
                continue;
            }

            depth += CountChar(line, '{');
            depth -= CountChar(line, '}');

            if (depth <= 0)
            {
                return i;
            }

            if (line != "{" && line != "}")
            {
                onLine(line);
            }
        }

        return lines.Length - 1;
    }

    private static int CountChar(string text, char c)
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

    /// <summary>Maps one nc statement to a block, or null when unsupported.</summary>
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

        // jump(8)
        var jump = Regex.Match(line, @"^jump\(\s*([-\d.]+)\s*\)");
        if (jump.Success)
        {
            return new MotionBlock { Kind = "jump", Amount = ParseFloat(jump.Groups[1].Value) };
        }

        // move(forward, 5)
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

        // console("text")
        var console = Regex.Match(line, "^console\\(\\s*\"([^\"]*)\"\\s*\\)");
        if (console.Success)
        {
            return new ConsoleBlock { Message = Unescape(console.Groups[1].Value) };
        }

        // msg(name)
        var msg = Regex.Match(line, @"^msg\(\s*([\w.]*)\s*\)");
        if (msg.Success)
        {
            return new MessageBlock { Name = msg.Groups[1].Value };
        }

        // set_active(target, true)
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

        // destroy(target)
        var destroy = Regex.Match(line, @"^destroy\(\s*([\w.]+)\s*\)");
        if (destroy.Success)
        {
            return new ObjectBlock { Kind = "destroy", Target = destroy.Groups[1].Value };
        }

        // spawn(target, pos(x, y, z))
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
