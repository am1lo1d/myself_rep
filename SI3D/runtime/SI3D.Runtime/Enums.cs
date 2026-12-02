namespace SI3D.Runtime;

/// <summary>Keyboard keys nc can reference as <c>kb.W</c>.</summary>
public static class kb
{
    public static readonly Key A = new("A");
    public static readonly Key B = new("B");
    public static readonly Key C = new("C");
    public static readonly Key D = new("D");
    public static readonly Key E = new("E");
    public static readonly Key F = new("F");
    public static readonly Key G = new("G");
    public static readonly Key H = new("H");
    public static readonly Key I = new("I");
    public static readonly Key J = new("J");
    public static readonly Key K = new("K");
    public static readonly Key L = new("L");
    public static readonly Key M = new("M");
    public static readonly Key N = new("N");
    public static readonly Key O = new("O");
    public static readonly Key P = new("P");
    public static readonly Key Q = new("Q");
    public static readonly Key R = new("R");
    public static readonly Key S = new("S");
    public static readonly Key T = new("T");
    public static readonly Key U = new("U");
    public static readonly Key V = new("V");
    public static readonly Key W = new("W");
    public static readonly Key X = new("X");
    public static readonly Key Y = new("Y");
    public static readonly Key Z = new("Z");

    public static readonly Key Space = new("Space");
    public static readonly Key Enter = new("Enter");
    public static readonly Key Escape = new("Escape");
    public static readonly Key Shift = new("Shift");
    public static readonly Key Control = new("Control");
    public static readonly Key Up = new("Up");
    public static readonly Key Down = new("Down");
    public static readonly Key Left = new("Left");
    public static readonly Key Right = new("Right");
}

public sealed record Key(string Name);

/// <summary>Mouse buttons nc can reference as <c>mouse.left</c>.</summary>
public static class mouse
{
    public static readonly MouseButton Left = new("left");
    public static readonly MouseButton Right = new("right");
    public static readonly MouseButton Middle = new("middle");
    public static readonly MouseButton Move = new("move");
}

public sealed record MouseButton(string Name);

/// <summary>Object tags nc can reference as <c>tag.coin</c>.</summary>
public static class tag
{
    public static readonly Tag Coin = new("coin");
    public static readonly Tag Wall = new("wall");
    public static readonly Tag Enemy = new("enemy");
    public static readonly Tag Player = new("player");
    public static readonly Tag Door = new("door");
}

public sealed record Tag(string Name);

/// <summary>
/// Input trigger kinds used inside <c>catch(...)</c>:
/// <c>on_btn(kb.W, hold)</c>, <c>on_mouse(mouse.left, click)</c>.
/// </summary>
public static class input
{
    public static readonly InputKind Click = new("click");
    public static readonly InputKind Hold = new("hold");
    public static readonly InputKind Release = new("release");
}

public sealed record InputKind(string Name);

/// <summary>Runtime object handle. Wraps an id the engine resolves.</summary>
public sealed class NcObject
{
    public NcObject(int id) => Id = id;

    public int Id { get; }

    public override string ToString() => $"NcObject({Id})";
}
