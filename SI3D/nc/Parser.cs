namespace SI3D.Nc;

/// <summary>
/// Recursive-descent parser for nc 0.2.
///
/// Sections are flat and keyword-driven, with no "on" prefix except for the
/// lifecycle/frame events (on_start, on_update, on_tick, ...):
///
///   scene_obj { tag coin; signal opened; }
///   settings  { action_rate = 60; link(Player); main_cam(Camera); }
///   func name(a, b) { ... }
///   on_start / on_stop / on_update / on_tick / on_enable / on_disable { }
///   catch(on_btn(kb.W, hold), on_mbtn(kb.A, kb.B), on_mouse(mouse.left, click)) { }
///   collision(tag.wall) / trigger(tag.coin) / exit(tag.zone) { }
///   msg(door_open) { }
///   fortime(2) { }
///   initc { C# }
///
/// Newlines are insignificant; blocks and semicolons are optional where the
/// boundary is unambiguous.
/// </summary>
public sealed class NcParser
{
    private readonly List<Token> _tokens;
    private int _position;
    private readonly List<NcDiagnostic> _diagnostics = new();

    public NcParser(List<Token> tokens)
    {
        _tokens = tokens;
    }

    public IReadOnlyList<NcDiagnostic> Diagnostics => _diagnostics;

    public bool HasErrors => _diagnostics.Count > 0;

    // --- token helpers ----------------------------------------------------

    private Token Current => _position < _tokens.Count
        ? _tokens[_position]
        : new Token(TokenKind.EndOfFile, string.Empty, 0, 0);

    private void Advance() => _position++;

    private bool Is(TokenKind kind, string? text = null)
        => Current.Kind == kind && (text is null || Current.Text == text);

    private bool IsIdentifier(string text)
        => Current.Kind == TokenKind.Identifier && Current.Text == text;

    private void SkipNewLines()
    {
        while (Current.Kind == TokenKind.NewLine)
        {
            Advance();
        }
    }

    private bool Match(string symbol)
    {
        if (Is(TokenKind.Symbol, symbol))
        {
            Advance();
            return true;
        }
        return false;
    }

    private bool Expect(string symbol, string context)
    {
        if (Match(symbol))
        {
            return true;
        }

        Error("NC0201", $"expected '{symbol}' {context}", Current.Line, Current.Column,
            $"found '{Current.Text}' instead");
        return false;
    }

    private void Error(string code, string message, int line, int column, string? hint = null)
        => _diagnostics.Add(new NcDiagnostic(code, message, line, column, hint));

    // --- file -------------------------------------------------------------

    public NcFile ParseFile()
    {
        var sections = new List<NcSection>();

        while (true)
        {
            SkipNewLines();

            // Stray semicolons between sections are allowed punctuation.
            while (Is(TokenKind.Symbol, ";"))
            {
                Advance();
                SkipNewLines();
            }

            if (Current.Kind == TokenKind.EndOfFile)
            {
                break;
            }

            var section = ParseSection();
            if (section is not null)
            {
                sections.Add(section);
            }
            else
            {
                while (Current.Kind is not (TokenKind.NewLine or TokenKind.EndOfFile))
                {
                    Advance();
                }
            }
        }

        return new NcFile(sections);
    }

