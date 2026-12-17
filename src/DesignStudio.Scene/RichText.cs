using System.Globalization;
using System.Text;

namespace DesignStudio.Scene;

/// <summary>How a range of text differs from the item's own font and color.</summary>
public sealed record SpanStyle(bool? Bold = null, bool? Italic = null, bool? Underline = null, bool? Strike = null, Rgba? Color = null)
{
    public static readonly SpanStyle Plain = new();

    public bool IsPlain => this == Plain;

    /// <summary>This style with whatever <paramref name="over"/> sets on top.</summary>
    public SpanStyle Merged(SpanStyle over) =>
        new(over.Bold ?? Bold, over.Italic ?? Italic, over.Underline ?? Underline, over.Strike ?? Strike, over.Color ?? Color);
}

/// <summary>A styled range of <see cref="Styled.Text"/>, by UTF-16 index.</summary>
public sealed record TextSpan(int Start, int Length, SpanStyle Style)
{
    public int End => Start + Length;
}

/// <summary>Text to draw: the visible characters and the ranges with their own style.</summary>
public sealed record Styled(string Text, IReadOnlyList<TextSpan> Spans);

/// <summary>
/// Styled text in Text items: the HTML subset Qt draws for <c>Text.RichText</c> and <c>Text.StyledText</c>, a little
/// Markdown for <c>Text.MarkdownText</c>, and Qt's guess for <c>Text.AutoText</c>. Port of <c>scene::rich_text</c>.
/// </summary>
public static class RichText
{
    private static readonly HashSet<string> Tags =
    [
        "a", "b", "big", "blockquote", "body", "br", "center", "code", "dd", "del", "div", "dl", "dt", "em", "font",
        "h1", "h2", "h3", "h4", "h5", "h6", "head", "hr", "html", "i", "img", "kbd", "li", "meta", "nobr", "ol", "p",
        "pre", "qt", "s", "samp", "small", "span", "strike", "strong", "sub", "sup", "table", "td", "th", "title", "tr",
        "tt", "u", "ul", "var",
    ];

    /// <summary>Qt's <c>mightBeRichText</c>: a known tag in the first line.</summary>
    public static bool MightBeRich(string text)
    {
        var first = text.Split('\n')[0];
        var rest = first;
        int at;
        while ((at = rest.IndexOf('<')) >= 0)
        {
            rest = rest[(at + 1)..];
            var tag = rest.TrimStart('/');
            var name = new string(tag.TakeWhile(c => char.IsAsciiLetterOrDigit(c) || c == '!').ToArray()).ToLowerInvariant();
            if (name.StartsWith('!'))
                return true;
            var after = tag.Length > name.Length ? tag[name.Length] : '\0';
            if (Tags.Contains(name) && after is '>' or ' ' or '/')
                return true;
        }
        return false;
    }

    /// <summary>The text an item of <paramref name="format"/> (<c>Text.AutoText</c>, <c>Text.RichText</c>, ...)
    /// shows, or null when it shows the text as it is.</summary>
    public static Styled? Format(string text, string format) => format.Replace("Text.", "") switch
    {
        "RichText" or "StyledText" => ParseHtml(text),
        "MarkdownText" => ParseMarkdown(text),
        "AutoText" or "" when MightBeRich(text) => ParseHtml(text),
        _ => null,
    };

    private sealed class Builder
    {
        public readonly StringBuilder Text = new();
        public readonly List<TextSpan> Spans = [];
        public readonly List<(string Name, SpanStyle Style)> Stack = [];

        private SpanStyle Style => Stack.Aggregate(SpanStyle.Plain, (style, open) => style.Merged(open.Style));

        public void Push(string text)
        {
            if (text.Length == 0)
                return;
            var start = Text.Length;
            Text.Append(text);
            var style = Style;
            if (style.IsPlain)
                return;
            if (Spans.Count > 0 && Spans[^1].End == start && Spans[^1].Style == style)
                Spans[^1] = Spans[^1] with { Length = Spans[^1].Length + text.Length };
            else
                Spans.Add(new TextSpan(start, text.Length, style));
        }

        public bool EndsWith(char c) => Text.Length > 0 && Text[^1] == c;

        public void LineBreak()
        {
            if (EndsWith(' '))
            {
                Text.Length--;
                Clip();
            }
            Text.Append('\n');
        }

