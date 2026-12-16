namespace DesignStudio.Scene.Qml;

/// <summary>Where parsing failed, 1-based.</summary>
public sealed record SyntaxError(int Line, int Column, string Message)
{
    public override string ToString() => $"{Line}:{Column}: {Message}";
}

public sealed class QmlSyntaxException(SyntaxError error) : Exception(error.ToString())
{
    public SyntaxError Error { get; } = error;
}

/// <summary>A parsed file: its header, root object and footer.</summary>
public sealed record QmlFile(string Header, QmlObject Root, string Footer);

/// <summary><c>Type { ... }</c>. <see cref="TypeName"/> may be qualified, such as QtQuick.Rectangle.</summary>
public sealed record QmlObject(string TypeName, IReadOnlyList<QmlNode> Nodes)
{
    public IEnumerable<QmlMember> Members => Nodes.OfType<QmlNode.Member>().Select(m => m.Value);
}

/// <summary>One entry in an object body or array, in source order.</summary>
public abstract record QmlNode
{
    public sealed record Blank : QmlNode;
    public sealed record Comment(string Text) : QmlNode;
    public sealed record Member(QmlMember Value) : QmlNode;
}

/// <param name="Text">The whole member, verbatim, without a trailing comment or separator.</param>
/// <param name="Column">0-based column the member starts at, so multi-line text can be re-indented.</param>
public sealed record QmlMember(QmlMemberKind Kind, string Text, int Column, int Offset);

public abstract record QmlMemberKind
{
    /// <summary><c>Type { ... }</c>.</summary>
    public sealed record Object(QmlObject Value) : QmlMemberKind;
    /// <summary><c>name: value</c>, where name may be dotted.</summary>
    public sealed record Property(string Name, QmlValue Value) : QmlMemberKind;
    /// <summary><c>font { pixelSize: 12 }</c>.</summary>
    public sealed record Group(string Name, IReadOnlyList<QmlNode> Nodes) : QmlMemberKind;
    /// <summary>Declarations and anything else the editor only preserves: <c>property int x: 1</c>,
    /// <c>signal clicked()</c>, <c>function f() {}</c>, <c>Behavior on x {}</c>.</summary>
    public sealed record Other : QmlMemberKind;
}

public abstract record QmlValue
{
    /// <summary>A JavaScript expression or block, verbatim.</summary>
    public sealed record Expr(string Source) : QmlValue;
    public sealed record Object(QmlObject Value) : QmlValue;
    /// <summary><c>[ A {}, B {} ]</c>: an array of objects.</summary>
    public sealed record Array(IReadOnlyList<QmlNode> Nodes) : QmlValue;
}

/// <summary>
/// A structural QML parser, ported from the Rust editor's <c>qml/syntax.rs</c>. It reads the
/// header, objects, their members and where comments and blank lines sit, and keeps every
/// JavaScript expression as source text. Nothing is interpreted, so any expression, function
/// or handler survives a round trip as long as its brackets, strings and comments balance.
/// </summary>
public sealed class QmlParser
{
    private static readonly string[] DeclarationKeywords =
        ["property", "readonly", "default", "required", "signal", "function", "enum", "component", "inline"];

    private readonly string _src;
    private int _pos;

    private QmlParser(string src) => _src = src;

    public static QmlFile Parse(string src) => new QmlParser(src).ParseFile();

    private char? Peek(int offset = 0) => _pos + offset < _src.Length ? _src[_pos + offset] : null;

    private QmlSyntaxException ErrorAt(int pos, string message)
    {
        pos = Math.Min(pos, _src.Length);
        var before = _src.AsSpan(0, pos);
        var line = before.Count('\n') + 1;
        var lineStart = before.LastIndexOf('\n') + 1;
        return new QmlSyntaxException(new SyntaxError(line, pos - lineStart + 1, message));
    }

    private QmlSyntaxException Error(string message) => ErrorAt(_pos, message);