    private NcSection? ParseSection()
    {
        var line = Current.Line;
        var column = Current.Column;

        if (Current.Kind != TokenKind.Identifier)
        {
            Error("NC0100", $"unexpected '{Current.Text}' at the top level", line, column,
                "expected a section: scene_obj, settings, func, on_start, catch, msg, ...");
            return null;
        }

        var keyword = Current.Text;

        switch (keyword)
        {
            case "scene_obj":
                Advance();
                return new NcSceneObjSection(ParseBlock("scene_obj"))
                {
                    Line = line,
                    Column = column,
                };

            case "settings":
                Advance();
                return new NcSettingsSection(ParseBlock("settings"))
                {
                    Line = line,
                    Column = column,
                };

            case "func":
                return ParseFunc(line, column);

            case "initc":
                Advance();
                return new NcInitCSection(ReadRawBlock())
                {
                    Line = line,
                    Column = column,
                };

            case "use":
                Advance();
                SkipNewLines();
                if (!Is(TokenKind.String))
                {
                    Error("NC0102", "expected a path string after 'use'", Current.Line,
                        Current.Column, "example: use \"common.nc\"");
                    return null;
                }

                var path = Current.Text;
                Advance();
                return new NcUseSection(path) { Line = line, Column = column };

            case "catch":
                return ParseCatch(line, column);

            case "collision":
            case "trigger":
            case "exit":
                return ParseContact(keyword, line, column);

            case "msg":
                return ParseMsg(line, column);

            case "fortime":
                return ParseFortime(line, column);

            default:
                if (keyword.StartsWith("on_", StringComparison.Ordinal))
                {
                    return ParseEvent(keyword, line, column);
                }

                Error("NC0100", $"unknown section '{keyword}'", line, column,
                    "expected: scene_obj, settings, func, on_start, on_update, on_tick, " +
                    "catch, collision, trigger, exit, msg, fortime, initc, use");
                return null;
        }
    }

    /// <summary>Lifecycle and frame events keep the "on_" prefix.</summary>
    private NcSection? ParseEvent(string keyword, int line, int column)
    {
        if (keyword is not ("on_start" or "on_stop" or "on_update" or "on_tick"
            or "on_enable" or "on_disable"))
        {
            Error("NC0103", $"unknown event '{keyword}'", line, column,
                "expected: on_start, on_stop, on_update, on_tick, on_enable, on_disable");
            return null;
        }

        Advance();
        var body = ParseBlock(keyword);
        return new NcEventSection(keyword, body) { Line = line, Column = column };
    }

    private NcSection? ParseFunc(int line, int column)
    {
        Advance();  // func
        SkipNewLines();

        if (!Is(TokenKind.Identifier))
        {
            Error("NC0107", "expected a function name after 'func'", Current.Line,
                Current.Column);
            return null;
        }

        var name = Current.Text;
        Advance();
        SkipNewLines();

        var parameters = new List<string>();
        if (Match("("))
        {
            SkipNewLines();
            while (!Is(TokenKind.Symbol, ")") && Current.Kind != TokenKind.EndOfFile)
            {
                if (Is(TokenKind.Identifier))
                {
                    parameters.Add(Current.Text);
                    Advance();
                }

                SkipNewLines();
                if (!Match(","))
                {
                    break;
                }
                SkipNewLines();
            }
            Expect(")", "to close the parameter list");
        }

        var body = ParseBlock($"func {name}");
        return new NcFuncSection(name, parameters, body) { Line = line, Column = column };
    }

    /// <summary><c>catch(on_btn(kb.W, hold), on_mouse(mouse.left, click)) { ... }</c></summary>
    private NcSection? ParseCatch(int line, int column)
    {
        Advance();  // catch
        SkipNewLines();

        if (!Expect("(", "after 'catch'"))
        {
            return null;
        }

        var triggers = new List<NcCatchTrigger>();

        while (true)
        {
            SkipNewLines();
            if (Is(TokenKind.Symbol, ")"))
            {
                break;
            }

            if (!Is(TokenKind.Identifier))
            {
                Error("NC0108", "expected a trigger inside catch", Current.Line,
                    Current.Column, "example: catch(on_btn(kb.W, click)) { ... }");
                break;
            }

            var kind = Current.Text;
            if (kind is not ("on_btn" or "on_mbtn" or "on_mouse" or "move_mouse_start"
                or "move_mouse_stop"))
            {
                Error("NC0109", $"unknown catch trigger '{kind}'", Current.Line,
                    Current.Column,
                    "expected: on_btn, on_mbtn, on_mouse, move_mouse_start, move_mouse_stop");
            }

            var triggerLine = Current.Line;
            var triggerColumn = Current.Column;
            Advance();
            SkipNewLines();

            var arguments = new List<NcExpression>();
            if (Match("("))
            {
                SkipNewLines();
                while (!Is(TokenKind.Symbol, ")") && Current.Kind != TokenKind.EndOfFile)
                {
                    var argument = ParseExpression();
                    if (argument is not null)
                    {
                        arguments.Add(argument);
                    }

                    SkipNewLines();
                    if (!Match(","))
                    {
                        break;
                    }
                    SkipNewLines();
                }
                Expect(")", "to close the trigger");
            }

            triggers.Add(new NcCatchTrigger(kind, arguments, triggerLine, triggerColumn));

            SkipNewLines();
            if (!Match(","))
            {
                break;
            }
        }

        SkipNewLines();
        Expect(")", "to close 'catch('");
        var body = ParseBlock("catch");
        return new NcCatchSection(triggers, body) { Line = line, Column = column };
    }