        public void Close(string name)
        {
            var at = Stack.FindLastIndex(open => open.Name == name);
            if (at >= 0)
                Stack.RemoveRange(at, Stack.Count - at);
        }

        public void Clip()
        {
            var length = Text.Length;
            for (var i = Spans.Count - 1; i >= 0; i--)
            {
                var end = Math.Min(Spans[i].End, length);
                if (end <= Spans[i].Start)
                    Spans.RemoveAt(i);
                else
                    Spans[i] = Spans[i] with { Length = end - Spans[i].Start };
            }
        }

        public Styled Done()
        {
            while (Text.Length > 0 && Text[^1] is '\n' or ' ')
                Text.Length--;
            Clip();
            return new Styled(Text.ToString(), Spans.ToList());
        }
    }

    /// <summary>The HTML subset Qt draws: b, strong, i, em, u, s, strike, del, a, font color, span style, headings,
    /// br and p, with entities, and runs of whitespace shown as one space.</summary>
    public static Styled ParseHtml(string source)
    {
        var b = new Builder();
        var rest = source;
        while (rest.Length > 0)
        {
            if (rest[0] == '<')
            {
                var end = rest.IndexOf('>');
                if (end < 0)
                {
                    b.Push(Decode(rest));
                    break;
                }
                var tag = rest[1..end];
                rest = rest[(end + 1)..];
                if (tag.StartsWith('!'))
                    continue;
                var closing = tag.StartsWith('/');
                tag = tag.TrimStart('/').TrimEnd('/');
                var space = tag.IndexOfAny([' ', '\t', '\n', '\r']);
                var (name, attrs) = space < 0 ? (tag, "") : (tag[..space], tag[(space + 1)..]);
                name = name.ToLowerInvariant();
                if (closing)
                {
                    b.Close(name);
                    if (name is "p" or "div" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" && b.Text.Length > 0)
                        b.LineBreak();
                    continue;
                }
                if (name == "br")
                {
                    b.LineBreak();
                    continue;
                }
                if (name is "p" or "div" && b.Text.Length > 0 && !b.EndsWith('\n'))
                    b.LineBreak();
                var style = name switch
                {
                    "b" or "strong" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "th" => new SpanStyle(Bold: true),
                    "i" or "em" or "var" or "cite" => new SpanStyle(Italic: true),
                    "u" => new SpanStyle(Underline: true),
                    "s" or "strike" or "del" => new SpanStyle(Strike: true),
                    "a" => new SpanStyle(Underline: true, Color: Rgba.Rgb(0x0000ff)),
                    "font" => new SpanStyle(Color: Attribute(attrs, "color") is { } c ? Rgba.Parse(c) : null),
                    _ => SpanStyle.Plain,
                };
                style = style.Merged(Css(Attribute(attrs, "style")));
                if (name is not ("img" or "hr" or "meta"))
                    b.Stack.Add((name, style));
                continue;
            }
            var next = rest.IndexOf('<');
            if (next < 0)
                next = rest.Length;
            var chunk = Decode(rest[..next]);
            rest = rest[next..];
            var text = new StringBuilder();
            foreach (var c in chunk)
            {
                if (char.IsWhiteSpace(c) && c != ' ')
                {
                    char? last = text.Length > 0 ? text[^1] : b.Text.Length > 0 ? b.Text[^1] : null;
                    if (last is not (null or ' ' or '\n'))
                        text.Append(' ');
                }
                else
                    text.Append(c);
            }
            b.Push(text.ToString());
        }
        return b.Done();
    }

    /// <summary>The value of <c>name="..."</c> (or '...', or bare) in a tag's attributes.</summary>
    private static string? Attribute(string attrs, string name)
    {
        var lower = attrs.ToLowerInvariant();
        var search = 0;
        int found;
        while ((found = lower.IndexOf(name, search, StringComparison.Ordinal)) >= 0)
        {
            search = found + name.Length;
            var beforeOk = found == 0 || char.IsWhiteSpace(lower[found - 1]);
            var rest = attrs[search..].TrimStart();
            if (!beforeOk || !rest.StartsWith('='))
                continue;
            rest = rest[1..].TrimStart();
            if (rest.Length > 0 && rest[0] is '"' or '\'')
            {
                var quote = rest[0];
                var close = rest.IndexOf(quote, 1);
                return close < 0 ? rest[1..] : rest[1..close];
            }
            return rest.Split([' ', '\t', '\n'], 2)[0];
        }
        return null;
    }

    /// <summary>The parts of a style attribute Qt applies to text runs.</summary>
    private static SpanStyle Css(string? style)
    {
        var output = SpanStyle.Plain;
        foreach (var declaration in (style ?? "").Split(';'))
        {
            var colon = declaration.IndexOf(':');
            if (colon < 0)
                continue;
            var value = declaration[(colon + 1)..].Trim().ToLowerInvariant();
            output = declaration[..colon].Trim().ToLowerInvariant() switch
            {
                "color" => output with { Color = Rgba.Parse(value) },
                "font-weight" => output with { Bold = value is "bold" or "bolder" || (int.TryParse(value, out var w) && w >= 600) },
                "font-style" => output with { Italic = value is "italic" or "oblique" },
                "text-decoration" => output with { Underline = value.Contains("underline"), Strike = value.Contains("line-through") },
                _ => output,
            };
        }
        return output;
    }

    /// <summary>&amp;amp;, &amp;lt;, &amp;#65; and friends.</summary>
    public static string Decode(string text)
    {
        var output = new StringBuilder(text.Length);
        var i = 0;
        while (i < text.Length)
        {
            if (text[i] != '&')
            {
                output.Append(text[i++]);
                continue;
            }
            var semi = text.IndexOf(';', i + 1);
            string? decoded = null;
            if (semi > i && semi - i - 1 <= 10)
            {
                var name = text[(i + 1)..semi];
                decoded = name switch
                {
                    "amp" => "&",
                    "lt" => "<",
                    "gt" => ">",
                    "quot" => "\"",
                    "apos" => "'",
                    "nbsp" => " ",
                    _ when name.StartsWith('#') => Code(name[1..]),
                    _ => null,
                };
            }
            if (decoded is null)
            {
                output.Append('&');
                i++;
                continue;
            }
            output.Append(decoded);
            i = semi + 1;
        }
        return output.ToString();

        static string? Code(string number)
        {
            var ok = number.StartsWith('x') || number.StartsWith('X')
                ? int.TryParse(number[1..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code)
                : int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out code);
            return ok && code is > 0 and <= 0x10ffff && (code < 0xd800 || code > 0xdfff) ? char.ConvertFromUtf32(code) : null;
        }
    }

    /// <summary>Inline Markdown: **bold**, *italic*, _italic_, ~~struck~~, `code`, and paragraphs separated by blank
    /// lines.</summary>
    public static Styled ParseMarkdown(string source)
    {
        var b = new Builder();
        var paragraphs = source.Replace("\r", "").Split("\n\n")
            .Select(p => string.Join(" ", p.Split('\n').Select(line => line.TrimStart('#').Trim())))
            .Where(p => p.Length > 0).ToList();
        string[] markers = ["**", "__", "~~", "*", "_", "`"];
        for (var i = 0; i < paragraphs.Count; i++)
        {
            if (i > 0)
                b.LineBreak();
            var rest = paragraphs[i];
            var text = new StringBuilder();
            while (rest.Length > 0)
            {
                var marker = markers.FirstOrDefault(m => rest.StartsWith(m, StringComparison.Ordinal));
                if (marker is not null)
                {
                    var name = "md" + marker;
                    var open = b.Stack.Any(s => s.Name == name);
                    // Only a marker that is closed later opens a span.
                    if (open || rest[marker.Length..].Contains(marker, StringComparison.Ordinal))
                    {
                        b.Push(text.ToString());
                        text.Clear();
                        if (open)
                            b.Close(name);
                        else
                            b.Stack.Add((name, marker switch
                            {
                                "**" or "__" => new SpanStyle(Bold: true),
                                "~~" => new SpanStyle(Strike: true),
                                "`" => SpanStyle.Plain,
                                _ => new SpanStyle(Italic: true),
                            }));
                        rest = rest[marker.Length..];
                        continue;
                    }
                }
                text.Append(rest[0]);
                rest = rest[1..];
            }
            b.Push(text.ToString());
            b.Stack.Clear();
        }
        return new Styled(b.Text.ToString(), b.Spans.ToList());
    }
}
