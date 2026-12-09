using System.Collections.ObjectModel;
using System.Text;
using SE3D.Editor.Models;

namespace SE3D.Editor.Visual;

/// <summary>
/// One building block of a visual script.
///
/// Blocks nest like Scratch: an "if", a "loop" or an input handler holds its own
/// list of child blocks. Every block still writes itself as plain nc, so the
/// generated text remains the single source of truth.
/// </summary>
public abstract class VisualBlock : ObservableObject
{
    private bool _isEnabled = true;

    public bool IsEnabled
    {
        get => _isEnabled;
        set => Set(ref _isEnabled, value);
    }

    /// <summary>Human readable label shown on the block.</summary>
    public abstract string Title { get; }

    /// <summary>Short hint under the title, usually the nc construct.</summary>
    public virtual string? Subtitle => null;

    /// <summary>Blocks nested inside this one, Scratch style.</summary>
    public ObservableCollection<VisualBlock> Children { get; } = new();

    /// <summary>True when this block can hold child blocks.</summary>
    public virtual bool CanNest => false;

    /// <summary>Emits the nc lines for this block, including its children.</summary>
    public abstract void WriteNc(StringBuilder output, int indent);

    /// <summary>Editable fields, declared by each block.</summary>
    public virtual IReadOnlyList<VisualField> Fields => Array.Empty<VisualField>();

    protected void RefreshTitle() => OnPropertyChanged(nameof(Title));

    /// <summary>Writes the children one level deeper.</summary>
    protected void WriteChildren(StringBuilder output, int indent, string emptyComment)
    {
        var any = false;
        foreach (var child in Children.Where(c => c.IsEnabled))
        {
            child.WriteNc(output, indent);
            any = true;
        }

        if (!any)
        {
            output.AppendLine($"{Pad(indent)}// {emptyComment}");
        }
    }

    public static string Pad(int indent) => new(' ', indent * 4);
}

/// <summary>Standard event headers a block can hang under.</summary>
public enum VisualEvent
{
    OnStart,
    OnUpdate,
    OnTick,
    OnStop,
}

public static class VisualEvents
{
    public static string ToNc(this VisualEvent evt) => evt switch
    {
        VisualEvent.OnStart => "on_start",
        VisualEvent.OnUpdate => "on_update",
        VisualEvent.OnTick => "on_tick",
        VisualEvent.OnStop => "on_stop",
        _ => "on_update",
    };

    public static string ToLabel(this VisualEvent evt) => evt switch
    {
        VisualEvent.OnStart => "When the object starts",
        VisualEvent.OnUpdate => "Every frame",
        VisualEvent.OnTick => "Every tick",
        VisualEvent.OnStop => "When it stops",
        _ => "Every frame",
    };
}

/// <summary>
/// <c>if (condition) { ... } elif (...) { ... } else { ... }</c>.
/// Children are the "then" branch, Scratch style.
/// </summary>
public sealed class IfBlock : VisualBlock
{
    private string _condition = "score.public >= 5";
    private string _elseCondition = string.Empty;

    public string Condition
    {
        get => _condition;
        set { if (Set(ref _condition, value)) RefreshTitle(); }
    }

    /// <summary>When set, adds an elif branch with its own child list.</summary>
    public string ElseCondition
    {
        get => _elseCondition;
        set { if (Set(ref _elseCondition, value)) RefreshTitle(); }
    }

    public override string Title => $"If {_condition}";
    public override string? Subtitle => string.IsNullOrWhiteSpace(_elseCondition)
        ? "if / else"
        : $"if / elif ({_elseCondition})";

    public override bool CanNest => true;

    /// <summary>Children of the elif branch, when one is configured.</summary>
    public ObservableCollection<VisualBlock> ElseChildren { get; } = new();

    public override IReadOnlyList<VisualField> Fields => new[]
    {
        VisualField.Text("If", () => _condition, v => Condition = v),
        VisualField.Text("Elif", () => _elseCondition, v => ElseCondition = v),
    };

    public override void WriteNc(StringBuilder output, int indent)
    {
        output.AppendLine($"{Pad(indent)}if ({_condition}) {{");
        WriteChildren(output, indent + 1, "then");
        output.AppendLine($"{Pad(indent)}}}");

        if (!string.IsNullOrWhiteSpace(_elseCondition))
        {
            output.AppendLine($"{Pad(indent)}elif ({_elseCondition}) {{");
            var any = ElseChildren.Where(c => c.IsEnabled).ToList();
            if (any.Count == 0)
            {
                output.AppendLine($"{Pad(indent + 1)}// elif");
            }
            foreach (var child in any)
            {
                child.WriteNc(output, indent + 1);
            }
            output.AppendLine($"{Pad(indent)}}}");
        }
    }
}