    /// <summary><c>collision(tag.wall) { }</c>, <c>trigger(tag.coin) { }</c>, <c>exit(tag.zone) { }</c></summary>
    private NcSection? ParseContact(string kind, int line, int column)
    {
        Advance();
        SkipNewLines();

        if (!Expect("(", $"after '{kind}'"))
        {
            return null;
        }

        var tagName = ParseQualifiedName();
        SkipNewLines();
        Expect(")", $"to close '{kind}('");

        var body = ParseBlock(kind);
        return new NcContactSection(kind, tagName, body) { Line = line, Column = column };
    }

    /// <summary><c>msg(door_open) { }</c></summary>
    private NcSection? ParseMsg(int line, int column)
    {
        Advance();
        SkipNewLines();

        if (!Expect("(", "after 'msg'"))
        {
            return null;
        }

        var name = Current.Kind == TokenKind.String ? Current.Text : ParseQualifiedName();
        if (Current.Kind == TokenKind.String)
        {
            Advance();
        }

        SkipNewLines();
        Expect(")", "to close 'msg('");

        var body = ParseBlock("msg");
        return new NcMsgSection(name, body) { Line = line, Column = column };
    }

    /// <summary><c>fortime(2) { }</c> - periodic timer in seconds.</summary>
    private NcSection? ParseFortime(int line, int column)
    {
        Advance();
        SkipNewLines();

        if (!Expect("(", "after 'fortime'"))
        {
            return null;
        }

        var seconds = ParseExpression();
        SkipNewLines();
        Expect(")", "to close 'fortime('");

        var body = ParseBlock("fortime");
        return new NcFortimeSection(seconds ?? new NcNumber(1), body)
        {
            Line = line,
            Column = column,
        };
    }

    /// <summary>Reads <c>a.b.c</c> style names used for tags and enums.</summary>
    private string ParseQualifiedName()
    {
        SkipNewLines();
        var parts = new List<string>();

        if (!Is(TokenKind.Identifier))
        {
            Error("NC0105", "expected a name", Current.Line, Current.Column);
            return string.Empty;
        }

        parts.Add(Current.Text);
        Advance();

        while (Is(TokenKind.Symbol, "."))
        {
            Advance();
            SkipNewLines();
            if (!Is(TokenKind.Identifier))
            {
                break;
            }
            parts.Add(Current.Text);
            Advance();
        }

        return string.Join('.', parts);
    }

    // --- blocks -----------------------------------------------------------

    private List<NcStatement> ParseBlock(string context)
    {
        SkipNewLines();

        if (!Expect("{", $"to open '{context}' block"))
        {
            return new List<NcStatement>();
        }

        var statements = new List<NcStatement>();

        while (true)
        {
            SkipNewLines();
            if (Current.Kind == TokenKind.EndOfFile)
            {
                Error("NC0202", $"unterminated '{context}' block", Current.Line,
                    Current.Column, "'{' is never closed");
                break;
            }

            if (Match("}"))
            {
                break;
            }

            if (Is(TokenKind.Symbol, ";"))
            {
                Advance();
                continue;
            }

            var before = _position;
            var statement = ParseStatement();
            if (statement is not null)
            {
                statements.Add(statement);
            }

            if (_position == before)
            {
                Advance();
            }
        }

        return statements;
    }

