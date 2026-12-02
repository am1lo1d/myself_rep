namespace SI3D.Runtime;

/// <summary>
/// A transform modifier produced by nc calls like <c>pos(0, 100, 0)</c>.
/// The runtime collects them and applies them once, so a single
/// <c>transform(...)</c> call is atomic.
/// </summary>
public abstract record TransformOp;

public sealed record SetPositionOp(float X, float Y, float Z) : TransformOp;

public sealed record OffsetPositionOp(float X, float Y, float Z) : TransformOp;

public sealed record SetRotationOp(float X, float Y, float Z) : TransformOp;

public sealed record OffsetRotationOp(float X, float Y, float Z) : TransformOp;

public sealed record SetScaleOp(float X, float Y, float Z) : TransformOp;

/// <summary>
/// Coordinate space for transform. <c>out</c> is world space (default),
/// <c>self</c> is the object's local space.
/// </summary>
public enum CoordSpace
{
    Out = 0,
    Self = 1,
}

/// <summary>Applies as absolute value (<c>static</c>) or as an offset (<c>move</c>).</summary>
public enum TransformMode
{
    Static = 0,
    Move = 1,
}

/// <summary>
/// Fully resolved transform instruction: <c>transform(static.self, pos(0, 1, 0))</c>.
/// </summary>
public sealed record TransformRequest(TransformMode Mode, CoordSpace Space,
    IReadOnlyList<TransformOp> Ops);

/// <summary>
/// Modifier factories. nc writes <c>transform(static.out, pos(0, 1, 0))</c>;
/// the generator turns those words into the enums above.
/// </summary>
public static class TransformSpec
{
    public static TransformMode Static => TransformMode.Static;
    public static TransformMode Move => TransformMode.Move;

    public static CoordSpace Out => CoordSpace.Out;
    public static CoordSpace Self => CoordSpace.Self;
}

/// <summary>Position and vector helpers: <c>pos(1, 2, 3)</c>, <c>vec(...)</c>.</summary>
public static class Pos
{
    public static TransformOp Call(float x, float y, float z) => new SetPositionOp(x, y, z);
}

public static class Vec
{
    public static Vector3 Call(float x, float y, float z) => new(x, y, z);
}

public readonly record struct Vector3(float X, float Y, float Z)
{
    public static readonly Vector3 Zero = new(0, 0, 0);
}

public static class Rot
{
    public static TransformOp Call(float x, float y, float z) => new SetRotationOp(x, y, z);
}

public static class Scale
{
    public static TransformOp Call(float x, float y, float z) => new SetScaleOp(x, y, z);
}

public static class Color
{
    public static Rgb Call(float r, float g, float b) => new(r, g, b);
}

public readonly record struct Rgb(float R, float G, float B);

