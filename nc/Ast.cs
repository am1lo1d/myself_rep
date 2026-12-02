namespace SE3D.Nc;

// --- AST --------------------------------------------------------------------

public abstract record NcNode;

public sealed record NcFile(List<NcSection> Sections) : NcNode;

public abstract record NcSection : NcNode
{
    public int Line { get; init; }
    public int Column { get; init; }
}

public sealed record NcSceneObjSection(List<NcStatement> Statements) : NcSection;

public sealed record NcSettingsSection(List<NcStatement> Statements) : NcSection;

/// <summary>Lifecycle and frame events: on_start, on_update, on_tick, ...</summary>
public sealed record NcEventSection(string EventName, List<NcStatement> Body) : NcSection;

/// <summary>
/// <c>catch(on_btn(kb.W, hold)) { }</c> - all input triggers live here.
/// A single section may hold several triggers; they share one body.
/// </summary>
public sealed record NcCatchSection(List<NcCatchTrigger> Triggers, List<NcStatement> Body)
    : NcSection;

/// <summary>One trigger inside catch: kind (btn/mbtn/mouse) plus arguments.</summary>
public sealed record NcCatchTrigger(string Kind, List<NcExpression> Arguments, int Line, int Column);

/// <summary><c>collision(tag.wall) { }</c>, <c>trigger(tag.coin) { }</c>, <c>exit(tag.zone) { }</c></summary>
public sealed record NcContactSection(string Kind, string TagName, List<NcStatement> Body)
    : NcSection;

/// <summary><c>msg(door_open) { }</c> - custom signals without the "on" prefix.</summary>
public sealed record NcMsgSection(string Name, List<NcStatement> Body) : NcSection;

/// <summary><c>fortime(2) { }</c> - periodic timer.</summary>
public sealed record NcFortimeSection(NcExpression Seconds, List<NcStatement> Body) : NcSection;

/// <summary><c>func name(a, b) { }</c> - user function.</summary>
public sealed record NcFuncSection(string Name, List<string> Parameters, List<NcStatement> Body)
    : NcSection;

public sealed record NcInitCSection(string Code) : NcSection;

public sealed record NcUseSection(string Path) : NcSection;

// --- statements -------------------------------------------------------------

public abstract record NcStatement : NcNode
{
    public int Line { get; init; }
    public int Column { get; init; }
}

public sealed record NcAssignment(string Target, string Operator, NcExpression Value) : NcStatement;

public sealed record NcCallStatement(NcExpression Call) : NcStatement;

public sealed record NcReturnStatement(NcExpression? Value) : NcStatement;

public sealed record NcIfStatement(
    NcExpression Condition,
    List<NcStatement> Then,
    List<(NcExpression Condition, List<NcStatement> Body)> Elifs,
    List<NcStatement>? Else) : NcStatement;

public sealed record NcRepeatStatement(NcExpression Count, List<NcStatement> Body) : NcStatement;

public sealed record NcWhileStatement(NcExpression Condition, List<NcStatement> Body) : NcStatement;

public sealed record NcForEachStatement(NcExpression Collection, List<NcStatement> Body) : NcStatement;

public sealed record NcCSharpBlock(string Code) : NcStatement;

// --- expressions ------------------------------------------------------------

public abstract record NcExpression : NcNode
{
    public int Line { get; init; }
    public int Column { get; init; }
}

public sealed record NcNumber(float Value) : NcExpression;

public sealed record NcString(string Value) : NcExpression;

public sealed record NcBool(bool Value) : NcExpression;

public sealed record NcIdentifier(string Name) : NcExpression;

public sealed record NcMember(NcExpression Target, string Name) : NcExpression;

public sealed record NcCall(NcExpression Target, List<NcExpression> Arguments) : NcExpression;

public sealed record NcBinary(string Operator, NcExpression Left, NcExpression Right) : NcExpression;

public sealed record NcUnary(string Operator, NcExpression Operand) : NcExpression;

public sealed record NcList(List<NcExpression> Items) : NcExpression;
