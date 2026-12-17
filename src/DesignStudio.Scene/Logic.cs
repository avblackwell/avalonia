using System.Globalization;
using System.Text;

namespace DesignStudio.Scene;

/// <summary>One action a handler runs, as the action builder offers them.</summary>
public abstract record HandlerAction
{
    public static readonly IReadOnlyList<string> Kinds = ["Call Function", "Assign", "Change State", "Set Property", "Print Message"];

    /// <summary><c>target.function()</c>.</summary>
    public sealed record CallFunction(string Target, string Function) : HandlerAction;

    /// <summary><c>target.property = source.sourceProperty</c>.</summary>
    public sealed record Assign(string Target, string Property, string Source, string SourceProperty) : HandlerAction;

    /// <summary><c>target.state = "name"</c>.</summary>
    public sealed record ChangeState(string Target, string State) : HandlerAction;

    /// <summary><c>target.property = value</c>, with the value as written.</summary>
    public sealed record SetProperty(string Target, string Property, string Value) : HandlerAction;

    /// <summary><c>console.log("message")</c>.</summary>
    public sealed record PrintMessage(string Message) : HandlerAction;

    /// <summary>The index of this action's kind in <see cref="Kinds"/>.</summary>
    public int Kind => this switch
    {
        CallFunction => 0,
        Assign => 1,
        ChangeState => 2,
        SetProperty => 3,
        _ => 4,
    };

    /// <summary>An empty action of a kind, aimed at <paramref name="target"/>.</summary>
    public static HandlerAction OfKind(int kind, string target) => kind switch
    {
        0 => new CallFunction(target, ""),
        1 => new Assign(target, "", "", ""),
        2 => new ChangeState(target, ""),
        3 => new SetProperty(target, "", ""),
        _ => new PrintMessage(""),
    };

    public string ToJs() => this switch
    {
        CallFunction c => $"{c.Target}.{c.Function}()",
        Assign a => $"{a.Target}.{a.Property} = {a.Source}.{a.SourceProperty}",
        ChangeState s => $"{s.Target}.state = {Logic.JsString(s.State)}",
        SetProperty p => $"{p.Target}.{p.Property} = {p.Value}",
        PrintMessage m => $"console.log({Logic.JsString(m.Message)})",
        _ => "",
    };

    /// <summary>Reads an action written in one of the shapes <see cref="ToJs"/> writes; null for other code.</summary>
    public static HandlerAction? Parse(string text)
    {
        text = text.Trim().TrimEnd(';').Trim();
        if (text.StartsWith("console.log(", StringComparison.Ordinal) && text.EndsWith(')'))
            return Logic.ParseJsString(text["console.log(".Length..^1]) is { } message ? new PrintMessage(message) : null;
        if (Logic.SplitAssignment(text) is var (left, right))
        {
            if (Logic.Member(left) is not var (target, property))
                return null;
            right = right.Trim();
            if (property == "state" && Logic.ParseJsString(right) is { } state)
                return new ChangeState(target, state);
            if (Logic.Member(right) is var (source, sourceProperty) && !Logic.IsLiteral(right))
                return new Assign(target, property, source, sourceProperty);
            return right.Length == 0 ? null : new SetProperty(target, property, right);
        }
        if (!text.EndsWith("()", StringComparison.Ordinal))
            return null;
        return Logic.Member(text[..^2]) is var (t, function) ? new CallFunction(t, function) : null;
    }
}

public enum Compare { Equal, NotEqual, Greater, Less }

/// <summary><c>a.b === 3</c>, joined to the comparison before it with AND (<paramref name="And"/>) or OR.</summary>
public sealed record Comparison(bool And, string Left, Compare Compare, string Right);

/// <summary>A handler the action builder can show: one action, or one <c>if</c> with an optional <c>else</c>.</summary>
/// <param name="Condition">Empty for no condition.</param>
public sealed record HandlerStatement(IReadOnlyList<Comparison> Condition, HandlerAction Action, HandlerAction? Otherwise = null)
{
    public HandlerStatement(HandlerAction action) : this([], action) { }