/// <summary>
/// Tagged value used for settings lists (<c>[fixed, 60]</c>) and script
/// variables. Behaves like a number/string union so nc code can write
/// <c>speed += 1</c> and <c>if (speed &gt; 5)</c> without type annotations.
/// </summary>
public readonly struct NcValue : IEquatable<NcValue>
{
    private readonly object? _value;

    private NcValue(object? value) => _value = value;

    public static readonly NcValue Zero = new(0f);

    public static NcValue Of(float value) => new(value);
    public static NcValue Of(string value) => new(value);
    public static NcValue Of(bool value) => new(value);
    public static NcValue Of(object? value) => new(value);

    public float AsFloat() => _value switch
    {
        float f => f,
        int i => i,
        double d => (float)d,
        bool b => b ? 1f : 0f,
        string s => float.TryParse(s, out var parsed) ? parsed : 0f,
        _ => 0f,
    };

    public bool AsBool() => _value switch
    {
        bool b => b,
        float f => f != 0f,
        int i => i != 0,
        string s => !string.IsNullOrEmpty(s),
        _ => false,
    };

    public string AsString() => _value switch
    {
        null => string.Empty,
        float f => f.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture),
        _ => _value.ToString() ?? string.Empty,
    };

    public static implicit operator NcValue(float value) => Of(value);
    public static implicit operator NcValue(int value) => Of((float)value);
    public static implicit operator NcValue(bool value) => Of(value);
    public static implicit operator NcValue(string value) => Of(value);

    public static implicit operator float(NcValue value) => value.AsFloat();
    public static implicit operator bool(NcValue value) => value.AsBool();
    public static implicit operator string(NcValue value) => value.AsString();

    public static NcValue operator +(NcValue a, NcValue b) => Of(a.AsFloat() + b.AsFloat());
    public static NcValue operator -(NcValue a, NcValue b) => Of(a.AsFloat() - b.AsFloat());
    public static NcValue operator *(NcValue a, NcValue b) => Of(a.AsFloat() * b.AsFloat());

    public static NcValue operator /(NcValue a, NcValue b)
        => Of(b.AsFloat() == 0f ? 0f : a.AsFloat() / b.AsFloat());

    public static bool operator >(NcValue a, NcValue b) => a.AsFloat() > b.AsFloat();
    public static bool operator <(NcValue a, NcValue b) => a.AsFloat() < b.AsFloat();
    public static bool operator >=(NcValue a, NcValue b) => a.AsFloat() >= b.AsFloat();
    public static bool operator <=(NcValue a, NcValue b) => a.AsFloat() <= b.AsFloat();

    public bool Equals(NcValue other) => AsString() == other.AsString();

    public override bool Equals(object? obj) => obj is NcValue other && Equals(other);

    public override int GetHashCode() => AsString().GetHashCode();

    public static bool operator ==(NcValue a, NcValue b) => a.Equals(b);
    public static bool operator !=(NcValue a, NcValue b) => !a.Equals(b);

    public override string ToString() => AsString();
}

/// <summary>
/// Variable store with explicit visibility. nc:
/// <c>score.public = 1</c> (whole project) or <c>hp.private = 3</c> (this script).
/// A bare name defaults to public.
/// </summary>
public sealed class NcVars
{
    private readonly Dictionary<string, NcValue> _values = new(StringComparer.Ordinal);
    private readonly NcGlobals? _globals;

    public NcVars(NcGlobals? globals = null) => _globals = globals;

    public NcValue this[string name]
    {
        get
        {
            if (_values.TryGetValue(name, out var local))
            {
                return local;
            }
            return _globals?[name] ?? NcValue.Zero;
        }
        set => _values[name] = value;
    }

    /// <summary>Value visible only to this script.</summary>
    public NcValue Private(string name)
    {
        return _values.TryGetValue($"private.{name}", out var value) ? value : NcValue.Zero;
    }

    public void SetPrivate(string name, NcValue value) => _values[$"private.{name}"] = value;

    /// <summary>Value shared with every script in the project.</summary>
    public NcValue Public(string name) => _globals?[name] ?? NcValue.Zero;

    public void SetPublic(string name, NcValue value)
    {
        if (_globals is not null)
        {
            _globals[name] = value;
        }
    }

    public bool Has(string name) => _values.ContainsKey(name);
}

public sealed class NcList : List<NcValue>
{
    public NcList() { }
    public NcList(IEnumerable<NcValue> items) : base(items) { }
}

/// <summary>Settings collected by the generated ApplySettings method.</summary>
public sealed class NcSettings
{
    private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);

    public void Set(string name, object? value) => _values[name] = value;

    public object? Get(string name) => _values.TryGetValue(name, out var value) ? value : null;

    public float GetFloat(string name, float fallback = 0f)
        => Get(name) is float f ? f : fallback;

    public IReadOnlyDictionary<string, object?> All => _values;
}

/// <summary>Shared global state across scripts, addressed as <c>name.public</c>.</summary>
public sealed class NcGlobals
{
    private readonly Dictionary<string, NcValue> _values = new(StringComparer.Ordinal);

    public NcValue this[string name]
    {
        get => _values.TryGetValue(name, out var value) ? value : NcValue.Zero;
        set => _values[name] = value;
    }
}

/// <summary>Direction constants: <c>move(forward, 5)</c> becomes a Direction.</summary>
public static class Directions
{
    public static readonly Direction Forward = new(0);
    public static readonly Direction Backward = new(1);
    public static readonly Direction Left = new(2);
    public static readonly Direction Right = new(3);
    public static readonly Direction Up = new(4);
    public static readonly Direction Down = new(5);
}

public sealed record Direction(int Index);