    private int ColumnOf(int pos) => pos - (_src.LastIndexOf('\n', Math.Max(0, pos - 1)) + 1);

    private void SkipInlineSpace()
    {
        while (Peek() is ' ' or '\t' or '\r')
            _pos++;
    }

    private void SkipSpaceAndComments()
    {
        while (true)
        {
            switch (Peek())
            {
                case ' ' or '\t' or '\r' or '\n':
                    _pos++;
                    break;
                case '/' when Peek(1) is '/' or '*':
                    SkipComment();
                    break;
                default:
                    return;
            }
        }
    }

    private void SkipComment()
    {
        var start = _pos;
        if (Peek(1) == '/')
        {
            while (Peek() is not (null or '\n'))
                _pos++;
        }
        else
        {
            var end = _src.IndexOf("*/", _pos + 2, StringComparison.Ordinal);
            if (end < 0)
                throw ErrorAt(start, "unclosed comment");
            _pos = end + 2;
        }
    }

    private static bool IsIdentStart(char c) => char.IsAsciiLetter(c) || c is '_' or '$' || c >= 0x80;
    private static bool IsIdentChar(char c) => IsIdentStart(c) || char.IsAsciiDigit(c);

    private string? Ident()
    {
        var start = _pos;
        if (Peek() is not { } c || !IsIdentStart(c))
            return null;
        while (Peek() is { } d && IsIdentChar(d))
            _pos++;
        return _src[start.._pos];
    }

    private string? DottedIdent()
    {
        var start = _pos;
        if (Ident() is null)
            return null;
        while (Peek() == '.' && Peek(1) is { } c && IsIdentStart(c))
        {
            _pos++;
            Ident();
        }
        return _src[start.._pos];
    }

    /// <summary>Whether an object starts at the cursor: a dotted name whose last part starts with an uppercase letter, then <c>{</c>.</summary>
    private bool AtObjectStart()
    {
        var start = _pos;
        try
        {
            var name = DottedIdent();
            if (name is null || !char.IsAsciiLetterUpper(name[(name.LastIndexOf('.') + 1)..][0]))
                return false;
            SkipSpaceAndComments();
            return Peek() == '{';
        }
        catch (QmlSyntaxException)
        {
            return false;
        }
        finally
        {
            _pos = start;
        }
    }

    private QmlFile ParseFile()
    {
        while (true)
        {
            SkipSpaceAndComments();
            var start = _pos;
            var word = Ident();
            if (word is "import" or "pragma")
            {
                while (Peek() is not (null or '\n'))
                    _pos++;
                continue;
            }
            if (word is not null)
            {
                _pos = start;
                break;
            }
            throw Peek() is null ? Error("the file has no root object") : Error("expected an import or the root object");
        }
        var rootStart = _pos;
        if (!AtObjectStart())
            throw Error("expected the root object, such as `Rectangle {`");
        var root = ParseObject();
        var footerStart = _pos;
        SkipSpaceAndComments();
        if (Peek() is not null)
            throw Error("unexpected text after the root object");
        return new QmlFile(_src[..rootStart], root, _src[footerStart..]);
    }

    private QmlObject ParseObject()
    {
        var typeName = DottedIdent()!;
        SkipSpaceAndComments();
        var open = _pos;
        _pos++;
        return new QmlObject(typeName, ParseNodes('}', open));
    }

    private List<QmlNode> ParseNodes(char close, int open)
    {
        var nodes = new List<QmlNode>();
        while (true)
        {
            var newlines = 0;
            while (true)
            {
                var c = Peek();
                if (c == '\n')
                {
                    newlines++;
                    _pos++;
                }
                else if (c is ' ' or '\t' or '\r')
                    _pos++;
                else if (c is ';' or ',')
                {
                    newlines = 0;
                    _pos++;
                }
                else
                    break;
            }
            for (var i = 1; i < newlines; i++)
                nodes.Add(new QmlNode.Blank());
            var next = Peek();
            if (next is null)
                throw ErrorAt(open, $"this is never closed by `{close}`");
            if (next == close)
            {
                _pos++;
                return nodes;
            }
            if (next == '/' && Peek(1) is '/' or '*')
            {
                var start = _pos;
                SkipComment();
                nodes.Add(new QmlNode.Comment(_src[start.._pos]));
                continue;
            }
            nodes.Add(new QmlNode.Member(ParseMember()));
        }
    }