    public bool Equals(HandlerStatement? other) =>
        other is not null && Condition.SequenceEqual(other.Condition) && Action == other.Action && Otherwise == other.Otherwise;

    public override int GetHashCode() => HashCode.Combine(Condition.Count, Action, Otherwise);

    public string ToJs()
    {
        if (Condition.Count == 0)
            return Action.ToJs();
        var condition = new StringBuilder();
        for (var i = 0; i < Condition.Count; i++)
        {
            var c = Condition[i];
            if (i > 0)
                condition.Append(c.And ? " && " : " || ");
            condition.Append($"{c.Left} {Logic.Js(c.Compare)} {c.Right}");
        }
        var text = $"if ({condition}) {{\n    {Action.ToJs()}\n}}";
        if (Otherwise is not null)
            text += $" else {{\n    {Otherwise.ToJs()}\n}}";
        return text;
    }

    /// <summary>Reads a handler body written by <see cref="ToJs"/>, or by hand in the same shapes; null for other code.</summary>
    public static HandlerStatement? Parse(string body)
    {
        body = body.Trim();
        // A handler written as a block: `{ ... }`.
        if (body.StartsWith('{') && Logic.Matching(body[1..], '{', '}') is { } end && end == body.Length - 2)
            body = body[1..^1].Trim();
        if (!body.StartsWith("if", StringComparison.Ordinal) || body.Length > 2 && (char.IsLetterOrDigit(body[2]) || body[2] == '_'))
        {
            if (body.Contains('\n') || body.TrimEnd(';').Contains(';'))
                return null;
            return HandlerAction.Parse(body) is { } action ? new HandlerStatement(action) : null;
        }
        var rest = body[2..].TrimStart();
        if (!rest.StartsWith('('))
            return null;
        rest = rest[1..];
        if (Logic.Matching(rest, '(', ')') is not { } close || Logic.ParseCondition(rest[..close]) is not { } condition)
            return null;
        rest = rest[(close + 1)..].TrimStart();
        if (Logic.Block(rest) is not var (then, after))
            return null;
        after = after.Trim();
        HandlerAction? otherwise = null;
        if (after.Length > 0)
        {
            if (!after.StartsWith("else", StringComparison.Ordinal) || Logic.Block(after[4..].TrimStart()) is not var (other, tail) || tail.Trim().Length > 0)
                return null;
            otherwise = other;
        }
        return new HandlerStatement(condition, then, otherwise);
    }
}

/// <summary>Helpers for the action builder's JavaScript.</summary>
public static class Logic
{
    public static readonly IReadOnlyList<string> CompareLabels = ["EQUAL", "NOT EQUAL", "GREATER", "LESS"];

    public static string Js(Compare compare) => compare switch
    {
        Compare.Equal => "===",
        Compare.NotEqual => "!==",
        Compare.Greater => ">",
        _ => "<",
    };

