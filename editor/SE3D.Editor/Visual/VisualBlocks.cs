using System.Collections.ObjectModel;
using System.Text;
using SE3D.Editor.Models;

namespace SE3D.Editor.Visual;

/// <summary>
/// One building block of a visual script.
///
/// The visual editor is a thin layer over nc: every block knows how to write
/// itself as nc source. The generated text is the single source of truth, so a
/// .nc file can always be opened, edited by hand and re-imported.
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

    /// <summary>Short hint under the title.</summary>
    public virtual string? Subtitle => null;

    /// <summary>Emits the nc lines for this block.</summary>
    public abstract void WriteNc(StringBuilder output, int indent);

    /// <summary>
    /// Editable fields, declared by each block. The panel builds the editor UI
    /// from this list, so adding a field never requires touching the panel.
    /// </summary>
    public virtual IReadOnlyList<VisualField> Fields => Array.Empty<VisualField>();

    /// <summary>Notifies the UI that a field value changed the title.</summary>
    protected void RefreshTitle() => OnPropertyChanged(nameof(Title));

    public static string Pad(int indent) => new(' ', indent * 4);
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
/// <c>catch(on_btn(kb.W, hold)) { ... }</c> rendered as "When key W is held".
/// Input blocks carry their own body, so they nest other blocks.
/// </summary>
public sealed class InputBlock : VisualBlock
{
    private string _key = "kb.W";
    private string _kind = "click";
    private InputSource _source = InputSource.Keyboard;

    public ObservableCollection<VisualBlock> Children { get; } = new();

    public InputSource Source
    {
        get => _source;
        set
        {
            if (Set(ref _source, value))
            {
                _key = value == InputSource.Mouse ? "mouse.left" : "kb.W";
                OnPropertyChanged(nameof(Key));
                OnPropertyChanged(nameof(Title));
            }
        }
    }

    public string Key
    {
        get => _key;
        set
        {
            if (Set(ref _key, value))
            {
                OnPropertyChanged(nameof(Title));
            }
        }
    }

    /// <summary>click, hold or release.</summary>
    public string Kind
    {
        get => _kind;
        set
        {
            if (Set(ref _kind, value))
            {
                OnPropertyChanged(nameof(Title));
            }
        }
    }

    public override string Title => $"When {_key} is {_kind}";

    public override string? Subtitle => "catch(...)";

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
        var pad = Pad(indent);
        var trigger = Source == InputSource.Mouse
            ? $"on_mouse({_key}, {_kind})"
            : $"on_btn({_key}, {_kind})";

        output.AppendLine($"{pad}catch({trigger}) {{");
        foreach (var child in Children.Where(c => c.IsEnabled))
        {
            child.WriteNc(output, indent + 1);
        }
        output.AppendLine($"{pad}}}");
        output.AppendLine();
    }

    /// <summary>
    /// catch blocks are top-level sections in nc; they cannot be nested inside
    /// another event. The generator collects every input block separately.
    /// </summary>
    public bool IsTopLevel => true;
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

    public float X { get => _x; set { if (Set(ref _x, value)) OnPropertyChanged(nameof(Title)); } }
    public float Y { get => _y; set { if (Set(ref _y, value)) OnPropertyChanged(nameof(Title)); } }
    public float Z { get => _z; set { if (Set(ref _z, value)) OnPropertyChanged(nameof(Title)); } }

    /// <summary>true = move (add), false = static (set).</summary>
    public bool Relative
    {
        get => _relative;
        set { if (Set(ref _relative, value)) OnPropertyChanged(nameof(Title)); }
    }

    /// <summary>true = local space, false = world space.</summary>
    public bool Local
    {
        get => _local;
        set { if (Set(ref _local, value)) OnPropertyChanged(nameof(Title)); }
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
        set { if (Set(ref _kind, value)) OnPropertyChanged(nameof(Title)); }
    }

    public string Direction
    {
        get => _direction;
        set { if (Set(ref _direction, value)) OnPropertyChanged(nameof(Title)); }
    }

    public float Amount
    {
        get => _amount;
        set { if (Set(ref _amount, value)) OnPropertyChanged(nameof(Title)); }
    }

    public override string Title => _kind == "jump"
        ? $"Jump with force {_amount:0.##}"
        : $"Move {_direction} at {_amount:0.##} m/s";

    public override string? Subtitle => "motion";

    public override IReadOnlyList<VisualField> Fields => new[]
    {
        VisualField.Choice("Action", new[] { "jump", "move" },
            () => _kind, v => Kind = v),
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
        set { if (Set(ref _message, value)) OnPropertyChanged(nameof(Title)); }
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

/// <summary><c>set_active(target, value)</c> or <c>destroy(target)</c>.</summary>
public sealed class ObjectBlock : VisualBlock
{
    private string _kind = "set_active";
    private string _target = "self";
    private bool _active = true;

    public string Kind
    {
        get => _kind;
        set { if (Set(ref _kind, value)) OnPropertyChanged(nameof(Title)); }
    }

    public string Target
    {
        get => _target;
        set { if (Set(ref _target, value)) OnPropertyChanged(nameof(Title)); }
    }

    public bool Active
    {
        get => _active;
        set { if (Set(ref _active, value)) OnPropertyChanged(nameof(Title)); }
    }

    public override string Title => _kind switch
    {
        "destroy" => $"Destroy {_target}",
        "spawn" => $"Spawn {_target}",
        _ => $"{(_active ? "Enable" : "Disable")} {_target}",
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
        set { if (Set(ref _name, value)) OnPropertyChanged(nameof(Title)); }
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
/// A visual program: an ordered list of sections, each an event plus blocks.
/// Produces valid nc that can be saved to the project like any other script.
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
        // Input blocks are sections of their own in nc; emit them at top level.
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