    /// <summary>Raw C# block: captured verbatim from source, braces balanced.</summary>
    private string ReadRawBlock()
    {
        SkipNewLines();
        if (!Is(TokenKind.Symbol, "{"))
        {
            Error("NC0106", "expected '{' to start a C# block", Current.Line, Current.Column);
            return string.Empty;
        }

        Advance();
        var depth = 1;
        var start = _position;

        while (_position < _tokens.Count && depth > 0)
        {
            var token = Current;
            if (token.Kind == TokenKind.Symbol && token.Text == "{")
            {
                depth++;
            }
            else if (token.Kind == TokenKind.Symbol && token.Text == "}")
            {
                depth--;
                if (depth == 0)
                {
                    break;
                }
            }
            Advance();
        }

        var builder = new System.Text.StringBuilder();
        for (var i = start; i < _position; i++)
        {
            var token = _tokens[i];
            if (token.Kind == TokenKind.NewLine)
            {
                builder.Append('\n');
                continue;
            }
            if (token.Kind == TokenKind.String)
            {
                builder.Append('"').Append(token.Text).Append('"');
                continue;
            }
            builder.Append(token.Text);

            if (i + 1 < _position)
            {
                var next = _tokens[i + 1];
                if ((token.Kind == TokenKind.Identifier && next.Kind == TokenKind.Identifier) ||
                    (token.Kind == TokenKind.Number && next.Kind == TokenKind.Identifier))
                {
                    builder.Append(' ');
                }
            }
        }

        if (_position < _tokens.Count)
        {
            Advance();
        }

        return builder.ToString();
    }

    // --- statements -------------------------------------------------------

    private NcStatement? ParseStatement()
    {
        var token = Current;
        var line = token.Line;
        var column = token.Column;

        if (IsIdentifier("if"))
        {
            return ParseIf(line, column);
        }

        if (IsIdentifier("loop") || IsIdentifier("repeat"))
        {
            return ParseRepeat(line, column);
        }

        if (IsIdentifier("while"))
        {
            return ParseWhile(line, column);
        }

        if (IsIdentifier("for_each"))
        {
            return ParseForEach(line, column);
        }

        if (IsIdentifier("csharp"))
        {
            var code = ReadRawBlock();
            return new NcCSharpBlock(code) { Line = line, Column = column };
        }

        if (IsIdentifier("return"))
        {
            Advance();
            SkipNewLines();
            if (Is(TokenKind.Symbol, "}") || Is(TokenKind.Symbol, ";") ||
                Current.Kind is TokenKind.NewLine or TokenKind.EndOfFile)
            {
                Match(";");
                return new NcReturnStatement(null) { Line = line, Column = column };
            }

            var value = ParseExpression();
            Match(";");
            return new NcReturnStatement(value) { Line = line, Column = column };
        }

        // Expression statement: either assignment or a call.
        var expression = ParseExpression();
        if (expression is null)
        {
            return null;
        }

        if (Current.Kind == TokenKind.Symbol && IsAssignOperator(Current.Text))
        {
            var op = Current.Text;
            Advance();
            SkipNewLines();
            var value = ParseExpression();
            Match(";");

            if (expression is not (NcIdentifier or NcMember))
            {
                Error("NC0203", "left side of an assignment must be a name or a.b.c path",
                    line, column);
                return null;
            }

            return new NcAssignment(ToPath(expression), op, value ?? new NcNumber(0))
            {
                Line = line,
                Column = column,
            };
        }

        Match(";");
        return new NcCallStatement(expression) { Line = line, Column = column };
    }

    private static bool IsAssignOperator(string text)
        => text is "=" or "+=" or "-=" or "*=" or "/=";

    private static string ToPath(NcExpression expression) => expression switch
    {
        NcIdentifier i => i.Name,
        NcMember m => $"{ToPath(m.Target)}.{m.Name}",
        _ => string.Empty,
    };

    private NcIfStatement? ParseIf(int line, int column)
    {
        Advance();
        var condition = ParseParenthesisedCondition("if");
        if (condition is null)
        {
            return null;
        }

        var then = ParseBlock("if");
        var elifs = new List<(NcExpression, List<NcStatement>)>();
        List<NcStatement>? elseBody = null;

        while (true)
        {
            SkipNewLines();
            if (IsIdentifier("elif"))
            {
                Advance();
                var elifCondition = ParseParenthesisedCondition("elif");
                if (elifCondition is null)
                {
                    return null;
                }
                elifs.Add((elifCondition, ParseBlock("elif")));
                continue;
            }

            if (IsIdentifier("else"))
            {
                Advance();
                elseBody = ParseBlock("else");
            }
            break;
        }

        return new NcIfStatement(condition, then, elifs, elseBody)
        {
            Line = line,
            Column = column,
        };
    }

