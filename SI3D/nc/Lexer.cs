using System.Text;

namespace SE3D.Nc;

/// <summary>Kind of a lexical token in an .nc source file.</summary>
public enum TokenKind
{
    Identifier,
    Number,
    String,
    Symbol,
    NewLine,
    EndOfFile,
}

public readonly record struct Token(TokenKind Kind, string Text, int Line, int Column)
{
    public override string ToString() => $"{Kind}({Text}) @{Line}:{Column}";
}

/// <summary>
/// Hand-written lexer for nc. Kept intentionally small: nc is a thin sugar
/// layer, so the token set is tiny and the error messages matter more than
/// tokenising speed.
/// </summary>
public sealed class Lexer
{
    private static readonly string[] MultiCharSymbols =
    {
        "==", "!=", "<=", ">=", "+=", "-=", "*=", "/=", "&&", "||", "->",
    };

    private readonly string _source;
    private int _index;
    private int _line = 1;
    private int _column = 1;

    public Lexer(string source)
    {
        _source = source ?? string.Empty;
    }

    public List<Token> Tokenize()
    {
        var tokens = new List<Token>();

        while (true)
        {
            var token = Next();
            tokens.Add(token);
            if (token.Kind == TokenKind.EndOfFile)
            {
                return tokens;
            }
        }
    }

    private char Current => _index < _source.Length ? _source[_index] : '\0';

    private char Peek(int offset = 1)
        => _index + offset < _source.Length ? _source[_index + offset] : '\0';

    private void Advance()
    {
        if (_index >= _source.Length)
        {
            return;
        }

        if (_source[_index] == '\n')
        {
            _line++;
            _column = 1;
        }
        else
        {
            _column++;
        }

        _index++;
    }

    private Token Next()
    {
        SkipWhitespaceAndComments();

        if (_index >= _source.Length)
        {
            return new Token(TokenKind.EndOfFile, string.Empty, _line, _column);
        }

        var startLine = _line;
        var startColumn = _column;
        var c = Current;

        if (c == '\n')
        {
            Advance();
            return new Token(TokenKind.NewLine, "\n", startLine, startColumn);
        }

        if (char.IsDigit(c) || (c == '.' && char.IsDigit(Peek())))
        {
            return ReadNumber(startLine, startColumn);
        }

        if (c == '"')
        {
            return ReadString(startLine, startColumn);
        }

        if (IsIdentifierStart(c))
        {
            return ReadIdentifier(startLine, startColumn);
        }

        foreach (var symbol in MultiCharSymbols)
        {
            if (string.CompareOrdinal(_source, _index, symbol, 0, symbol.Length) == 0)
            {
                for (var i = 0; i < symbol.Length; i++)
                {
                    Advance();
                }
                return new Token(TokenKind.Symbol, symbol, startLine, startColumn);
            }
        }

        Advance();
        return new Token(TokenKind.Symbol, c.ToString(), startLine, startColumn);
    }

    private void SkipWhitespaceAndComments()
    {
        while (_index < _source.Length)
        {
            var c = Current;

            if (c is ' ' or '\t' or '\r')
            {
                Advance();
                continue;
            }

            // Line comment.
            if (c == '/' && Peek() == '/')
            {
                while (_index < _source.Length && Current != '\n')
                {
                    Advance();
                }
                continue;
            }

            // Block comment.
            if (c == '/' && Peek() == '*')
            {
                Advance();
                Advance();
                while (_index < _source.Length)
                {
                    if (Current == '*' && Peek() == '/')
                    {
                        Advance();
                        Advance();
                        break;
                    }
                    Advance();
                }
                continue;
            }

            break;
        }
    }

    private Token ReadNumber(int line, int column)
    {
        var start = _index;

        while (char.IsDigit(Current))
        {
            Advance();
        }

        if (Current == '.')
        {
            Advance();
            while (char.IsDigit(Current))
            {
                Advance();
            }
        }

        if (Current is 'e' or 'E')
        {
            var save = _index;
            Advance();
            if (Current is '+' or '-')
            {
                Advance();
            }
            if (char.IsDigit(Current))
            {
                while (char.IsDigit(Current))
                {
                    Advance();
                }
            }
            else
            {
                _index = save;
            }
        }

        // Numeric suffixes used by C#: 5f, 2.5d, 10m.
        while (Current is 'f' or 'F' or 'd' or 'D' or 'm' or 'M' or 'u' or 'U' or 'l' or 'L')
        {
            Advance();
        }

        return new Token(TokenKind.Number, _source[start.._index], line, column);
    }

    private Token ReadString(int line, int column)
    {
        Advance();  // opening quote
        var builder = new StringBuilder();

        while (_index < _source.Length && Current != '"')
        {
            if (Current == '\\')
            {
                Advance();
                builder.Append(Current switch
                {
                    'n' => '\n',
                    'r' => '\r',
                    't' => '\t',
                    '"' => '"',
                    '\\' => '\\',
                    _ => Current,
                });
                Advance();
                continue;
            }

            builder.Append(Current);
            Advance();
        }

        if (_index < _source.Length)
        {
            Advance();  // closing quote
        }

        return new Token(TokenKind.String, builder.ToString(), line, column);
    }

    private Token ReadIdentifier(int line, int column)
    {
        var start = _index;
        while (IsIdentifierPart(Current))
        {
            Advance();
        }

        return new Token(TokenKind.Identifier, _source[start.._index], line, column);
    }

    private static bool IsIdentifierStart(char c)
        => char.IsLetter(c) || c == '_';

    private static bool IsIdentifierPart(char c)
        => char.IsLetterOrDigit(c) || c == '_';
}

/// <summary>A structured compiler diagnostic with position and hint.</summary>
public sealed record NcDiagnostic(string Code, string Message, int Line, int Column,
    string? Hint = null)
{
    public override string ToString()
    {
        var hint = Hint is null ? string.Empty : $"\n    hint: {Hint}";
        return $"error {Code}: {Message} (line {Line}, column {Column}){hint}";
    }
}