/// <summary><c>loop(n) { ... }</c> with nested children.</summary>
public sealed class LoopBlock : VisualBlock
{
    private int _count = 5;

    public int Count
    {
        get => _count;
        set { if (Set(ref _count, value)) RefreshTitle(); }
    }

    public override string Title => $"Repeat {_count} times";
    public override string? Subtitle => "loop";
    public override bool CanNest => true;

    public override IReadOnlyList<VisualField> Fields => new[]
    {
        VisualField.Number("Times", () => _count, v => Count = Math.Max(0, (int)v), "0"),
    };

    public override void WriteNc(StringBuilder output, int indent)
    {
        output.AppendLine($"{Pad(indent)}loop({_count}) {{");
        WriteChildren(output, indent + 1, "repeat");
        output.AppendLine($"{Pad(indent)}}}");
    }
}

/// <summary><c>for_each(tag.x) { ... }</c> over every object with a tag.</summary>
public sealed class ForEachBlock : VisualBlock
{
    private string _tag = "tag.enemy";

    public string Tag
    {
        get => _tag;
        set { if (Set(ref _tag, value)) RefreshTitle(); }
    }

    public override string Title => $"For each {_tag}";
    public override string? Subtitle => "for_each";
    public override bool CanNest => true;

    public override IReadOnlyList<VisualField> Fields => new[]
    {
        VisualField.Text("Tag", () => _tag, v => Tag = v),
    };

    public override void WriteNc(StringBuilder output, int indent)
    {
        output.AppendLine($"{Pad(indent)}for_each({_tag}) {{");
        WriteChildren(output, indent + 1, "each object");
        output.AppendLine($"{Pad(indent)}}}");
    }
}

/// <summary>
/// <c>catch(on_btn(kb.W, hold)) { ... }</c>. Input blocks are top level in nc,
/// so the section writer hoists them.
/// </summary>
public sealed class InputBlock : VisualBlock
{
    private string _key = "kb.W";
    private string _kind = "click";
    private InputSource _source = InputSource.Keyboard;

    public InputSource Source
    {
        get => _source;
        set
        {
            if (Set(ref _source, value))
            {
                _key = value == InputSource.Mouse ? "mouse.left" : "kb.W";
                OnPropertyChanged(nameof(Key));
                RefreshTitle();
            }
        }
    }

    public string Key
    {
        get => _key;
        set { if (Set(ref _key, value)) RefreshTitle(); }
    }

    /// <summary>click, hold or release.</summary>
    public string Kind
    {
        get => _kind;
        set { if (Set(ref _kind, value)) RefreshTitle(); }
    }

    public override string Title => $"When {_key} is {_kind}";
    public override string? Subtitle => "catch(...)";
    public override bool CanNest => true;

    public override IReadOnlyList<VisualField> Fields => new[]
    {
        VisualField.Choice("Source", new[] { "Keyboard", "Mouse" },
            () => _source.ToString(),
            v => Source = v == "Mouse" ? InputSource.Mouse : InputSource.Keyboard),
        VisualField.Text("Key", () => _key, v => Key = v),
        VisualField.Choice("Kind", new[] { "click", "hold", "release" },
            () => _kind, v => Kind = v),
    };

    public override void WriteNc(StringBuilder output, int indent)
    {
        var trigger = Source == InputSource.Mouse
            ? $"on_mouse({_key}, {_kind})"
            : $"on_btn({_key}, {_kind})";

        output.AppendLine($"{Pad(indent)}catch({trigger}) {{");
        WriteChildren(output, indent + 1, "on input");
        output.AppendLine($"{Pad(indent)}}}");
        output.AppendLine();
    }
}

public enum InputSource
{
    Keyboard,
    Mouse,
}

/// <summary><c>transform(mode.space, pos(x, y, z))</c>.</summary>
public sealed class TransformBlock : VisualBlock
{
    private float _x, _y, _z;
    private bool _relative;
    private bool _local;

    public float X { get => _x; set { if (Set(ref _x, value)) RefreshTitle(); } }
    public float Y { get => _y; set { if (Set(ref _y, value)) RefreshTitle(); } }
    public float Z { get => _z; set { if (Set(ref _z, value)) RefreshTitle(); } }

    /// <summary>true = move (add), false = static (set).</summary>
    public bool Relative
    {
        get => _relative;
        set { if (Set(ref _relative, value)) RefreshTitle(); }
    }

    /// <summary>true = local space, false = world space.</summary>
    public bool Local
    {
        get => _local;
        set { if (Set(ref _local, value)) RefreshTitle(); }
    }

