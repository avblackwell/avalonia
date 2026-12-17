using System.Globalization;
using System.Text.RegularExpressions;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene;

/// <summary>One change a standalone animation makes, laid out on its own clock.</summary>
/// <param name="Target">The item's name; null for the item the animation is in.</param>
/// <param name="From">The start value's expression; null starts from what shows.</param>
/// <param name="To">The end value's expression (a <c>PropertyAction</c>'s value).</param>
/// <param name="Script">A <c>ScriptAction</c>'s code; the step then sets nothing.</param>
public sealed record AnimationStep(string? Target, string Property, string? From, string? To, double Start, double Duration,
    string Easing, string? Script = null);

/// <summary>An animation that runs by itself: <c>NumberAnimation on x { ... }</c> or <c>SequentialAnimation { id: a; ... }</c>,
/// kept as code on its item.</summary>
/// <param name="Name">Its id, by which code starts and stops it.</param>
/// <param name="Running">The <c>running</c> expression; null when not set.</param>
/// <param name="Loops">How many times it plays; -1 for <c>Animation.Infinite</c>.</param>
/// <param name="Handlers">Its <c>onStarted</c>, <c>onStopped</c> and <c>onFinished</c> code.</param>
public sealed record StandaloneAnimation(ItemId Holder, string? Name, string Kind, string? Running, int Loops,
    IReadOnlyList<AnimationStep> Steps, IReadOnlyDictionary<string, string> Handlers)
{
    /// <summary>How long one loop takes, in milliseconds.</summary>
    public double Length => Steps.Count == 0 ? 0 : Steps.Max(s => s.Start + s.Duration);
}

/// <summary>Reading the standalone animations that items keep as code.</summary>
public static partial class Animations
{
    private static readonly HashSet<string> Kinds =
    [
        "NumberAnimation", "ColorAnimation", "PropertyAnimation", "RotationAnimation", "SequentialAnimation",
        "ParallelAnimation", "PauseAnimation", "ScriptAction", "PropertyAction",
    ];

    [GeneratedRegex(@"^(?<type>(?:\w+\.)?\w+)(?:\s+on\s+(?<prop>[\w.]+))?\s*(?<body>\{[\s\S]*\})\s*$")]
    private static partial Regex Pattern();

    /// <summary>Every standalone animation in the document, in file order.</summary>
    public static IReadOnlyList<StandaloneAnimation> All(SceneDocument doc) =>
        doc.AllItems().SelectMany(Read).ToList();

    /// <summary>The standalone animations an item keeps as code.</summary>
    public static IEnumerable<StandaloneAnimation> Read(Item item)
    {
        foreach (var text in item.Preserved)
        {
            var m = Pattern().Match(text.Trim());
            if (!m.Success || !Kinds.Contains(QmlReader.Unqualified(m.Groups["type"].Value)))
                continue;
            QmlObject obj;
            try
            {
                obj = QmlParser.Parse(m.Groups["type"].Value + " " + m.Groups["body"].Value).Root;
            }
            catch (QmlSyntaxException)
            {
                continue;
            }
            var on = m.Groups["prop"].Success ? m.Groups["prop"].Value : null;
            var steps = new List<AnimationStep>();
            Walk(obj, 0, on, steps);
            var loops = Expr(obj, "loops") switch
            {
                null => 1,
                "Animation.Infinite" or "-1" => -1,
                var l => int.TryParse(l, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? Math.Max(n, 0) : 1,
            };
            // An animation on a property starts by itself unless it says otherwise.
            var running = Expr(obj, "running") ?? (on is not null ? "true" : null);
            var handlers = new Dictionary<string, string>();
            foreach (var name in new[] { "onStarted", "onStopped", "onFinished" })
                if (Expr(obj, name) is { } body)
                    handlers[name] = body;
            yield return new StandaloneAnimation(item.Id, Expr(obj, "id"), QmlReader.Unqualified(obj.TypeName), running, loops, steps, handlers);
        }
    }

    private static string? Expr(QmlObject obj, string name) => TransitionSpec.ExprOf(obj, name);

    private static double Number(QmlObject obj, string name, double fallback) =>
        Expr(obj, name) is { } text && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    private static IEnumerable<QmlObject> Children(QmlObject obj) =>
        obj.Members.Select(m => m.Kind).OfType<QmlMemberKind.Object>().Select(o => o.Value);

    private static List<string> Names(QmlObject obj, string one, string many)
    {
        var names = new List<string>();
        if (Expr(obj, one) is { } single)
            names.Add(QmlReader.StringLiteral(single) ?? single);
        if (Expr(obj, many) is { } list)
        {
            var inner = QmlReader.StringLiteral(list) ?? list.Trim('[', ']');
            names.AddRange(inner.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0));
        }
        return names;
    }

    /// <summary>Lays out an animation from <paramref name="at"/>, returning how long it takes.</summary>
    private static double Walk(QmlObject obj, double at, string? on, List<AnimationStep> into)
    {
        switch (QmlReader.Unqualified(obj.TypeName))
        {
            case "SequentialAnimation":
            {
                var t = at;
                foreach (var child in Children(obj))
                    t += Walk(child, t, on, into);
                return t - at;
            }
            case "ParallelAnimation":
                return Children(obj).Select(c => Walk(c, at, on, into)).DefaultIfEmpty(0).Max();
            case "PauseAnimation":
                return Number(obj, "duration", 250);
            case "ScriptAction":
                if (Expr(obj, "script") is { } script)
                    into.Add(new AnimationStep(null, "", null, null, at, 0, "Linear", script));
                return 0;
            case "PropertyAction":
                foreach (var (target, prop) in Pairs(obj, on))
                    into.Add(new AnimationStep(target, prop, null, Expr(obj, "value"), at, 0, "Linear"));
                return 0;
            default:
            {
                var duration = Number(obj, "duration", 250);
                var easing = Expr(obj, "easing.bezierCurve") is { } curveText && Easing.ParseCurve(curveText) is { } curve
                    ? Easing.BezierName(curve)
                    : Expr(obj, "easing.type") ?? TransitionSpec.GroupedEasing(obj) ?? "Linear";
                if (easing.StartsWith("Easing.", StringComparison.Ordinal))
                    easing = easing["Easing.".Length..];
                foreach (var (target, prop) in Pairs(obj, on))
                    into.Add(new AnimationStep(target, prop, Expr(obj, "from"), Expr(obj, "to"), at, duration, easing));
                return duration;
            }
        }
    }

    /// <summary>Every (target, property) an animation changes; the property it is on when it names none.</summary>
    private static IEnumerable<(string? Target, string Prop)> Pairs(QmlObject obj, string? on)
    {
        var targets = Names(obj, "target", "targets");
        var props = Names(obj, "property", "properties");
        if (props.Count == 0 && on is not null)
            props.Add(on);
        if (targets.Count == 0)
            targets.Add(null!);
        foreach (var t in targets)
            foreach (var p in props)
                yield return (t, p);
    }
}