    private NcExpression? ParseParenthesisedCondition(string owner)
    {
        SkipNewLines();
        if (!Expect("(", $"after '{owner}'"))
        {
            return null;
        }

        var condition = ParseExpression();
        SkipNewLines();
        Expect(")", $"to close '{owner}' condition");
        return condition;
    }

    private NcRepeatStatement? ParseRepeat(int line, int column)
    {
        Advance();
        SkipNewLines();
        Expect("(", "after 'loop'");
        var count = ParseExpression();
        Expect(")", "to close 'loop('");
        var body = ParseBlock("loop");
        return new NcRepeatStatement(count ?? new NcNumber(1), body)
        {
            Line = line,
            Column = column,
        };
    }

    private NcWhileStatement? ParseWhile(int line, int column)
    {
        Advance();
        var condition = ParseParenthesisedCondition("while");
        if (condition is null)
        {
            return null;
        }
        var body = ParseBlock("while");
        return new NcWhileStatement(condition, body) { Line = line, Column = column };
    }

    private NcForEachStatement? ParseForEach(int line, int column)
    {
        Advance();
        SkipNewLines();
        Expect("(", "after 'for_each'");
        var collection = ParseExpression();
        Expect(")", "to close 'for_each('");
        var body = ParseBlock("for_each");
        return new NcForEachStatement(collection ?? new NcIdentifier("self"), body)
        {
            Line = line,
            Column = column,
        };
    }

    // --- expressions ------------------------------------------------------

    public NcExpression? ParseExpression() => ParseOr();

    private NcExpression? ParseOr()
    {
        var left = ParseAnd();
        while (left is not null && (IsIdentifier("or") || Is(TokenKind.Symbol, "||")))
        {
            Advance();
            SkipNewLines();
            var right = ParseAnd();
            left = new NcBinary("||", left, right ?? new NcBool(false))
            {
                Line = left.Line,
                Column = left.Column,
            };
        }
        return left;
    }

    private NcExpression? ParseAnd()
    {
        var left = ParseComparison();
        while (left is not null && (IsIdentifier("and") || Is(TokenKind.Symbol, "&&")))
        {
            Advance();
            SkipNewLines();
            var right = ParseComparison();
            left = new NcBinary("&&", left, right ?? new NcBool(true))
            {
                Line = left.Line,
                Column = left.Column,
            };
        }
        return left;
    }

    private NcExpression? ParseComparison()
    {
        var left = ParseAdditive();
        while (left is not null &&
               (Is(TokenKind.Symbol, "==") || Is(TokenKind.Symbol, "!=") ||
                Is(TokenKind.Symbol, "<") || Is(TokenKind.Symbol, ">") ||
                Is(TokenKind.Symbol, "<=") || Is(TokenKind.Symbol, ">=")))
        {
            var op = Current.Text;
            Advance();
            SkipNewLines();
            var right = ParseAdditive();
            left = new NcBinary(op, left, right ?? new NcNumber(0))
            {
                Line = left.Line,
                Column = left.Column,
            };
        }
        return left;
    }

    private NcExpression? ParseAdditive()
    {
        var left = ParseMultiplicative();
        while (left is not null && (Is(TokenKind.Symbol, "+") || Is(TokenKind.Symbol, "-")))
        {
            var op = Current.Text;
            Advance();
            var right = ParseMultiplicative();
            left = new NcBinary(op, left, right ?? new NcNumber(0))
            {
                Line = left.Line,
                Column = left.Column,
            };
        }
        return left;
    }

    private NcExpression? ParseMultiplicative()
    {
        var left = ParseUnary();
        while (left is not null && (Is(TokenKind.Symbol, "*") || Is(TokenKind.Symbol, "/")))
        {
            var op = Current.Text;
            Advance();
            var right = ParseUnary();
            left = new NcBinary(op, left, right ?? new NcNumber(1))
            {
                Line = left.Line,
                Column = left.Column,
            };
        }
        return left;
    }

