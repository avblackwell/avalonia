using System.Globalization;

namespace DesignStudio.Scene;

/// <summary>
/// Qt Design Studio's logic helpers from <c>QtQuick.Studio.LogicHelper</c>: non-visual objects that turn inputs into
/// outputs for bindings. And, Or and Not combine flags; the Min Max, Range and String mappers clamp, rescale and
/// format numbers; Bidirectional Binding keeps two properties in step. Port of <c>scene::logic_helper</c>.
/// </summary>
public static class LogicHelpers
{
    public const string Module = "QtQuick.Studio.LogicHelper";
    public const string Category = "Logic Helpers";

    public static IReadOnlyList<string> Types { get; } =
        ["AndOperator", "OrOperator", "NotOperator", "BidirectionalBinding", "MinMaxMapper", "RangeMapper", "StringMapper"];

    /// <summary>The read-only properties a helper computes from its inputs.</summary>
    public static IReadOnlyList<string> Outputs(string type) => type switch
    {
        "AndOperator" or "OrOperator" or "NotOperator" or "RangeMapper" => ["output"],
        "MinMaxMapper" => ["output", "outOfRange", "aboveMaximum", "belowMinimum"],
        "StringMapper" => ["text"],
        _ => [],
    };

    public static bool IsOutput(string type, string prop) => Outputs(type).Contains(prop);

    /// <summary>The helpers' type descriptions: inputs only, since outputs cannot be set.</summary>
    internal static IEnumerable<TypeInfo> TypeInfos()
    {
        static PropSpec P(string group, string name, string label, PropKind kind, PropValue def) => new(name, label, group, kind, def);
        static PropSpec Flag(string group, string name, string label) => P(group, name, label, PropKind.Bool, new PropValue.Bool(false));
        static PropSpec Num(string group, string name, string label, double d) => P(group, name, label, PropKind.Number, new PropValue.Number(d));
        static TypeInfo Type(string name, params PropSpec[] props) => new(name, Module, false, Visual: false, Category, props);
        yield return Type("AndOperator", Flag("And Operator", "input01", "Input 01"), Flag("And Operator", "input02", "Input 02"));
        yield return Type("OrOperator", Flag("Or Operator", "input01", "Input 01"), Flag("Or Operator", "input02", "Input 02"));
        yield return Type("NotOperator", Flag("Not Operator", "input", "Input"));
        yield return Type("BidirectionalBinding",
            P("Bidirectional Binding", "property01", "Property 01", PropKind.String, new PropValue.String("")),
            P("Bidirectional Binding", "property02", "Property 02", PropKind.String, new PropValue.String("")));
        yield return Type("MinMaxMapper", Num("Min Max Mapper", "input", "Input", 0), Num("Min Max Mapper", "minimum", "Minimum", 0),
            Num("Min Max Mapper", "maximum", "Maximum", 100));
        yield return Type("RangeMapper", Num("Range Mapper", "input", "Input", 0),
            Num("Range Mapper", "inputMinimum", "Input minimum", 0), Num("Range Mapper", "inputMaximum", "Input maximum", 100),
            Num("Range Mapper", "outputMinimum", "Output minimum", 0), Num("Range Mapper", "outputMaximum", "Output maximum", 100));
        yield return Type("StringMapper", Num("String Mapper", "input", "Input", 0),
            P("String Mapper", "decimals", "Decimals", PropKind.Int, new PropValue.Int(2)));
    }

    private static bool Truthy(object? value) => value switch
    {
        null => false,
        bool b => b,
        double d => d != 0 && !double.IsNaN(d),
        string s => s.Length > 0,
        _ => true,
    };

    private static double Number(object? value) => value switch
    {
        double d => d,
        int i => i,
        long l => l,
        bool b => b ? 1 : 0,
        string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
        _ => 0,
    };

    /// <summary>What a helper of <paramref name="type"/> computes for an output, reading its inputs with
    /// <paramref name="input"/>; null when the property is not an output.</summary>
    public static object? Compute(string type, string prop, Func<string, object?> input)
    {
        if (!IsOutput(type, prop))
            return null;
        bool Flag(string name) => Truthy(input(name));
        double Num(string name, double fallback) => input(name) is { } v ? Number(v) : fallback;
        switch (type)
        {
            case "AndOperator":
                return Flag("input01") && Flag("input02");
            case "OrOperator":
                return Flag("input01") || Flag("input02");
            case "NotOperator":
                return !Flag("input");
            case "MinMaxMapper":
            {
                var (value, min, max) = (Num("input", 0), Num("minimum", 0), Num("maximum", 100));
                var (above, below) = (value > max, value < min);
                return prop switch
                {
                    "output" => above ? max : below ? min : value,
                    "aboveMaximum" => above,
                    "belowMinimum" => below,
                    _ => above || below,
                };
            }
            case "RangeMapper":
            {
                var (inMin, inMax) = (Num("inputMinimum", 0), Num("inputMaximum", 100));
                var (outMin, outMax) = (Num("outputMinimum", 0), Num("outputMaximum", 100));
                var span = inMax - inMin;
                return span == 0 ? outMin : (Num("input", 0) - inMin) / span * (outMax - outMin) + outMin;
            }
            case "StringMapper":
            {
                var decimals = (int)Math.Clamp(Num("decimals", 2), 0, 20);
                return Num("input", 0).ToString("F" + decimals, CultureInfo.InvariantCulture);
            }
            default:
                return null;
        }
    }
}
