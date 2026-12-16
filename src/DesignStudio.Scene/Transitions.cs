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
    string Easing,
    string Kind = "PropertyAnimation")
{
    /// <summary>Whether two animations say the same, list contents included.</summary>
    public bool Same(TransitionAnimation other) =>
        Targets.SequenceEqual(other.Targets) && Properties.SequenceEqual(other.Properties) && Delay == other.Delay
        && Duration == other.Duration && Easing == other.Easing && Kind == other.Kind;

    public bool Covers(string target, string prop) =>
        (Targets.Count == 0 || Targets.Contains(target)) && (Properties.Count == 0 || Properties.Contains(prop));
}

/// <summary>A <c>Transition { from; to; animations }</c> between states. "*" matches any state, "" the base state.</summary>
/// <param name="Text">The <c>Transition { ... }</c> as read, written back while the spec is unchanged; null for a new one.</param>
/// <param name="Lossless">Whether the spec holds everything the text says, so it can be edited and written anew.</param>
public sealed record TransitionSpec(string From, string To, bool Reversible, IReadOnlyList<TransitionAnimation> Animations,
    string? Name = null, string? Text = null, bool Lossless = true)
{
    /// <summary>Whether two specs say the same, animations included.</summary>
    public bool Same(TransitionSpec other) =>
        From == other.From && To == other.To && Reversible == other.Reversible && Name == other.Name
        && Animations.Count == other.Animations.Count && Animations.Zip(other.Animations).All(p => p.First.Same(p.Second));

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
    public static IReadOnlyList<TransitionSpec> Read(Item root) => ReadKept(root).Specs;

    private static bool IsMember(string text) =>
        text.StartsWith("transitions", StringComparison.Ordinal) || text.StartsWith("transition:", StringComparison.Ordinal);

    /// <summary>The root's <c>transitions</c> member as kept in the file (null if it has none) and its specs, each
    /// with its text.</summary>
    public static (string? Member, IReadOnlyList<TransitionSpec> Specs) ReadKept(Item root)
    {
        var result = new List<TransitionSpec>();
        string? member = null;
        foreach (var text in root.Preserved.Where(IsMember))
        {
            member ??= text;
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
                QmlValue.Object o => [(o.Value, (string?)null)],
                QmlValue.Array a => a.Nodes.OfType<QmlNode.Member>().Where(m => m.Value.Kind is QmlMemberKind.Object)
                    .Select(m => (((QmlMemberKind.Object)m.Value.Kind).Value, (string?)QmlReader.Dedent(m.Value.Text, m.Value.Column))).ToList(),
                _ => [],
            };
            // Only a list of transitions in one member can be written back; anything else is kept as it is.
            var writable = p.Value is QmlValue.Array && ReferenceEquals(text, member);
            foreach (var (t, objectText) in objects.Where(o => QmlReader.Unqualified(o.Item1.TypeName) == "Transition"))
            {
                var spec = ReadTransition(t);
                result.Add(spec with { Text = objectText, Lossless = writable && spec.Lossless && objectText is not null });
            }
        }
        return (member, result);
    }

    private static string? Expr(QmlObject obj, string name) =>
        obj.Members.Select(m => m.Kind).OfType<QmlMemberKind.Property>()
            .FirstOrDefault(p => p.Name == name)?.Value is QmlValue.Expr e ? e.Source.Trim() : null;

    /// <summary>The animations an object such as a <c>Behavior</c> holds, with their delays.</summary>
    internal static List<TransitionAnimation> AnimationsIn(QmlObject holder)
    {
        var animations = new List<TransitionAnimation>();
        var lossless = new[] { true };
        foreach (var child in Children(holder))
            Walk(child, 0, animations, lossless);
        return animations;
    }

    internal static string? ExprOf(QmlObject obj, string name) => Expr(obj, name);

    private static TransitionSpec ReadTransition(QmlObject t)
    {
        var animations = new List<TransitionAnimation>();
        var lossless = new[] { true };
        foreach (var member in t.Members)
        {
            switch (member.Kind)
            {
                case QmlMemberKind.Property { Name: "id" or "reversible", Value: QmlValue.Expr }:
                    break;
                case QmlMemberKind.Property { Name: "from" or "to", Value: QmlValue.Expr e } when QmlReader.StringLiteral(e.Source.Trim()) is not null:
                    break;
                case QmlMemberKind.Object o:
                    Walk(o.Value, 0, animations, lossless);
                    break;
                default:
                    lossless[0] = false;
                    break;
            }
        }
        return new TransitionSpec(
            Expr(t, "from") is { } f ? QmlReader.StringLiteral(f) ?? "*" : "*",
            Expr(t, "to") is { } to ? QmlReader.StringLiteral(to) ?? "*" : "*",
            Expr(t, "reversible") == "true",
            animations,
            Expr(t, "id"),
            Lossless: lossless[0]);
    }

    private static IEnumerable<QmlObject> Children(QmlObject obj) =>
        obj.Members.Select(m => m.Kind).OfType<QmlMemberKind.Object>().Select(o => o.Value);

    /// <summary><c>easing { type: Easing.OutBack }</c>.</summary>
    internal static string? GroupedEasing(QmlObject obj)
    {
        var group = obj.Members.Select(m => m.Kind).OfType<QmlMemberKind.Group>().FirstOrDefault(g => g.Name == "easing");
        var type = group?.Nodes.OfType<QmlNode.Member>().Select(m => m.Value.Kind).OfType<QmlMemberKind.Property>()
            .FirstOrDefault(p => p.Name == "type");
        return type?.Value is QmlValue.Expr e ? e.Source.Trim() : null;
    }

    private static double Number(QmlObject obj, string name, double fallback) =>
        Expr(obj, name) is { } text && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    private static readonly HashSet<string> AnimationMembers = ["target", "targets", "property", "properties", "duration", "easing.type", "easing.bezierCurve"];

    /// <summary>Reads an animation, returning how long it takes. Clears <paramref name="lossless"/> on anything the
    /// specs do not hold.</summary>
    private static double Walk(QmlObject obj, double delay, List<TransitionAnimation> into, bool[] lossless)
    {
        void Check(Func<QmlMemberKind, bool> allowed)
        {
            if (!obj.Members.All(m => allowed(m.Kind)))
                lossless[0] = false;
        }
        var type = QmlReader.Unqualified(obj.TypeName);
        switch (type)
        {
            case "ParallelAnimation":
                Check(k => k is QmlMemberKind.Object);
                return Children(obj).Select(c => Walk(c, delay, into, lossless)).DefaultIfEmpty(0).Max();
            case "SequentialAnimation":
            {
                Check(k => k is QmlMemberKind.Object);
                var at = delay;
                foreach (var c in Children(obj))
                    at += Walk(c, at, into, lossless);
                return at - delay;
            }
            case "PauseAnimation":
                Check(k => k is QmlMemberKind.Property { Name: "duration" });
                return Number(obj, "duration", 250);
            case "PropertyAnimation" or "NumberAnimation" or "ColorAnimation" or "RotationAnimation":
            {
                Check(k => k is QmlMemberKind.Property { Value: QmlValue.Expr } p && AnimationMembers.Contains(p.Name)
                           || k is QmlMemberKind.Group { Name: "easing" } g && g.Nodes.OfType<QmlNode.Member>().All(m => m.Value.Kind is QmlMemberKind.Property { Name: "type" }));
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
                var easing = Expr(obj, "easing.bezierCurve") is { } curveText && Scene.Easing.ParseCurve(curveText) is { } curve
                    ? Scene.Easing.BezierName(curve)
                    : Expr(obj, "easing.type") ?? GroupedEasing(obj) ?? "Linear";
                if (easing.StartsWith("Easing.", StringComparison.Ordinal))
                    easing = easing["Easing.".Length..];
                into.Add(new TransitionAnimation(targets, props, delay, duration, easing, type));
                return duration;
            }
            default:
                lossless[0] = false;
                return 0;
        }
    }

    // ---- Writing ----

    private const string Indent = "    ";

    /// <summary>The root's <c>transitions</c> member for <paramref name="specs"/>: each unchanged spec as it was
    /// read, the rest as Qt Design Studio writes them. Null for none.</summary>
    public static string? WriteMember(IReadOnlyList<TransitionSpec> specs, IReadOnlyList<TransitionSpec> read)
    {
        if (specs.Count == 0)
            return null;
        var sb = new System.Text.StringBuilder("transitions: [\n");
        for (var i = 0; i < specs.Count; i++)
        {
            var spec = specs[i];
            var text = spec.Text is { } original && read.Any(r => r.Text == original && r.Same(spec)) ? original : Write(spec);
            sb.Append(string.Join('\n', text.Split('\n').Select(l => l.Length > 0 ? Indent + l : l)));
            sb.Append(i + 1 < specs.Count ? ",\n" : "\n");
        }
        return sb.Append(']').ToString();
    }

    /// <summary>A transition as Qt Design Studio writes it: one parallel group holding a pause and an animation per bar.</summary>
    public static string Write(TransitionSpec spec)
    {
        var sb = new System.Text.StringBuilder("Transition {\n");
        void Line(int depth, string text) => sb.Append(string.Concat(Enumerable.Repeat(Indent, depth))).Append(text).Append('\n');
        if (spec.Name is { } name)
            Line(1, $"id: {name}");
        Line(1, $"from: {QmlWriter.Quote(spec.From)}");
        Line(1, $"to: {QmlWriter.Quote(spec.To)}");
        if (spec.Reversible)
            Line(1, "reversible: true");
        if (spec.Animations.Count > 0)
        {
            Line(1, "ParallelAnimation {");
            for (var i = 0; i < spec.Animations.Count; i++)
            {
                var a = spec.Animations[i];
                if (i > 0)
                    sb.Append('\n');
                Line(2, "SequentialAnimation {");
                Line(3, "PauseAnimation {");
                Line(4, $"duration: {Timelines.Format(a.Delay)}");
                Line(3, "}");
                sb.Append('\n');
                Line(3, $"{a.Kind} {{");
                if (a.Targets.Count == 1)
                    Line(4, $"target: {a.Targets[0]}");
                else if (a.Targets.Count > 1)
                    Line(4, $"targets: [{string.Join(", ", a.Targets)}]");
                if (a.Properties.Count > 0)
                    Line(4, $"{(a.Properties.Count == 1 ? "property" : "properties")}: {QmlWriter.Quote(string.Join(",", a.Properties))}");
                Line(4, $"duration: {Timelines.Format(a.Duration)}");
                var easing = a.Easing.StartsWith("Easing.", StringComparison.Ordinal) ? a.Easing["Easing.".Length..] : a.Easing;
                if (Scene.Easing.BezierOf(easing) is { } curve)
                    Line(4, $"easing.bezierCurve: [{string.Join(", ", curve.Select(Timelines.Format))}]");
                else if (easing != "Linear")
                    Line(4, $"easing.type: Easing.{easing}");
                Line(3, "}");
                Line(2, "}");
            }
            Line(1, "}");
        }
        sb.Append('}');
        return sb.ToString();
    }
}
