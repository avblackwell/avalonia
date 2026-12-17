namespace DesignStudio.Scene;

/// <summary>
/// Qt's named easing curves (Robert Penner's equations, with Qt's default amplitude, period and
/// overshoot), ported from the Rust editor's <c>easing.rs</c>.
/// </summary>
public static class Easing
{
    /// <summary>The curve families Qt names, each with In, Out, InOut and OutIn forms.</summary>
    public static readonly IReadOnlyList<string> Families =
        ["Quad", "Cubic", "Quart", "Quint", "Sine", "Expo", "Circ", "Elastic", "Back", "Bounce"];

    /// <summary>Every named easing type, in menu order.</summary>
    public static IEnumerable<string> NamedTypes() =>
        Families.SelectMany(f => new[] { "In", "Out", "InOut", "OutIn" }.Select(form => form + f)).Prepend("Linear");

    private static double? EaseIn(string family, double t) => family switch
    {
        "Quad" => t * t,
        "Cubic" => t * t * t,
        "Quart" => Math.Pow(t, 4),
        "Quint" => Math.Pow(t, 5),
        "Sine" => 1 - Math.Cos(t * Math.PI / 2),
        "Expo" => t <= 0 ? 0 : Math.Pow(2, 10 * (t - 1)) - 0.001,
        "Circ" => 1 - Math.Sqrt(Math.Max(0, 1 - t * t)),
        "Elastic" => t <= 0 || t >= 1 ? Math.Clamp(t, 0, 1) : Elastic(t),
        "Back" => t * t * ((1.70158 + 1) * t - 1.70158),
        "Bounce" => 1 - OutBounce(1 - t),
        _ => null,
    };

    private static double Elastic(double t)
    {
        const double period = 0.3;
        const double s = period / 4;
        t -= 1;
        return -(Math.Pow(2, 10 * t) * Math.Sin((t - s) * 2 * Math.PI / period));
    }

    private static double OutBounce(double t)
    {
        const double n = 7.5625;
        if (t < 1 / 2.75)
            return n * t * t;
        if (t < 2 / 2.75)
            return n * (t -= 1.5 / 2.75) * t + 0.75;
        if (t < 2.5 / 2.75)
            return n * (t -= 2.25 / 2.75) * t + 0.9375;
        return n * (t -= 2.625 / 2.75) * t + 0.984375;
    }

    /// <summary>The progress of a named curve at <paramref name="t"/> in 0..1, or null for a name Qt does not have.
    /// Accepts <c>Easing.InOutQuad</c> as well as <c>InOutQuad</c>.</summary>
    public static double? Value(string name, double t)
    {
        t = Math.Clamp(t, 0, 1);
        if (name.StartsWith("Easing.", StringComparison.Ordinal))
            name = name["Easing.".Length..];
        if (name == "Linear")
            return t;
        if (BezierOf(name) is { } curve)
            return Timelines.BezierAt(curve, t);
        foreach (var form in new[] { "InOut", "OutIn", "In", "Out" })
        {
            if (!name.StartsWith(form, StringComparison.Ordinal))
                continue;
            var family = name[form.Length..];
            if (EaseIn(family, 0.5) is null)
                return null;
            double F(double x) => EaseIn(family, x)!.Value;
            double O(double x) => 1 - F(1 - x);
            return form switch
            {
                "In" => F(t),
                "Out" => O(t),
                "InOut" => t < 0.5 ? F(2 * t) / 2 : 1 - F(2 - 2 * t) / 2,
                _ => t < 0.5 ? O(2 * t) / 2 : F(2 * t - 1) / 2 + 0.5,
            };
        }
        return null;
    }

    // ---- Bezier curves ----

    /// <summary>The name a custom curve goes by where an easing name is expected: <c>Bezier(x1, y1, x2, y2, 1, 1)</c>,
    /// the numbers of Qt's <c>easing.bezierCurve</c>.</summary>
    public static string BezierName(IReadOnlyList<double> curve) =>
        $"Bezier({string.Join(", ", curve.Select(v => Math.Round(v, 4).ToString(System.Globalization.CultureInfo.InvariantCulture)))})";

    /// <summary>The curve a <see cref="BezierName"/> holds, or null for a named easing.</summary>
    public static IReadOnlyList<double>? BezierOf(string name)
    {
        if (!name.StartsWith("Bezier(", StringComparison.Ordinal) || !name.EndsWith(')'))
            return null;
        return ParseCurve(name["Bezier(".Length..^1]);
    }

    /// <summary>The numbers of <c>[x1, y1, x2, y2, 1, 1, ...]</c>, or null unless they make whole segments.</summary>
    public static IReadOnlyList<double>? ParseCurve(string text)
    {
        var parts = text.Trim().Trim('[', ']').Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var values = new List<double>();
        foreach (var part in parts)
        {
            if (!double.TryParse(part, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
                return null;
            values.Add(v);
        }
        return values.Count >= 6 && values.Count % 6 == 0 ? values : null;
    }

    /// <summary>A one-segment curve close to a named easing, to start editing from. Curves no cubic follows well,
    /// such as Elastic and Bounce, start from an ease.</summary>
    public static IReadOnlyList<double> ApproximateBezier(string name)
    {
        if (name.StartsWith("Easing.", StringComparison.Ordinal))
            name = name["Easing.".Length..];
        if (BezierOf(name) is { } own)
            return own;
        double[] c = name switch
        {
            "Linear" => [0, 0, 1, 1],
            "InQuad" => [0.55, 0.085, 0.68, 0.53],
            "OutQuad" => [0.25, 0.46, 0.45, 0.94],
            "InOutQuad" => [0.455, 0.03, 0.515, 0.955],
            "InCubic" => [0.55, 0.055, 0.675, 0.19],
            "OutCubic" => [0.215, 0.61, 0.355, 1],
            "InOutCubic" => [0.645, 0.045, 0.355, 1],
            "InQuart" => [0.895, 0.03, 0.685, 0.22],
            "OutQuart" => [0.165, 0.84, 0.44, 1],
            "InOutQuart" => [0.77, 0, 0.175, 1],
            "InQuint" => [0.755, 0.05, 0.855, 0.06],
            "OutQuint" => [0.23, 1, 0.32, 1],
            "InOutQuint" => [0.86, 0, 0.07, 1],
            "InSine" => [0.47, 0, 0.745, 0.715],
            "OutSine" => [0.39, 0.575, 0.565, 1],
            "InOutSine" => [0.445, 0.05, 0.55, 0.95],
            "InExpo" => [0.95, 0.05, 0.795, 0.035],
            "OutExpo" => [0.19, 1, 0.22, 1],
            "InOutExpo" => [1, 0, 0, 1],
            "InCirc" => [0.6, 0.04, 0.98, 0.335],
            "OutCirc" => [0.075, 0.82, 0.165, 1],
            "InOutCirc" => [0.785, 0.135, 0.15, 0.86],
            "InBack" => [0.6, -0.28, 0.735, 0.045],
            "OutBack" => [0.175, 0.885, 0.32, 1.275],
            "InOutBack" => [0.68, -0.55, 0.265, 1.55],
            _ => [0.25, 0.1, 0.25, 1],
        };
        return [c[0], c[1], c[2], c[3], 1, 1];
    }
}