    public override string Title =>
        $"{(Relative ? "Move" : "Set")} position ({_x:0.##}, {_y:0.##}, {_z:0.##})";

    public override string? Subtitle => Local ? "local space" : "world space";

    public override IReadOnlyList<VisualField> Fields => new[]
    {
        VisualField.Number("X", () => _x, v => X = v),
        VisualField.Number("Y", () => _y, v => Y = v),
        VisualField.Number("Z", () => _z, v => Z = v),
        VisualField.Toggle("Relative", () => _relative, v => Relative = v),
        VisualField.Toggle("Local", () => _local, v => Local = v),
    };

    public override void WriteNc(StringBuilder output, int indent)
    {
        var mode = Relative ? "move" : "static";
        var space = Local ? "self" : "out";
        output.AppendLine(
            $"{Pad(indent)}transform({mode}.{space}, pos({_x:0.###}, {_y:0.###}, {_z:0.###}));");
    }
}

/// <summary><c>jump(force)</c> or <c>move(direction, speed)</c>.</summary>
public sealed class MotionBlock : VisualBlock
{
    private string _kind = "jump";
    private string _direction = "forward";
    private float _amount = 8f;

    public string Kind
    {
        get => _kind;
        set { if (Set(ref _kind, value)) RefreshTitle(); }
    }

    public string Direction
    {
        get => _direction;
        set { if (Set(ref _direction, value)) RefreshTitle(); }
    }

    public float Amount
    {
        get => _amount;
        set { if (Set(ref _amount, value)) RefreshTitle(); }
    }

    public override string Title => _kind == "jump"
        ? $"Jump with force {_amount:0.##}"
        : $"Move {_direction} at {_amount:0.##} m/s";

    public override string? Subtitle => "motion";

    public override IReadOnlyList<VisualField> Fields => new[]
    {
        VisualField.Choice("Action", new[] { "jump", "move" }, () => _kind, v => Kind = v),
        VisualField.Choice("Direction",
            new[] { "forward", "backward", "left", "right", "up", "down" },
            () => _direction, v => Direction = v),
        VisualField.Number("Amount", () => _amount, v => Amount = v),
    };

    public override void WriteNc(StringBuilder output, int indent)
    {
        if (_kind == "jump")
        {
            output.AppendLine($"{Pad(indent)}jump({_amount:0.###});");
        }
        else
        {
            output.AppendLine($"{Pad(indent)}move({_direction}, {_amount:0.###});");
        }
    }
}

/// <summary><c>console("...")</c>.</summary>
public sealed class ConsoleBlock : VisualBlock
{
    private string _message = "hello";

    public string Message
    {
        get => _message;
        set { if (Set(ref _message, value)) RefreshTitle(); }
    }

    public override string Title => $"Print \"{_message}\"";
    public override string? Subtitle => "console";

    public override IReadOnlyList<VisualField> Fields => new[]
    {
        VisualField.Text("Message", () => _message, v => Message = v),
    };

    public override void WriteNc(StringBuilder output, int indent)
    {
        var escaped = _message.Replace("\\", "\\\\").Replace("\"", "\\\"");
        output.AppendLine($"{Pad(indent)}console(\"{escaped}\");");
    }
}

/// <summary><c>set_active</c>, <c>destroy</c> or <c>spawn</c>.</summary>
public sealed class ObjectBlock : VisualBlock
{
    private string _kind = "set_active";
    private string _target = "self";
    private bool _active = true;

    public string Kind
    {
        get => _kind;
        set { if (Set(ref _kind, value)) RefreshTitle(); }
    }

    public string Target
    {
        get => _target;
        set { if (Set(ref _target, value)) RefreshTitle(); }
    }

    public bool Active
    {
        get => _active;
        set { if (Set(ref _active, value)) RefreshTitle(); }
    }

    public override string Title => _kind switch
    {
        "destroy" => $"Destroy {_target}",
        "spawn" => $"Spawn {_target}",
        _ => $"{(_active ? "Show" : "Hide")} {_target}",
    };

    public override string? Subtitle => "object";

    public override IReadOnlyList<VisualField> Fields => new[]
    {
        VisualField.Choice("Action", new[] { "set_active", "destroy", "spawn" },
            () => _kind, v => Kind = v),
        VisualField.Text("Target", () => _target, v => Target = v),
        VisualField.Toggle("Active", () => _active, v => Active = v),
    };

