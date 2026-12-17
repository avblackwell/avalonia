namespace DesignStudio.Scene.Eval;

/// <summary>Evaluates binding expressions. The runtime implements it with a JavaScript engine;
/// the scene model has no script engine of its own.</summary>
public interface IBindingEvaluator
{
    /// <summary>Evaluates <paramref name="source"/> as a binding on <paramref name="self"/>.
    /// Returns a double, bool, string or null when it fails.</summary>
    object? Evaluate(SceneLayout layout, ItemId self, string source);
}

/// <summary>Sizes that need fonts or files: text and image sizes. The player implements it with Avalonia.</summary>
public interface ISceneMetrics
{
    /// <summary>The size of <paramref name="text"/> in the given font, wrapped at <paramref name="wrapWidth"/> if set.</summary>
    Vec2 MeasureText(string text, TextStyle style, double? wrapWidth);

    /// <summary>The pixel size of the image at <paramref name="source"/>, or null if it cannot be read.</summary>
    Vec2? ImageSize(string source);
}

public readonly record struct TextStyle(string Family, double PixelSize, bool Bold, bool Italic);

/// <summary>Rough metrics for when no fonts are available, such as in tests.</summary>
public sealed class ApproximateMetrics : ISceneMetrics
{
    public static readonly ApproximateMetrics Instance = new();

    public Vec2 MeasureText(string text, TextStyle style, double? wrapWidth)
    {
        var lines = text.Split('\n');
        var width = lines.Max(l => l.Length) * style.PixelSize * 0.55;
        var lineCount = lines.Length;
        if (wrapWidth is > 0 && width > wrapWidth)
        {
            lineCount = (int)Math.Ceiling(width / wrapWidth.Value);
            width = wrapWidth.Value;
        }
        return new Vec2(Math.Ceiling(width), Math.Ceiling(lineCount * style.PixelSize * 1.2));
    }

    public Vec2? ImageSize(string source) => null;
}

/// <summary>Values that win over the document's, such as those a running design's code wrote.</summary>
public interface IValueOverrides
{
    bool TryGet(ItemId id, string prop, out object? value);
}

/// <summary>A running design's clock, in milliseconds since it started, for what moves by time alone, such as an
/// AnimatedImage.</summary>
public interface IClock
{
    double Clock { get; }
}

/// <summary>A StackView moving between pages: the page it is leaving, how far along it is (0 to 1, before easing),
/// and whether it is a pop, which slides the other way.</summary>
public sealed record StackTransition(string From, double Progress, bool Pop)
{
    /// <summary>Qt Quick Controls' StackView takes 400 ms with an OutCubic curve.</summary>
    public const double DurationMs = 400;

    /// <summary>How far the pages have slid, eased.</summary>
    public double Eased => 1 - Math.Pow(1 - Math.Clamp(Progress, 0, 1), 3);
}

/// <summary>A running design's StackView transitions, by StackView.</summary>
public interface IStackTransitions
{
    StackTransition? StackTransition(ItemId id);
}

/// <summary>ListModels whose rows code changed while the design runs (<c>fruits.append({...})</c>), by id.</summary>
public interface ILiveModels
{
    /// <summary>The model's rows now, or null when code has not changed it.</summary>
    IReadOnlyList<IReadOnlyDictionary<string, object?>>? Rows(string name);
}

/// <summary>A fixed set of values, such as those an instance passes to its component's file.</summary>
public sealed class FixedValues(IReadOnlyDictionary<(ItemId, string), object?> values) : IValueOverrides
{
    public bool TryGet(ItemId id, string prop, out object? value) => values.TryGetValue((id, prop), out value);
}
