using System.Globalization;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene;

public readonly record struct GradientStopSpec(double Position, Rgba Color);

/// <summary>
/// A Rectangle's or shape's <c>gradient: Gradient { ... }</c>, which the editor keeps as text: which way it runs and
/// its stops with literal positions and colors. The Gradient section of Properties edits it; the Painter draws it.
/// Port of <c>gradient_editor.rs</c>.
/// </summary>
public sealed record GradientSpec(bool Horizontal, IReadOnlyList<GradientStopSpec> Stops)
{
    /// <summary>Named gradients the Presets menu offers.</summary>
    public static IReadOnlyList<(string Name, GradientSpec Gradient)> Presets { get; } =
    [
        ("Sunrise", Make(false, (0, 0xffd26f), (1, 0xff7a59))),
        ("Ocean", Make(false, (0, 0x2bc0e4), (1, 0x1a4f8b))),
        ("Mint", Make(true, (0, 0xa8e6cf), (1, 0x3eb489))),
        ("Dusk", Make(false, (0, 0x3a1c71), (0.5, 0xd76d77), (1, 0xffaf7b))),
        ("Steel", Make(false, (0, 0xe0e4ea), (1, 0x8a97a8))),
        ("Night", Make(false, (0, 0x232526), (1, 0x414345))),
        ("Rainbow", Make(true, (0, 0xff4d4d), (0.25, 0xffc94d), (0.5, 0x4dff88), (0.75, 0x4db8ff), (1, 0xb84dff))),
    ];

    private static GradientSpec Make(bool horizontal, params (double Position, uint Color)[] stops) =>
        new(horizontal, stops.Select(s => new GradientStopSpec(s.Position, Rgba.Rgb(s.Color))).ToList());

    /// <summary>The gradient a Rectangle of <paramref name="color"/> starts with: the color fading to a darker shade.</summary>
    public static GradientSpec Starting(Rgba color) =>
        new(false, [new(0, color), new(1, color with { R = color.R * 0.6f, G = color.G * 0.6f, B = color.B * 0.6f })]);

    /// <summary>The member an item keeps its gradient in, or null.</summary>
    public static string? MemberOf(Item item) =>
        item.Preserved.FirstOrDefault(p => p.TrimStart().StartsWith("gradient:", StringComparison.Ordinal));

    /// <summary>The item's gradient, or null when it has none the editor can read.</summary>
    public static GradientSpec? Of(Item item) => MemberOf(item) is { } text ? Parse(text) : null;

    /// <summary>Reads <c>gradient: Gradient { ... }</c>; null when it is not one with literal stops.</summary>
    public static GradientSpec? Parse(string member)
    {
        QmlObject gradient;
        try
        {
            if (QmlParser.Parse($"Item {{\n{member}\n}}").Root.Members.FirstOrDefault()?.Kind is not QmlMemberKind.Property { Value: QmlValue.Object { Value: var g } })
                return null;
            gradient = g;
        }
        catch (QmlSyntaxException)
        {
            return null;
        }
        if (gradient.TypeName != "Gradient")
            return null;
        var horizontal = gradient.Members.Any(m => m.Kind is QmlMemberKind.Property { Name: "orientation", Value: QmlValue.Expr { Source: var o } } && o.Contains("Horizontal"));
        var stops = new List<GradientStopSpec>();
        foreach (var stop in gradient.Members.Select(m => m.Kind).OfType<QmlMemberKind.Object>().Where(o => o.Value.TypeName == "GradientStop"))
        {
            double position = 0;
            Rgba? color = null;
            foreach (var m in stop.Value.Members.Select(m => m.Kind).OfType<QmlMemberKind.Property>())
            {
                if (m.Value is not QmlValue.Expr e)
                    continue;
                if (m.Name == "position")
                    double.TryParse(e.Source.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out position);
                else if (m.Name == "color" && QmlReader.StringLiteral(e.Source.Trim()) is { } c)
                    color = Rgba.Parse(c);
            }
            if (color is { } rgba)
                stops.Add(new GradientStopSpec(position, rgba));
        }
        return stops.Count == 0 ? null : new GradientSpec(horizontal, stops);
    }

    /// <summary>The gradient as the member Qt Design Studio writes, stops in order of position.</summary>
    public string ToQml()
    {
        var output = new System.Text.StringBuilder("gradient: Gradient {\n");
        if (Horizontal)
            output.Append("    orientation: Gradient.Horizontal\n");
        foreach (var stop in Stops.OrderBy(s => s.Position))
            output.Append($"    GradientStop {{ position: {PropValue.FormatNumber(Math.Round(stop.Position, 3))}; color: \"{stop.Color.ToHex()}\" }}\n");
        output.Append('}');
        return output.ToString();
    }

    /// <summary>The color the gradient has at <paramref name="position"/>, mixing the stops on either side.</summary>
    public Rgba ColorAt(double position)
    {
        var sorted = Stops.OrderBy(s => s.Position).ToList();
        if (position <= sorted[0].Position)
            return sorted[0].Color;
        for (var i = 1; i < sorted.Count; i++)
        {
            if (position > sorted[i].Position)
                continue;
            var (a, b) = (sorted[i - 1], sorted[i]);
            var t = (float)(b.Position > a.Position ? (position - a.Position) / (b.Position - a.Position) : 0);
            return new Rgba(a.Color.R + (b.Color.R - a.Color.R) * t, a.Color.G + (b.Color.G - a.Color.G) * t,
                a.Color.B + (b.Color.B - a.Color.B) * t, a.Color.A + (b.Color.A - a.Color.A) * t);
        }
        return sorted[^1].Color;
    }

    /// <summary>The op that sets the item's gradient to <paramref name="gradient"/>, or removes it when null.</summary>
    public static Op SetOp(Item item, GradientSpec? gradient) => SetOp(item.Id, item.Preserved, gradient);

    /// <summary>The op that sets the gradient of an item whose unmodelled members are <paramref name="preserved"/>.</summary>
    public static Op SetOp(ItemId id, IReadOnlyList<string> preserved, GradientSpec? gradient)
    {
        var old = preserved.FirstOrDefault(p => p.TrimStart().StartsWith("gradient:", StringComparison.Ordinal));
        if (old is not null && gradient is not null)
            return new Op.ReplacePreserved(id, old, gradient.ToQml());
        var members = preserved.Where(p => !ReferenceEquals(p, old)).ToList();
        if (gradient is not null)
            members.Add(gradient.ToQml());
        return new Op.SetPreserved(id, members);
    }

    public GradientSpec WithStop(int index, GradientStopSpec stop) =>
        this with { Stops = Stops.Select((s, i) => i == index ? stop : s).ToList() };
}
