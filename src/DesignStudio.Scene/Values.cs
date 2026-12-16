using System.Globalization;

namespace DesignStudio.Scene;

/// <summary>An RGBA color with components in 0..1.</summary>
public readonly record struct Rgba(float R, float G, float B, float A = 1f)
{
    /// <summary>An opaque color from 0xRRGGBB.</summary>
    public static Rgba Rgb(uint hex) =>
        new(((hex >> 16) & 0xff) / 255f, ((hex >> 8) & 0xff) / 255f, (hex & 0xff) / 255f);

    /// <summary>Parses #RGB, #RRGGBB, QML's #AARRGGBB, or an SVG color name.</summary>
    public static Rgba? Parse(string text)
    {
        text = text.Trim();
        if (!text.StartsWith('#'))
            return NamedColors.Get(text);
        var digits = text[1..];
        if (digits.Length == 3)
            digits = string.Concat(digits.Select(c => $"{c}{c}"));
        if (!uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
            return null;
        return digits.Length switch
        {
            6 => Rgb(value),
            8 => Rgb(value & 0xffffff) with { A = (value >> 24) / 255f },
            _ => null,
        };
    }

    /// <summary>Formats as #rrggbb, or #aarrggbb when not opaque, like QML.</summary>
    public string ToHex()
    {
        static byte Byte(float v) => (byte)Math.Round(Math.Clamp(v, 0f, 1f) * 255f);
        return Byte(A) == 255
            ? $"#{Byte(R):x2}{Byte(G):x2}{Byte(B):x2}"
            : $"#{Byte(A):x2}{Byte(R):x2}{Byte(G):x2}{Byte(B):x2}";
    }
}

/// <summary>The SVG color names QML accepts, for the ones designs use most.</summary>
internal static class NamedColors
{
    private static readonly Dictionary<string, uint> Colors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = 0x000000, ["white"] = 0xffffff, ["red"] = 0xff0000, ["lime"] = 0x00ff00,
        ["green"] = 0x008000, ["blue"] = 0x0000ff, ["yellow"] = 0xffff00, ["cyan"] = 0x00ffff,
        ["aqua"] = 0x00ffff, ["magenta"] = 0xff00ff, ["fuchsia"] = 0xff00ff, ["gray"] = 0x808080,
        ["grey"] = 0x808080, ["silver"] = 0xc0c0c0, ["maroon"] = 0x800000, ["olive"] = 0x808000,
        ["navy"] = 0x000080, ["purple"] = 0x800080, ["teal"] = 0x008080, ["orange"] = 0xffa500,
        ["pink"] = 0xffc0cb, ["brown"] = 0xa52a2a, ["gold"] = 0xffd700, ["indigo"] = 0x4b0082,
        ["violet"] = 0xee82ee, ["lightgray"] = 0xd3d3d3, ["lightgrey"] = 0xd3d3d3,
        ["darkgray"] = 0xa9a9a9, ["darkgrey"] = 0xa9a9a9, ["steelblue"] = 0x4682b4,
        ["skyblue"] = 0x87ceeb, ["tomato"] = 0xff6347, ["coral"] = 0xff7f50, ["salmon"] = 0xfa8072,
        ["crimson"] = 0xdc143c, ["orchid"] = 0xda70d6, ["tan"] = 0xd2b48c, ["beige"] = 0xf5f5dc,
        ["ivory"] = 0xfffff0, ["khaki"] = 0xf0e68c, ["lavender"] = 0xe6e6fa, ["linen"] = 0xfaf0e6,
        ["whitesmoke"] = 0xf5f5f5, ["gainsboro"] = 0xdcdcdc, ["darkblue"] = 0x00008b,
        ["darkgreen"] = 0x006400, ["darkred"] = 0x8b0000, ["lightblue"] = 0xadd8e6,
        ["lightgreen"] = 0x90ee90, ["dodgerblue"] = 0x1e90ff, ["slategray"] = 0x708090,
        ["dimgray"] = 0x696969, ["forestgreen"] = 0x228b22, ["seagreen"] = 0x2e8b57,
        ["royalblue"] = 0x4169e1, ["midnightblue"] = 0x191970, ["turquoise"] = 0x40e0d0,
    };

    public static Rgba? Get(string name) =>
        name == "transparent" ? new Rgba(0, 0, 0, 0)
        : Colors.TryGetValue(name, out var hex) ? Rgba.Rgb(hex) : null;
}

/// <summary>A 2D vector, used for points and sizes.</summary>
public readonly record struct Vec2(double X, double Y);