    private QmlMember ParseMember()
    {
        var start = _pos;
        var column = ColumnOf(start);
        QmlMemberKind kind;
        var word = DottedIdent() ?? throw Error("expected a property, object or declaration");
        if (DeclarationKeywords.Contains(word) && !AtColon())
        {
            // `property int x: 1` is a declaration, but `property: "x"` is a property named `property`.
            _pos = start;
            ScanExpression();
            kind = new QmlMemberKind.Other();
        }
        else
        {
            SkipInlineSpace();
            var c = Peek();
            if (c == '{')
            {
                var last = word[(word.LastIndexOf('.') + 1)..];
                if (char.IsAsciiLetterUpper(last[0]))
                {
                    _pos = start;
                    kind = new QmlMemberKind.Object(ParseObject());
                }
                else
                {
                    var open = _pos;
                    _pos++;
                    kind = new QmlMemberKind.Group(word, ParseNodes('}', open));
                }
            }
            else if (c == ':')
            {
                _pos++;
                SkipSpaceAndComments();
                kind = new QmlMemberKind.Property(word, ParseValue());
            }
            else
            {
                _pos = start;
                if (AtObjectStart())
                    kind = new QmlMemberKind.Object(ParseObject());
                else
                {
                    // `Behavior on x { }` and other forms the editor only keeps.
                    ScanExpression();
                    kind = new QmlMemberKind.Other();
                }
            }
        }
        var text = _src[start.._pos];
        if (text.Length == 0)
            throw Error("expected a property, object or declaration");
        // A `// comment` later on the same line belongs to the member; skip it.
        var probe = _pos;
        while (probe < _src.Length && _src[probe] is ' ' or '\t' or '\r' or ';' or ',')
            probe++;
        if (probe + 1 < _src.Length && _src[probe] == '/' && _src[probe + 1] == '/')
        {
            while (probe < _src.Length && _src[probe] != '\n')
                probe++;
            _pos = probe;
        }
        return new QmlMember(kind, text, column, start);
    }

    private bool AtColon() => _src.AsSpan(_pos).TrimStart(" \t").StartsWith(":");

    private QmlValue ParseValue()
    {
        if (AtObjectStart())
            return new QmlValue.Object(ParseObject());
        if (Peek() == '[')
        {
            var arrayStart = _pos;
            _pos++;
            SkipSpaceAndComments();
            if (AtObjectStart())
            {
                _pos = arrayStart + 1;
                try
                {
                    var nodes = ParseNodes(']', arrayStart);
                    if (nodes.OfType<QmlNode.Member>().All(m => m.Value.Kind is QmlMemberKind.Object))
                        return new QmlValue.Array(nodes);
                }
                catch (QmlSyntaxException)
                {
                    // Not an array of objects: read it as an expression.
                }
            }
            _pos = arrayStart;
        }
        var start = _pos;
        ScanExpression();
        if (_pos == start)
            throw Error("expected a value");
        return new QmlValue.Expr(_src[start.._pos]);
    }

    private static bool ContinuesAfter(char c) => "=+-*/%&|^!~?:<>,.([{".Contains(c);
    private static bool RegexMayFollow(char c) => "(,=:[!&|?{};+-*%<>~^".Contains(c);