    /// <summary>A JavaScript string literal for <paramref name="text"/>.</summary>
    public static string JsString(string text)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in text)
            sb.Append(c switch { '"' => "\\\"", '\\' => "\\\\", '\n' => "\\n", _ => c.ToString() });
        return sb.Append('"').ToString();
    }

    /// <summary>The text of a single- or double-quoted string literal, or null.</summary>
    public static string? ParseJsString(string text)
    {
        text = text.Trim();
        if (text.Length < 2 || text[0] is not ('"' or '\'') || text[^1] != text[0])
            return null;
        var quote = text[0];
        var sb = new StringBuilder();
        for (var i = 1; i < text.Length - 1; i++)
        {
            var c = text[i];
            if (c == '\\')
            {
                if (++i >= text.Length - 1)
                    return null;
                sb.Append(text[i] switch { 'n' => '\n', 't' => '\t', var o => o });
            }
            else if (c == quote)
                return null;
            else
                sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>The index of the bracket closing the one just before <paramref name="text"/>.</summary>
    internal static int? Matching(string text, char open, char close)
    {
        var depth = 0;
        char? quote = null;
        var escaped = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quote is { } q)
            {
                if (escaped)
                    escaped = false;
                else if (c == '\\')
                    escaped = true;
                else if (c == q)
                    quote = null;
                continue;
            }
            if (c is '"' or '\'' or '`')
                quote = c;
            else if (c == open)
                depth++;
            else if (c == close)
            {
                if (depth == 0)
                    return i;
                depth--;
            }
        }
        return null;
    }

    /// <summary><c>{ action }</c> or a bare action up to a newline, and what follows.</summary>
    internal static (HandlerAction Action, string After)? Block(string text)
    {
        if (text.StartsWith('{'))
        {
            var inner = text[1..];
            if (Matching(inner, '{', '}') is not { } close || HandlerAction.Parse(inner[..close]) is not { } action)
                return null;
            return (action, inner[(close + 1)..]);
        }
        var end = text.IndexOf('\n');
        if (end < 0)
            end = text.Length;
        return HandlerAction.Parse(text[..end]) is { } bare ? (bare, text[end..]) : null;
    }

    internal static List<Comparison>? ParseCondition(string text)
    {
        var result = new List<Comparison>();
        var rest = text.Trim();
        var and = true;
        while (true)
        {
            var (a, o) = (rest.IndexOf("&&", StringComparison.Ordinal), rest.IndexOf("||", StringComparison.Ordinal));
            string part;
            (bool And, string After)? next = null;
            if (a >= 0 && (o < 0 || a < o))
            {
                part = rest[..a];
                next = (true, rest[(a + 2)..]);
            }
            else if (o >= 0)
            {
                part = rest[..o];
                next = (false, rest[(o + 2)..]);
            }
            else
                part = rest;
            (string Op, Compare Compare)[] ops = [("===", Compare.Equal), ("!==", Compare.NotEqual), ("==", Compare.Equal), ("!=", Compare.NotEqual), (">", Compare.Greater), ("<", Compare.Less)];
            var found = ops.Select(x => (At: part.IndexOf(x.Op, StringComparison.Ordinal), x.Op, x.Compare)).FirstOrDefault(x => x.At >= 0);
            if (found.Op is null)
                return null;
            var left = part[..found.At].Trim();
            var right = part[(found.At + found.Op.Length)..].Trim();
            if (left.Length == 0 || right.Length == 0 || part.Contains('('))
                return null;
            result.Add(new Comparison(and, left, found.Compare, right));
            if (next is not { } n)
                return result;
            (and, rest) = (n.And, n.After.Trim());
        }
    }

    private static bool Ident(string s) =>
        s.Length > 0 && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') && !char.IsAsciiDigit(s[0]);

    /// <summary><c>a.b.c</c> as (<c>a.b</c>, <c>c</c>), when every part is an identifier.</summary>
    internal static (string Target, string Property)? Member(string text)
    {
        text = text.Trim();
        var dot = text.LastIndexOf('.');
        if (dot < 0)
            return null;
        var (target, property) = (text[..dot], text[(dot + 1)..]);
        return target.Split('.').All(Ident) && Ident(property) ? (target, property) : null;
    }

    /// <summary>Splits <c>a.b = c</c> at its single <c>=</c>, not <c>==</c>, <c>&lt;=</c> and the like.</summary>
    internal static (string Left, string Right)? SplitAssignment(string text)
    {
        var at = text.IndexOf('=');
        if (at < 0)
            return null;
        var before = at > 0 ? text[at - 1] : '\0';
        var after = at + 1 < text.Length ? text[at + 1] : '\0';
        if (before is '=' or '!' or '<' or '>' || after == '=')
            return null;
        return (text[..at], text[(at + 1)..]);
    }

    internal static bool IsLiteral(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
        || text is "true" or "false" or "null" or "undefined" || text.StartsWith('"') || text.StartsWith('\'');
}