public readonly record struct Rect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;

    public bool Contains(double x, double y) => x >= X && y >= Y && x <= Right && y <= Bottom;
}

/// <summary>A property value. Records compare by value, so documents can be compared.</summary>
public abstract record PropValue
{
    public sealed record Number(double Value) : PropValue;
    public sealed record Int(long Value) : PropValue;
    public sealed record Bool(bool Value) : PropValue;
    public sealed record String(string Value) : PropValue;
    public sealed record Color(Rgba Value) : PropValue;
    /// <summary>One of a fixed list of names, such as AlignHCenter.</summary>
    public sealed record Enum(string Value) : PropValue;
    public sealed record Url(string Value) : PropValue;
    /// <summary>A JavaScript expression, kept as source text, such as <c>parent.width / 2</c>.</summary>
    public sealed record Binding(string Source) : PropValue;

    public double? AsDouble() => this switch
    {
        Number n => n.Value,
        Int i => i.Value,
        _ => null,
    };

    public bool? AsBool() => this is Bool b ? b.Value : null;

    public string? AsString() => this switch
    {
        String s => s.Value,
        Enum e => e.Value,
        Url u => u.Value,
        _ => null,
    };

    public Rgba? AsColor() => this is Color c ? c.Value : null;

    public bool IsBinding => this is Binding;

    /// <summary>The text shown in a property field. <see cref="PropKind.Parse"/> reads it back.</summary>
    public string Display() => this switch
    {
        Number n => FormatNumber(n.Value),
        Int i => i.Value.ToString(CultureInfo.InvariantCulture),
        Bool b => b.Value ? "true" : "false",
        String s => s.Value,
        Enum e => e.Value,
        Url u => u.Value,
        Color c => c.Value.ToHex(),
        Binding b => b.Source,
        _ => "",
    };

    public static string FormatNumber(double n)
    {
        if (n == Math.Floor(n) && Math.Abs(n) < 1e15)
            return ((long)n).ToString(CultureInfo.InvariantCulture);
        return n.ToString("0.####", CultureInfo.InvariantCulture);
    }
}

/// <summary>The kind of value a property holds, as declared in the <see cref="TypeRegistry"/>.</summary>
public abstract record PropKind
{
    public sealed record NumberKind : PropKind;
    public sealed record IntKind : PropKind;
    public sealed record BoolKind : PropKind;
    public sealed record StringKind : PropKind;
    public sealed record ColorKind : PropKind;
    public sealed record UrlKind : PropKind;
    public sealed record EnumKind(IReadOnlyList<string> Names) : PropKind;

    public static readonly PropKind Number = new NumberKind();
    public static readonly PropKind Int = new IntKind();
    public static readonly PropKind Bool = new BoolKind();
    public static readonly PropKind String = new StringKind();
    public static readonly PropKind Color = new ColorKind();
    public static readonly PropKind Url = new UrlKind();
    public static PropKind Enum(params string[] names) => new EnumKind(names);

    /// <summary>Whether <paramref name="value"/> may be stored in a property of this kind. A binding fits any kind.</summary>
    public bool Accepts(PropValue value) => (this, value) switch
    {
        (_, PropValue.Binding) => true,
        (NumberKind, PropValue.Number n) => double.IsFinite(n.Value),
        (IntKind, PropValue.Int) => true,
        (BoolKind, PropValue.Bool) => true,
        (StringKind, PropValue.String) => true,
        (ColorKind, PropValue.Color) => true,
        (UrlKind, PropValue.Url) => true,
        (EnumKind e, PropValue.Enum v) => e.Names.Contains(v.Value),
        _ => false,
    };

    /// <summary>Parses text typed into a property field, or returns null.</summary>
    public PropValue? Parse(string text)
    {
        text = text.Trim();
        switch (this)
        {
            case NumberKind:
                return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n)
                    ? new PropValue.Number(n) : null;
            case IntKind:
                return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)
                    ? new PropValue.Int(i) : null;
            case BoolKind:
                return text switch
                {
                    "true" => new PropValue.Bool(true),
                    "false" => new PropValue.Bool(false),
                    _ => null,
                };
            case StringKind:
                return new PropValue.String(text);
            case ColorKind:
                return Rgba.Parse(text) is { } c ? new PropValue.Color(c) : null;
            case UrlKind:
                return new PropValue.Url(text);
            case EnumKind e:
                return e.Names.Contains(text) ? new PropValue.Enum(text) : null;
            default:
                return null;
        }
    }
}
