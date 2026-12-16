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
}
