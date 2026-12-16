using System.Globalization;
using System.Text;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene;

/// <summary>One value at one frame. <see cref="Easing"/> is how the value moves from the previous
/// keyframe to this one: an <c>Easing.*</c> name, or null with <see cref="Bezier"/> set.</summary>
public sealed record Keyframe(double Frame, PropValue Value, string Easing = "Linear", IReadOnlyList<double>? Bezier = null)
{
    /// <summary>How far (usually 0 to 1) the value has moved at <paramref name="t"/> of the way here.</summary>
    public double Progress(double t)
    {
        if (Bezier is { Count: >= 6 } curve)
            return Timelines.BezierAt(curve, t);
        return Scene.Easing.Value(Easing, t) ?? t;
    }
}

/// <summary>The keyframes of one property of one item: a track in the Timeline view.
/// <paramref name="Target"/> is the item's QML id.</summary>
public sealed record KeyframeGroup(string Target, string Property, IReadOnlyList<Keyframe> Keyframes)
{
    /// <summary>The value at <paramref name="frame"/>: the first keyframe's before it, the last one's after it, and in
    /// between the two neighbours interpolated with the later one's easing. Values that cannot be interpolated,
    /// such as text, hold until the next keyframe.</summary>
    public PropValue? ValueAt(double frame)
    {
        if (Keyframes.Count == 0)
            return null;
        if (frame <= Keyframes[0].Frame)
            return Keyframes[0].Value;
        var next = Keyframes.ToList().FindIndex(k => k.Frame > frame);
        if (next < 0)
            return Keyframes[^1].Value;
        var (a, b) = (Keyframes[next - 1], Keyframes[next]);
        var span = b.Frame - a.Frame;
        var t = span > 0 ? (frame - a.Frame) / span : 1;
        return Timelines.Interpolate(a.Value, b.Value, b.Progress(t)) ?? a.Value;
    }

    public Keyframe? At(double frame) => Keyframes.FirstOrDefault(k => Timelines.SameFrame(k.Frame, frame));

    /// <summary>A copy with the value at <paramref name="frame"/> set, adding a keyframe there if there is none.</summary>
    public KeyframeGroup With(double frame, PropValue value)
    {
        var list = Keyframes.ToList();
        var i = list.FindIndex(k => Timelines.SameFrame(k.Frame, frame));
        if (i >= 0)
            list[i] = list[i] with { Value = value };
        else
            list.Add(new Keyframe(frame, value));
        return this with { Keyframes = list.OrderBy(k => k.Frame).ToList() };
    }

    /// <summary>A copy with the keyframe at <paramref name="from"/> moved to <paramref name="to"/>, replacing one
    /// there.</summary>
    public KeyframeGroup Moved(double from, double to)
    {
        if (At(from) is not { } key || Timelines.SameFrame(from, to))
            return this;
        var list = Keyframes.Where(k => !Timelines.SameFrame(k.Frame, from) && !Timelines.SameFrame(k.Frame, to)).ToList();
        list.Add(key with { Frame = to });
        return this with { Keyframes = list.OrderBy(k => k.Frame).ToList() };
    }

    public KeyframeGroup Without(double frame) =>
        this with { Keyframes = Keyframes.Where(k => !Timelines.SameFrame(k.Frame, frame)).ToList() };
}

/// <summary>Plays a range of a timeline's frames, like <c>TimelineAnimation</c>.</summary>
/// <param name="Loops">How many times it plays; -1 is <c>Animation.Infinite</c>.</param>
/// <param name="FinishedState">The state the root switches to when it finishes (<c>onFinished: root.state = "..."</c>).</param>
public sealed record TimelineAnimation(
    string Name, double From, double To, double Duration = 1000, int Loops = 1, bool PingPong = false, bool Running = false,
    string? FinishedState = null)
{
    /// <summary>The frame shown <paramref name="ms"/> after the animation starts, and whether it has finished by then.</summary>
    public (double Frame, bool Finished) FrameAt(double ms)
    {
        var duration = Math.Max(1, Duration);
        var cycle = PingPong ? 2 * duration : duration;
        var loops = Math.Max(1, Loops);
        var finished = Loops >= 0 && ms >= cycle * loops;
        var local = finished ? (PingPong ? 0 : duration) : Math.Max(0, ms) % cycle;
        var progress = local <= duration ? local / duration : 2 - local / duration;
        return (From + (To - From) * progress, finished);
    }
}