    public override void WriteNc(StringBuilder output, int indent)
    {
        var pad = Pad(indent);
        switch (_kind)
        {
            case "destroy":
                output.AppendLine($"{pad}destroy({_target});");
                break;
            case "spawn":
                output.AppendLine($"{pad}spawn({_target}, pos(0, 0, 0));");
                break;
            default:
                output.AppendLine($"{pad}set_active({_target}, {(_active ? "true" : "false")});");
                break;
        }
    }
}

/// <summary><c>msg(name)</c> to talk to other scripts.</summary>
public sealed class MessageBlock : VisualBlock
{
    private string _name = "door_open";

    public string Name
    {
        get => _name;
        set { if (Set(ref _name, value)) RefreshTitle(); }
    }

    public override string Title => $"Send message {_name}";
    public override string? Subtitle => "msg";

    public override IReadOnlyList<VisualField> Fields => new[]
    {
        VisualField.Text("Name", () => _name, v => Name = v),
    };

    public override void WriteNc(StringBuilder output, int indent)
    {
        output.AppendLine($"{Pad(indent)}msg({_name});");
    }
}

/// <summary>
/// A visual program: an ordered list of sections, each an event plus a tree of
/// blocks. Produces valid nc that can be saved to the project like any other
/// script.
/// </summary>
public sealed class VisualScript : ObservableObject
{
    private string _className = "VisualScript";

    public string ClassName
    {
        get => _className;
        set => Set(ref _className, value);
    }

    public ObservableCollection<VisualSection> Sections { get; } = new();

    /// <summary>Renders the whole program as nc source.</summary>
    public string ToNc()
    {
        var output = new StringBuilder();

        output.AppendLine("// Generated by the SE3D visual editor.");
        output.AppendLine("// This is ordinary nc: open it, edit it, and it stays valid.");
        output.AppendLine();
        output.AppendLine("settings {");
        output.AppendLine("    action_rate = 60;");
        output.AppendLine("}");
        output.AppendLine();

        foreach (var section in Sections)
        {
            section.WriteNc(output);
        }

        return output.ToString();
    }
}

/// <summary>One event section in the visual program.</summary>
public sealed class VisualSection : ObservableObject
{
    private VisualEvent _event = VisualEvent.OnStart;

    public VisualEvent Event
    {
        get => _event;
        set
        {
            if (Set(ref _event, value))
            {
                OnPropertyChanged(nameof(Title));
            }
        }
    }

    public ObservableCollection<VisualBlock> Blocks { get; } = new();

    public string Title => _event.ToLabel();

    public void WriteNc(StringBuilder output)
    {
        // Input handlers are top level sections in nc; everything else nests
        // under the event header.
        var inputs = Blocks.OfType<InputBlock>().Where(b => b.IsEnabled).ToList();
        var others = Blocks.Where(b => b.IsEnabled && b is not InputBlock).ToList();

        if (others.Count > 0)
        {
            output.AppendLine($"{_event.ToNc()} {{");
            foreach (var block in others)
            {
                block.WriteNc(output, 1);
            }
            output.AppendLine("}");
            output.AppendLine();
        }

        foreach (var input in inputs)
        {
            input.WriteNc(output, 0);
        }
    }
}

/// <summary>
/// One editable property of a block: a text box, a number box, a toggle or a
/// choice list. Kept as data so the UI stays generic.
/// </summary>
public sealed class VisualField
{
    public VisualField(string label, FieldKind kind,
        Func<string> getText, Action<string> setText,
        IReadOnlyList<string>? choices = null)
    {
        Label = label;
        Kind = kind;
        GetText = getText;
        SetText = setText;
        Choices = choices ?? Array.Empty<string>();
    }

    public string Label { get; }
    public FieldKind Kind { get; }
    public Func<string> GetText { get; }
    public Action<string> SetText { get; }
    public IReadOnlyList<string> Choices { get; }

    public static VisualField Text(string label, Func<string> get, Action<string> set)
        => new(label, FieldKind.Text, get, set);

    public static VisualField Number(string label, Func<float> get, Action<float> set,
        string format = "0.##")
    {
        return new VisualField(
            label,
            FieldKind.Number,
            () => get().ToString(format, System.Globalization.CultureInfo.InvariantCulture),
            text =>
            {
                if (float.TryParse(text, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var value))
                {
                    set(value);
                }
            });
    }

    public static VisualField Toggle(string label, Func<bool> get, Action<bool> set)
    {
        return new VisualField(
            label,
            FieldKind.Toggle,
            () => get() ? "true" : "false",
            text => set(text == "true"));
    }

    public static VisualField Choice(string label, IReadOnlyList<string> choices,
        Func<string> get, Action<string> set)
        => new(label, FieldKind.Choice, get, set, choices);
}

public enum FieldKind
{
    Text,
    Number,
    Toggle,
    Choice,
}