    /// <summary>Moves past a JavaScript expression, statement block or declaration. It ends at
    /// <c>;</c>, at an unmatched closing bracket, or at a newline the expression cannot continue past.</summary>
    private void ScanExpression()
    {
        var stack = new Stack<(char Open, int Pos)>();
        char? last = null;
        var end = _pos;
        while (true)
        {
            if (Peek() is not { } c)
            {
                if (stack.Count > 0)
                    throw ErrorAt(stack.Peek().Pos, "this bracket is never closed");
                break;
            }
            if (c == '\n' && stack.Count == 0)
            {
                if ((last is { } l && ContinuesAfter(l)) || NextLineContinues())
                {
                    _pos++;
                    continue;
                }
                break;
            }
            if (c is ';' or ',' && stack.Count == 0)
                break;
            switch (c)
            {
                case '}' or ']' or ')':
                {
                    if (stack.Count == 0)
                        goto done;
                    var open = stack.Pop().Open;
                    var expected = open switch { '{' => '}', '[' => ']', _ => ')' };
                    if (c != expected)
                        throw Error($"expected `{expected}` but found `{c}`");
                    _pos++;
                    last = c;
                    end = _pos;
                    break;
                }
                case '{' or '[' or '(':
                    stack.Push((c, _pos));
                    _pos++;
                    last = c;
                    end = _pos;
                    break;
                case '"' or '\'':
                    SkipString(c);
                    last = '"';
                    end = _pos;
                    break;
                case '`':
                    SkipTemplate();
                    last = '"';
                    end = _pos;
                    break;
                case '/' when Peek(1) is '/' or '*':
                    SkipComment();
                    break;
                case '/' when last is null || RegexMayFollow(last.Value):
                    SkipRegex();
                    last = '"';
                    end = _pos;
                    break;
                case ' ' or '\t' or '\r' or '\n':
                    _pos++;
                    break;
                default:
                {
                    // `count++` ends a statement; a lone `+` does not.
                    var postfix = c is '+' or '-' && end == _pos && last == c;
                    _pos++;
                    last = postfix ? '"' : c;
                    end = _pos;
                    break;
                }
            }
        }
        done:
        _pos = end;
    }

    private bool NextLineContinues()
    {
        var next = _src.AsSpan(_pos).TrimStart();
        if (next.StartsWith("//") || next.StartsWith("/*") || next.IsEmpty)
            return false;
        return "?:.+-*%&|=<>^".Contains(next[0]);
    }

    private void SkipString(char quote)
    {
        var start = _pos;
        _pos++;
        while (true)
        {
            switch (Peek())
            {
                case null:
                    throw ErrorAt(start, "unclosed string");
                case '\\':
                    _pos += 2;
                    break;
                case var c when c == quote:
                    _pos++;
                    return;
                default:
                    _pos++;
                    break;
            }
        }
    }

    private void SkipTemplate()
    {
        var start = _pos;
        _pos++;
        while (true)
        {
            switch (Peek())
            {
                case null:
                    throw ErrorAt(start, "unclosed template string");
                case '\\':
                    _pos += 2;
                    break;
                case '`':
                    _pos++;
                    return;
                case '$' when Peek(1) == '{':
                    _pos += 2;
                    ScanExpression();
                    SkipSpaceAndComments();
                    if (Peek() != '}')
                        throw ErrorAt(start, "unclosed template string");
                    _pos++;
                    break;
                default:
                    _pos++;
                    break;
            }
        }
    }

    private void SkipRegex()
    {
        var start = _pos;
        _pos++;
        var inClass = false;
        while (true)
        {
            switch (Peek())
            {
                case null or '\n':
                    throw ErrorAt(start, "unclosed regular expression");
                case '\\':
                    _pos += 2;
                    break;
                case '[':
                    inClass = true;
                    _pos++;
                    break;
                case ']':
                    inClass = false;
                    _pos++;
                    break;
                case '/' when !inClass:
                    _pos++;
                    while (Peek() is { } f && char.IsAsciiLetter(f))
                        _pos++;
                    return;
                default:
                    _pos++;
                    break;
            }
        }
    }
}