/// <summary>A keyframe timeline, as QtQuick.Timeline's <c>Timeline { KeyframeGroup { Keyframe { ... } } }</c>.
/// <paramref name="FrameBinding"/> is <c>currentFrame</c> when the file binds it, such as <c>slider.value</c>.</summary>
public sealed record Timeline(
    string Name, double StartFrame, double EndFrame, bool Enabled, string? FrameBinding,
    IReadOnlyList<TimelineAnimation> Animations, IReadOnlyList<KeyframeGroup> Groups)
{
    public static Timeline New(string name) => new(name, 0, 1000, true, null, [], []);

    public KeyframeGroup? Group(string target, string property) =>
        Groups.FirstOrDefault(g => g.Target == target && g.Property == property);

    /// <summary>A copy with the value of <paramref name="property"/> at <paramref name="frame"/> set, adding its
    /// keyframe and group as needed.</summary>
    public Timeline WithKeyframe(string target, string property, double frame, PropValue value)
    {
        var groups = Groups.ToList();
        var i = groups.FindIndex(g => g.Target == target && g.Property == property);
        if (i >= 0)
            groups[i] = groups[i].With(frame, value);
        else
            groups.Add(new KeyframeGroup(target, property, [new Keyframe(frame, value)]));
        return this with { Groups = groups };
    }

    /// <summary>A copy without the keyframe at <paramref name="frame"/>, and without its group if that leaves it empty.</summary>
    public Timeline WithoutKeyframe(string target, string property, double frame) =>
        this with
        {
            Groups = Groups.Select(g => g.Target == target && g.Property == property ? g.Without(frame) : g)
                .Where(g => g.Keyframes.Count > 0).ToList(),
        };

    /// <summary>A copy with one keyframe moved to another frame.</summary>
    public Timeline WithKeyframeMoved(string target, string property, double from, double to) =>
        this with { Groups = Groups.Select(g => g.Target == target && g.Property == property ? g.Moved(from, to) : g).ToList() };

    /// <summary>A copy with one keyframe's easing changed.</summary>
    public Timeline WithEasing(string target, string property, double frame, string easing, IReadOnlyList<double>? bezier = null) =>
        this with
        {
            Groups = Groups.Select(g => g.Target == target && g.Property == property
                ? g with { Keyframes = g.Keyframes.Select(k => Timelines.SameFrame(k.Frame, frame) ? k with { Easing = easing, Bezier = bezier } : k).ToList() }
                : g).ToList(),
        };

    public PropValue? ValueAt(string target, string property, double frame) => Group(target, property)?.ValueAt(frame);
}

/// <summary>
/// Reading and writing timelines. A file keeps each <c>Timeline { ... }</c> as code on the item it is
/// in (usually the root); <see cref="Read"/> parses those into the model, and editing one replaces its
/// text with what <see cref="Write"/> makes of the edited model, as one undoable step.
/// </summary>
public static class Timelines
{
    public const string Import = "import QtQuick.Timeline 1.0";

    public static bool SameFrame(double a, double b) => Math.Abs(a - b) < 1e-6;

    /// <summary>A timeline as it is kept in the file: the item holding its text and the text itself.</summary>
    public sealed record Kept(ItemId Holder, string Text, Timeline Timeline);

    /// <summary>Every timeline in the document that the model can hold, in file order.</summary>
    public static IReadOnlyList<Kept> Read(SceneDocument doc)
    {
        var result = new List<Kept>();
        foreach (var item in doc.AllItems())
            foreach (var text in item.Preserved)
                if (IsTimeline(text) && Parse(doc, text) is { } timeline)
                    result.Add(new Kept(item.Id, text, timeline));
        return result;
    }

    public static IReadOnlyList<Timeline> All(SceneDocument doc) => Read(doc).Select(k => k.Timeline).ToList();

    public static Kept? Find(SceneDocument doc, string name) => Read(doc).FirstOrDefault(k => k.Timeline.Name == name);

