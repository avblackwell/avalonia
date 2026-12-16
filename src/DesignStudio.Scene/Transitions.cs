using System.Globalization;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene;

/// <summary>One animated property bar of a transition: which items and properties it moves, when and how.</summary>
/// <param name="Targets">Item names; empty means every item the states change.</param>
/// <param name="Properties">Property names; empty means every property the states change.</param>
public sealed record TransitionAnimation(
    IReadOnlyList<string> Targets,
    IReadOnlyList<string> Properties,
    double Delay,
    double Duration,
    string Easing)
{
    public bool Covers(string target, string prop) =>
        (Targets.Count == 0 || Targets.Contains(target)) && (Properties.Count == 0 || Properties.Contains(prop));
}

/// <summary>A <c>Transition { from; to; animations }</c> between states. "*" matches any state, "" the base state.</summary>
public sealed record TransitionSpec(string From, string To, bool Reversible, IReadOnlyList<TransitionAnimation> Animations)
{
    private static bool Match(string pattern, string state) =>
        pattern == "*" || pattern.Split(',').Select(p => p.Trim()).Contains(state);

    /// <summary>Whether it runs going from <paramref name="from"/> to <paramref name="to"/>, and whether in reverse.</summary>
    public (bool Runs, bool Reversed) Applies(string from, string to)
    {
        if (Match(From, from) && Match(To, to))
            return (true, false);
        if (Reversible && Match(From, to) && Match(To, from))
            return (true, true);
        return (false, false);
    }

    /// <summary>When the last animation ends, in milliseconds.</summary>
    public double Length => Animations.Count == 0 ? 0 : Animations.Max(a => a.Delay + a.Duration);

    /// <summary>The root's <c>transitions</c> (kept on the item as text), read into specs.
    /// Animations Qt has but the editor does not model are left out.</summary>
    public static IReadOnlyList<TransitionSpec> Read(Item root)
    {
        var result = new List<TransitionSpec>();
        foreach (var text in root.Preserved.Where(p => p.StartsWith("transitions", StringComparison.Ordinal)
                                                     || p.StartsWith("transition:", StringComparison.Ordinal)))
        {
            QmlFile file;
            try
            {
                file = QmlParser.Parse($"Item {{\n{text}\n}}");
            }
            catch (QmlSyntaxException)
            {
                continue;
            }
            if (file.Root.Members.FirstOrDefault()?.Kind is not QmlMemberKind.Property p)
                continue;
            var objects = p.Value switch
            {
                QmlValue.Object o => [o.Value],
                QmlValue.Array a => a.Nodes.OfType<QmlNode.Member>().Select(m => m.Value.Kind).OfType<QmlMemberKind.Object>().Select(o => o.Value).ToList(),
                _ => new List<QmlObject>(),
            };
            foreach (var t in objects.Where(o => QmlReader.Unqualified(o.TypeName) == "Transition"))
                result.Add(ReadTransition(t));
        }
        return result;
    }

    private static string? Expr(QmlObject obj, string name) =>
        obj.Members.Select(m => m.Kind).OfType<QmlMemberKind.Property>()
            .FirstOrDefault(p => p.Name == name)?.Value is QmlValue.Expr e ? e.Source.Trim() : null;

    private static TransitionSpec ReadTransition(QmlObject t)
    {
        var animations = new List<TransitionAnimation>();
        foreach (var child in Children(t))
            Walk(child, 0, animations);
        return new TransitionSpec(
            Expr(t, "from") is { } f ? QmlReader.StringLiteral(f) ?? "*" : "*",
            Expr(t, "to") is { } to ? QmlReader.StringLiteral(to) ?? "*" : "*",
            Expr(t, "reversible") == "true",
            animations);
    }

    private static IEnumerable<QmlObject> Children(QmlObject obj) =>
        obj.Members.Select(m => m.Kind).OfType<QmlMemberKind.Object>().Select(o => o.Value);

    /// <summary><c>easing { type: Easing.OutBack }</c>.</summary>
    private static string? GroupedEasing(QmlObject obj)
    {
        var group = obj.Members.Select(m => m.Kind).OfType<QmlMemberKind.Group>().FirstOrDefault(g => g.Name == "easing");
        var type = group?.Nodes.OfType<QmlNode.Member>().Select(m => m.Value.Kind).OfType<QmlMemberKind.Property>()
            .FirstOrDefault(p => p.Name == "type");
        return type?.Value is QmlValue.Expr e ? e.Source.Trim() : null;
    }

    private static double Number(QmlObject obj, string name, double fallback) =>
        Expr(obj, name) is { } text && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    /// <summary>Reads an animation, returning how long it takes.</summary>
    private static double Walk(QmlObject obj, double delay, List<TransitionAnimation> into)
    {
        switch (QmlReader.Unqualified(obj.TypeName))
        {
            case "ParallelAnimation":
                return Children(obj).Select(c => Walk(c, delay, into)).DefaultIfEmpty(0).Max();
            case "SequentialAnimation":
            {
                var at = delay;
                foreach (var c in Children(obj))
                    at += Walk(c, at, into);
                return at - delay;
            }
            case "PauseAnimation":
                return Number(obj, "duration", 250);
            case "PropertyAnimation" or "NumberAnimation" or "ColorAnimation" or "RotationAnimation":
            {
                var duration = Number(obj, "duration", 250);
                var targets = new List<string>();
                if (Expr(obj, "target") is { } target)
                    targets.Add(target);
                if (Expr(obj, "targets") is { } list)
                    targets.AddRange(list.Trim('[', ']').Split(',').Select(s => s.Trim()).Where(s => s.Length > 0));
                var props = new List<string>();
                foreach (var name in new[] { "property", "properties" })
                    if (Expr(obj, name) is { } p && QmlReader.StringLiteral(p) is { } literal)
                        props.AddRange(literal.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0));
                var easing = Expr(obj, "easing.type") ?? GroupedEasing(obj);
                into.Add(new TransitionAnimation(targets, props, delay, duration, easing ?? "Linear"));
                return duration;
            }
            default:
                return 0;
        }
    }
}