    private NcExpression? ParseUnary()
    {
        if (IsIdentifier("not") || Is(TokenKind.Symbol, "!"))
        {
            var line = Current.Line;
            var column = Current.Column;
            Advance();
            var operand = ParseUnary();
            return new NcUnary("!", operand ?? new NcBool(false)) { Line = line, Column = column };
        }

        if (Is(TokenKind.Symbol, "-"))
        {
            var line = Current.Line;
            var column = Current.Column;
            Advance();
            var operand = ParseUnary();
            return new NcUnary("-", operand ?? new NcNumber(0)) { Line = line, Column = column };
        }

        return ParsePostfix();
    }

    private NcExpression? ParsePostfix()
    {
        var expression = ParsePrimary();
        if (expression is null)
        {
            return null;
        }

        while (true)
        {
            // List literal, e.g. [fixed, 60].
            if (Is(TokenKind.Symbol, "[") && expression is NcIdentifier)
            {
                expression = ParseListLiteral();
                continue;
            }

            if (Is(TokenKind.Symbol, "."))
            {
                Advance();
                SkipNewLines();
                if (!Is(TokenKind.Identifier))
                {
                    Error("NC0204", "expected a member name after '.'", Current.Line,
                        Current.Column);
                    return expression;
                }
                expression = new NcMember(expression, Current.Text)
                {
                    Line = expression.Line,
                    Column = expression.Column,
                };
                Advance();
                continue;
            }

            if (Is(TokenKind.Symbol, "("))
            {
                Advance();
                var arguments = ParseArguments();
                expression = new NcCall(expression, arguments)
                {
                    Line = expression.Line,
                    Column = expression.Column,
                };
                continue;
            }

            break;
        }

        return expression;
    }

    /// <summary>List literal, e.g. <c>[fixed, 60]</c>.</summary>
    private NcExpression? ParseListLiteral()
    {
        var line = Current.Line;
        var column = Current.Column;
        Advance();  // [

        var items = new List<NcExpression>();
        SkipNewLines();

        while (!Is(TokenKind.Symbol, "]") && Current.Kind != TokenKind.EndOfFile)
        {
            var item = ParseExpression();
            if (item is not null)
            {
                items.Add(item);
            }

            SkipNewLines();
            if (Match(","))
            {
                SkipNewLines();
                continue;
            }
            break;
        }

        Expect("]", "to close the list");
        return new NcList(items) { Line = line, Column = column };
    }

    private List<NcExpression> ParseArguments()
    {
        var arguments = new List<NcExpression>();
        SkipNewLines();

        if (Match(")"))
        {
            return arguments;
        }

        while (true)
        {
            SkipNewLines();
            var argument = ParseExpression();
            if (argument is not null)
            {
                arguments.Add(argument);
            }

            SkipNewLines();
            if (Match(","))
            {
                continue;
            }

            Expect(")", "to close the argument list");
            break;
        }

        return arguments;
    }

    private NcExpression? ParsePrimary()
    {
        var token = Current;

        if (token.Kind == TokenKind.Number)
        {
            Advance();
            return new NcNumber(float.TryParse(token.Text,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var value)
                ? value
                : 0f)
            {
                Line = token.Line,
                Column = token.Column,
            };
        }

        if (token.Kind == TokenKind.String)
        {
            Advance();
            return new NcString(token.Text) { Line = token.Line, Column = token.Column };
        }

        if (token.Kind == TokenKind.Identifier)
        {
            if (token.Text is "true" or "false")
            {
                Advance();
                return new NcBool(token.Text == "true")
                {
                    Line = token.Line,
                    Column = token.Column,
                };
            }

            Advance();
            return new NcIdentifier(token.Text) { Line = token.Line, Column = token.Column };
        }

        if (token.Kind == TokenKind.Symbol && token.Text == "(")
        {
            Advance();
            var inner = ParseExpression();
            SkipNewLines();
            Expect(")", "to close the group");
            return inner;
        }

        Error("NC0205", $"unexpected token '{token.Text}'", token.Line, token.Column);
        return null;
    }
}