    private static bool IsTimeline(string text)
    {
        var head = text.TrimStart();
        return (head.StartsWith("Timeline", StringComparison.Ordinal) || head.Contains(".Timeline", StringComparison.Ordinal))
               && head.TakeWhile(c => c != '{').All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ' ')
               && QmlReader.Unqualified(head[..head.IndexOf('{')].Trim()) == "Timeline";
    }

    private static IEnumerable<QmlMember> Members(QmlObject obj) => obj.Nodes.OfType<QmlNode.Member>().Select(m => m.Value);

    private static string? Expr(QmlMember member, string name) =>
        member.Kind is QmlMemberKind.Property { Value: QmlValue.Expr e } p && p.Name == name ? e.Source.Trim() : null;

    private static double? Number(string? text) =>
        text is not null && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;

    /// <summary>One timeline's text read into the model, or null if it uses more than the model holds.</summary>
    public static Timeline? Parse(SceneDocument doc, string text)
    {
        QmlFile file;
        try
        {
            file = QmlParser.Parse(text);
        }
        catch (QmlSyntaxException)
        {
            return null;
        }
        var obj = file.Root;
        string? name = null;
        double start = 0, end = 0;
        var enabled = false;
        string? frameBinding = null;
        var animations = new List<TimelineAnimation>();
        var groups = new List<KeyframeGroup>();
        foreach (var member in Members(obj))
        {
            switch (member.Kind)
            {
                case QmlMemberKind.Property { Name: "id", Value: QmlValue.Expr e }:
                    name = e.Source.Trim();
                    break;
                case QmlMemberKind.Property { Name: "startFrame", Value: QmlValue.Expr e }:
                    start = Number(e.Source) ?? 0;
                    break;
                case QmlMemberKind.Property { Name: "endFrame", Value: QmlValue.Expr e }:
                    end = Number(e.Source) ?? 0;
                    break;
                case QmlMemberKind.Property { Name: "enabled", Value: QmlValue.Expr e }:
                    enabled = e.Source.Trim() == "true";
                    break;
                case QmlMemberKind.Property { Name: "currentFrame", Value: QmlValue.Expr e }:
                    frameBinding = QmlReader.Dedent(e.Source.Trim(), member.Column);
                    break;
                case QmlMemberKind.Property { Name: "animations", Value: var value }:
                {
                    var objects = value switch
                    {
                        QmlValue.Object o => [o.Value],
                        QmlValue.Array a => a.Nodes.OfType<QmlNode.Member>().Select(m => m.Value.Kind).OfType<QmlMemberKind.Object>().Select(o => o.Value).ToList(),
                        _ => new List<QmlObject>(),
                    };
                    foreach (var o in objects)
                    {
                        if (ReadAnimation(o) is not { } animation)
                            return null;
                        animations.Add(animation);
                    }
                    break;
                }
                case QmlMemberKind.Object { Value: var group } when QmlReader.Unqualified(group.TypeName) == "KeyframeGroup":
                {
                    if (ReadGroup(doc, group) is not { } read || groups.Any(g => g.Target == read.Target && g.Property == read.Property))
                        return null;
                    groups.Add(read);
                    break;
                }
                default:
                    return null;
            }
        }
        return name is null ? null : new Timeline(name, start, end, enabled, frameBinding, animations, groups);
    }

    private static TimelineAnimation? ReadAnimation(QmlObject obj)
    {
        if (QmlReader.Unqualified(obj.TypeName) != "TimelineAnimation")
            return null;
        var a = new TimelineAnimation("", 0, 0);
        foreach (var member in Members(obj))
        {
            if (member.Kind is not QmlMemberKind.Property { Value: QmlValue.Expr e } p)
                return null;
            var raw = e.Source.Trim();
            a = p.Name switch
            {
                "id" => a with { Name = raw },
                "from" => a with { From = Number(raw) ?? 0 },
                "to" => a with { To = Number(raw) ?? 0 },
                "duration" => a with { Duration = Number(raw) ?? 1000 },
                "loops" => a with { Loops = raw is "Animation.Infinite" or "-1" ? -1 : (int)(Number(raw) ?? 1) },
                "pingPong" => a with { PingPong = raw == "true" },
                "running" => a with { Running = raw == "true" },
                "onFinished" when FinishedState(raw) is { } state => a with { FinishedState = state },
                _ => null!,
            };
            if (a is null)
                return null;
        }
        return a.Name.Length > 0 ? a : null;
    }

    /// <summary><c>root.state = "name"</c> or <c>state = "name"</c>, in braces or not.</summary>
    private static string? FinishedState(string raw)
    {
        raw = raw.Trim();
        if (raw.StartsWith('{') && raw.EndsWith('}'))
            raw = raw[1..^1];
        raw = raw.Trim().TrimEnd(';').Trim();
        var eq = raw.IndexOf('=');
        if (eq < 0)
            return null;
        var target = raw[..eq].Trim();
        return target == "state" || target.EndsWith(".state", StringComparison.Ordinal) ? QmlReader.StringLiteral(raw[(eq + 1)..].Trim()) : null;
    }

    private static KeyframeGroup? ReadGroup(SceneDocument doc, QmlObject obj)
    {
        string? target = null, property = null;
        var objects = new List<QmlObject>();
        foreach (var member in Members(obj))
        {
            if (Expr(member, "target") is { } t)
                target = t;
            else if (Expr(member, "property") is { } p)
                property = QmlReader.StringLiteral(p);
            else if (member.Kind is QmlMemberKind.Object o)
                objects.Add(o.Value);
            else
                return null;
        }
        if (target is null || string.IsNullOrEmpty(property))
            return null;
        var kind = doc.FindByName(target) is { } item ? doc.Types.Get(item.TypeName)?.Prop(property)?.Kind : null;
        var keyframes = new List<Keyframe>();
        foreach (var k in objects)
        {
            if (ReadKeyframe(k, kind) is not { } keyframe)
                return null;
            keyframes.Add(keyframe);
        }
        var sorted = keyframes.OrderBy(k => k.Frame).ToList();
        // Two keyframes on one frame could not be written back as they were.
        if (sorted.Zip(sorted.Skip(1)).Any(p => SameFrame(p.First.Frame, p.Second.Frame)))
            return null;
        return new KeyframeGroup(target, property, sorted);
    }

    private static Keyframe? ReadKeyframe(QmlObject obj, PropKind? kind)
    {
        if (QmlReader.Unqualified(obj.TypeName) != "Keyframe")
            return null;
        double? frame = null;
        PropValue? value = null;
        string easing = "Linear";
        List<double>? bezier = null;
        void Easing(string name, string raw)
        {
            if (name == "type")
                easing = raw.StartsWith("Easing.", StringComparison.Ordinal) ? raw["Easing.".Length..] : raw;
            else if (name == "bezierCurve")
                bezier = raw.Trim('[', ']').Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => Number(s) ?? 0).ToList();
        }
        foreach (var member in Members(obj))
        {
            switch (member.Kind)
            {
                case QmlMemberKind.Property { Name: "frame", Value: QmlValue.Expr e }:
                    frame = Number(e.Source);
                    break;
                case QmlMemberKind.Property { Name: "value", Value: QmlValue.Expr e }:
                    value = QmlReader.ParseValue(e.Source.Trim(), kind);
                    break;
                case QmlMemberKind.Property { Value: QmlValue.Expr e } p when p.Name.StartsWith("easing.", StringComparison.Ordinal):
                    Easing(p.Name["easing.".Length..], e.Source.Trim());
                    break;
                case QmlMemberKind.Group { Name: "easing" } g:
                    foreach (var inner in g.Nodes.OfType<QmlNode.Member>().Select(m => m.Value.Kind).OfType<QmlMemberKind.Property>())
                        if (inner.Value is QmlValue.Expr ie)
                            Easing(inner.Name, ie.Source.Trim());
                    break;
                default:
                    return null;
            }
        }
        return frame is { } f && value is not null ? new Keyframe(f, value, easing, bezier) : null;
    }

    // ---- Writing ----

    private const string Indent = "    ";

    public static string Format(double n) => n.ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>The QML for a timeline, as Qt Design Studio writes it.</summary>
    public static string Write(SceneDocument doc, Timeline timeline)
    {
        var sb = new StringBuilder();
        void Line(int depth, string text) => sb.Append(string.Concat(Enumerable.Repeat(Indent, depth))).Append(text).Append('\n');
        sb.Append("Timeline {\n");
        Line(1, $"id: {timeline.Name}");
        if (timeline.Animations.Count > 0)
        {
            Line(1, "animations: [");
            for (var i = 0; i < timeline.Animations.Count; i++)
            {
                var a = timeline.Animations[i];
                Line(2, "TimelineAnimation {");
                Line(3, $"id: {a.Name}");
                Line(3, $"running: {(a.Running ? "true" : "false")}");
                Line(3, $"loops: {(a.Loops < 0 ? "Animation.Infinite" : a.Loops.ToString(CultureInfo.InvariantCulture))}");
                Line(3, $"duration: {Format(a.Duration)}");
                Line(3, $"to: {Format(a.To)}");
                Line(3, $"from: {Format(a.From)}");
                if (a.PingPong)
                    Line(3, "pingPong: true");
                if (a.FinishedState is { } state)
                    Line(3, $"onFinished: {doc.Root.Name}.state = {QmlWriter.Quote(state)}");
                Line(2, i + 1 < timeline.Animations.Count ? "}," : "}");
            }
            Line(1, "]");
        }
        Line(1, $"startFrame: {Format(timeline.StartFrame)}");
        Line(1, $"endFrame: {Format(timeline.EndFrame)}");
        Line(1, $"enabled: {(timeline.Enabled ? "true" : "false")}");
        if (timeline.FrameBinding is { } binding)
            Line(1, $"currentFrame: {binding.Replace("\n", "\n" + Indent, StringComparison.Ordinal)}");
        foreach (var group in timeline.Groups)
        {
            sb.Append('\n');
            Line(1, "KeyframeGroup {");
            Line(2, $"target: {group.Target}");
            Line(2, $"property: {QmlWriter.Quote(group.Property)}");
            var typeName = doc.FindByName(group.Target)?.TypeName ?? "Item";
            foreach (var k in group.Keyframes)
            {
                Line(2, "Keyframe {");
                if (k.Bezier is { } curve)
                    Line(3, $"easing.bezierCurve: [{string.Join(", ", curve.Select(Format))}]");
                else if (k.Easing != "Linear")
                    Line(3, $"easing.type: Easing.{k.Easing}");
                Line(3, $"value: {QmlWriter.ValueText(new Item(typeName, ""), group.Property, k.Value)}");
                Line(3, $"frame: {Format(k.Frame)}");
                Line(2, "}");
            }
            Line(1, "}");
        }
        sb.Append('}');
        return sb.ToString();
    }

    /// <summary><paramref name="header"/> with the timeline import added after its last import, if it lacks one.</summary>
    public static string WithImport(string header)
    {
        if (header.Contains("QtQuick.Timeline", StringComparison.Ordinal))
            return header;
        var lines = header.Split('\n').ToList();
        var at = lines.FindLastIndex(l => l.TrimStart().StartsWith("import ", StringComparison.Ordinal)) + 1;
        lines.Insert(at, Import);
        return string.Join('\n', lines);
    }

    // ---- Values ----

    /// <summary><paramref name="a"/> towards <paramref name="b"/> by <paramref name="t"/>, or null for values
    /// that cannot be interpolated, such as text.</summary>
    public static PropValue? Interpolate(PropValue a, PropValue b, double t)
    {
        double Lerp(double x, double y) => x + (y - x) * t;
        return (a, b) switch
        {
            (PropValue.Number x, PropValue.Number y) => new PropValue.Number(Lerp(x.Value, y.Value)),
            (PropValue.Int x, PropValue.Int y) => new PropValue.Int((long)Math.Round(Lerp(x.Value, y.Value))),
            (PropValue.Int x, PropValue.Number y) => new PropValue.Number(Lerp(x.Value, y.Value)),
            (PropValue.Number x, PropValue.Int y) => new PropValue.Number(Lerp(x.Value, y.Value)),
            (PropValue.Color x, PropValue.Color y) => new PropValue.Color(new Rgba(
                (float)Math.Clamp(Lerp(x.Value.R, y.Value.R), 0, 1), (float)Math.Clamp(Lerp(x.Value.G, y.Value.G), 0, 1),
                (float)Math.Clamp(Lerp(x.Value.B, y.Value.B), 0, 1), (float)Math.Clamp(Lerp(x.Value.A, y.Value.A), 0, 1))),
            _ => null,
        };
    }

    /// <summary>A <c>bezierCurve</c> (segments of control, control, end points from (0,0) to (1,1)) at time <paramref name="t"/>.</summary>
    public static double BezierAt(IReadOnlyList<double> curve, double t)
    {
        t = Math.Clamp(t, 0, 1);
        double sx = 0, sy = 0;
        for (var i = 0; i + 5 < curve.Count; i += 6)
        {
            var (c1x, c1y, c2x, c2y, ex, ey) = (curve[i], curve[i + 1], curve[i + 2], curve[i + 3], curve[i + 4], curve[i + 5]);
            if (t <= ex || i + 11 >= curve.Count)
            {
                static double B(double p0, double p1, double p2, double p3, double u) =>
                    Math.Pow(1 - u, 3) * p0 + 3 * Math.Pow(1 - u, 2) * u * p1 + 3 * (1 - u) * u * u * p2 + u * u * u * p3;
                // Find u where the curve's x is t, by bisection: x grows with u for curves Qt accepts.
                double lo = 0, hi = 1;
                for (var n = 0; n < 50; n++)
                {
                    var mid = (lo + hi) / 2;
                    if (B(sx, c1x, c2x, ex, mid) < t)
                        lo = mid;
                    else
                        hi = mid;
                }
                return B(sy, c1y, c2y, ey, (lo + hi) / 2);
            }
            (sx, sy) = (ex, ey);
        }
        return t;
    }
}

/// <summary>A timeline and the frame it shows.</summary>
public sealed record TimelinePosition(Timeline Timeline, double Frame);
