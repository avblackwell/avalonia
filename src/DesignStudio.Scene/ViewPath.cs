using System.Globalization;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene;

/// <summary>One piece of a path, ending at (X, Y): a line, or a quadratic or cubic curve through its controls.</summary>
public abstract record PathSegment(double X, double Y)
{
    public sealed record Line(double X, double Y) : PathSegment(X, Y);
    public sealed record Quad(double X, double Y, double ControlX, double ControlY) : PathSegment(X, Y);
    public sealed record Cubic(double X, double Y, double Control1X, double Control1Y, double Control2X, double Control2Y) : PathSegment(X, Y);

    public string TypeName => this switch { Line => "PathLine", Quad => "PathQuad", _ => "PathCubic" };

    /// <summary>The properties as written, in order.</summary>
    public IEnumerable<(string Name, double Value)> Props() => this switch
    {
        Quad q => [("x", q.X), ("y", q.Y), ("controlX", q.ControlX), ("controlY", q.ControlY)],
        Cubic c => [("x", c.X), ("y", c.Y), ("control1X", c.Control1X), ("control1Y", c.Control1Y), ("control2X", c.Control2X), ("control2Y", c.Control2Y)],
        _ => [("x", X), ("y", Y)],
    };

    /// <summary>The points it is written with: its end, then its controls.</summary>
    public IReadOnlyList<Vec2> Points => this switch
    {
        Quad q => [new(q.X, q.Y), new(q.ControlX, q.ControlY)],
        Cubic c => [new(c.X, c.Y), new(c.Control1X, c.Control1Y), new(c.Control2X, c.Control2Y)],
        _ => [new(X, Y)],
    };

    /// <summary>The segment with point <paramref name="index"/> of <see cref="Points"/> at <paramref name="to"/>.</summary>
    public PathSegment WithPoint(int index, Vec2 to) => (this, index) switch
    {
        (Quad q, 1) => q with { ControlX = to.X, ControlY = to.Y },
        (Quad q, _) => q with { X = to.X, Y = to.Y },
        (Cubic c, 1) => c with { Control1X = to.X, Control1Y = to.Y },
        (Cubic c, 2) => c with { Control2X = to.X, Control2Y = to.Y },
        (Cubic c, _) => c with { X = to.X, Y = to.Y },
        _ => new Line(to.X, to.Y),
    };

    /// <summary>The point at curve parameter <paramref name="t"/>, starting from <paramref name="from"/>.</summary>
    public Vec2 At(Vec2 from, double t)
    {
        var u = 1 - t;
        switch (this)
        {
            case Quad q:
                return new Vec2(u * u * from.X + 2 * u * t * q.ControlX + t * t * q.X, u * u * from.Y + 2 * u * t * q.ControlY + t * t * q.Y);
            case Cubic c:
            {
                var (a, b, cc, d) = (u * u * u, 3 * u * u * t, 3 * u * t * t, t * t * t);
                return new Vec2(a * from.X + b * c.Control1X + cc * c.Control2X + d * c.X, a * from.Y + b * c.Control1Y + cc * c.Control2Y + d * c.Y);
            }
            default:
                return new Vec2(from.X + (X - from.X) * t, from.Y + (Y - from.Y) * t);
        }
    }
}

/// <summary>
/// A PathView's <c>path: Path { ... }</c>: where its delegates sit. Paths of lines and quadratic and cubic curves
/// with literal coordinates are read, so the canvas lays delegates along them; other paths stay as text, and
/// delegates sit on an ellipse instead. Port of <c>view_path.rs</c>.
/// </summary>
public sealed record ViewPath(double StartX, double StartY, IReadOnlyList<PathSegment> Segments)
{
    /// <summary>The path a PathView keeps as <c>path: Path { ... }</c>, or null when it has none it can read.</summary>
    public static ViewPath? Of(Item view)
    {
        var text = view.Preserved.Select(p => p.TrimStart()).FirstOrDefault(p => p.StartsWith("path:", StringComparison.Ordinal));
        if (text is null)
            return null;
        QmlObject path;
        try
        {
            path = QmlParser.Parse(text[5..].Trim()).Root;
        }
        catch (QmlSyntaxException)
        {
            return null;
        }
        if (path.TypeName != "Path")
            return null;
        var segments = new List<PathSegment>();
        try
        {
            ReadSegments(path, segments);
        }
        catch (FormatException)
        {
            return null;
        }
        return segments.Count == 0 ? null : new ViewPath(Number(path, "startX") ?? 0, Number(path, "startY") ?? 0, segments);
    }

    private static double? Number(QmlObject obj, string name) =>
        obj.Members.Select(m => m.Kind).OfType<QmlMemberKind.Property>().FirstOrDefault(p => p.Name == name)?.Value is QmlValue.Expr e
        && double.TryParse(e.Source.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static void ReadSegments(QmlObject path, List<PathSegment> segments)
    {
        foreach (var child in path.Members.Select(m => m.Kind).OfType<QmlMemberKind.Object>().Select(o => o.Value))
        {
            if (child.TypeName is "PathAttribute" or "PathPercent")
                continue;
            var (x, y) = (Number(child, "x"), Number(child, "y"));
            if (x is null || y is null)
                throw new FormatException();
            PathSegment? segment = child.TypeName switch
            {
                "PathLine" => new PathSegment.Line(x.Value, y.Value),
                "PathQuad" when Number(child, "controlX") is { } cx && Number(child, "controlY") is { } cy => new PathSegment.Quad(x.Value, y.Value, cx, cy),
                "PathCubic" when Number(child, "control1X") is { } c1x && Number(child, "control1Y") is { } c1y
                                 && Number(child, "control2X") is { } c2x && Number(child, "control2Y") is { } c2y
                    => new PathSegment.Cubic(x.Value, y.Value, c1x, c1y, c2x, c2y),
                _ => throw new FormatException(),
            };
            segments.Add(segment);
        }
    }

    /// <summary>An ellipse inside a box, for views whose path cannot be read.</summary>
    public static ViewPath Ellipse(double width, double height)
    {
        var (cx, cy, rx, ry) = (width / 2, height / 2, width / 2, height / 2);
        // Four cubic quarters, from the bottom middle, clockwise as Qt's examples go.
        const double k = 0.5522847498;
        return new ViewPath(cx, cy + ry,
        [
            new PathSegment.Cubic(cx - rx, cy, cx - k * rx, cy + ry, cx - rx, cy + k * ry),
            new PathSegment.Cubic(cx, cy - ry, cx - rx, cy - k * ry, cx - k * rx, cy - ry),
            new PathSegment.Cubic(cx + rx, cy, cx + k * rx, cy - ry, cx + rx, cy - k * ry),
            new PathSegment.Cubic(cx, cy + ry, cx + rx, cy + k * ry, cx + k * rx, cy + ry),
        ]);
    }

    /// <summary>The path as a polyline, each curve cut into <paramref name="steps"/> pieces.</summary>
    public List<Vec2> Polyline(int steps = 24)
    {
        var output = new List<Vec2> { new(StartX, StartY) };
        var from = new Vec2(StartX, StartY);
        foreach (var segment in Segments)
        {
            if (segment is PathSegment.Line)
                output.Add(new Vec2(segment.X, segment.Y));
            else
                for (var i = 1; i <= steps; i++)
                    output.Add(segment.At(from, (double)i / steps));
            from = new Vec2(segment.X, segment.Y);
        }
        return output;
    }

    /// <summary>The point a fraction <paramref name="t"/> of the way along, as Qt's PathView measures it: segments
    /// share the path by their lengths, and within a segment the fraction is the curve's own parameter.</summary>
    public Vec2 PointAt(double t)
    {
        var from = new Vec2(StartX, StartY);
        var pieces = new List<(PathSegment Segment, Vec2 From, double Length)>();
        foreach (var segment in Segments)
        {
            var points = new ViewPath(from.X, from.Y, [segment]).Polyline(64);
            var length = points.Zip(points.Skip(1), (a, b) => Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y))).Sum();
            pieces.Add((segment, from, length));
            from = new Vec2(segment.X, segment.Y);
        }
        var total = pieces.Sum(p => p.Length);
        if (total <= 0)
            return new Vec2(StartX, StartY);
        var left = Math.Clamp(t, 0, 1) * total;
        for (var i = 0; i < pieces.Count; i++)
        {
            var (segment, start, length) = pieces[i];
            if (left <= length || i == pieces.Count - 1)
                return segment.At(start, length > 0 ? Math.Min(left / length, 1) : 0);
            left -= length;
        }
        return new Vec2(StartX, StartY);
    }

    /// <summary>Whether the path ends where it starts.</summary>
    public bool Closed => Segments.Count > 0 && Math.Abs(Segments[^1].X - StartX) < 1e-9 && Math.Abs(Segments[^1].Y - StartY) < 1e-9;

    /// <summary>Where <paramref name="count"/> delegates sit: evenly along the path, shifted by
    /// <paramref name="offset"/> items, as Qt's PathView spreads them, the current one first.</summary>
    public List<Vec2> ItemPositions(int count, double offset = 0)
    {
        var output = new List<Vec2>();
        for (var i = 0; i < count; i++)
        {
            var t = (i + offset) / Math.Max(count, 1);
            t -= Math.Floor(t);
            output.Add(PointAt(t));
        }
        return output;
    }

    /// <summary>The points the path is written with, as the canvas shows them to drag: the start, then each
    /// segment's end and its controls. Port of <c>ViewPath::handles</c>.</summary>
    public IReadOnlyList<(Vec2 At, bool Control)> Handles()
    {
        var output = new List<(Vec2, bool)> { (new Vec2(StartX, StartY), false) };
        foreach (var segment in Segments)
            output.AddRange(segment.Points.Select((p, i) => (p, i > 0)));
        return output;
    }

    /// <summary>The path with handle <paramref name="index"/> (as <see cref="Handles"/> numbers them) at <paramref name="to"/>.</summary>
    public ViewPath WithHandle(int index, Vec2 to)
    {
        if (index == 0)
            return this with { StartX = to.X, StartY = to.Y };
        var n = 1;
        var segments = Segments.ToList();
        for (var s = 0; s < segments.Count; s++)
        {
            var count = segments[s].Points.Count;
            if (index < n + count)
            {
                segments[s] = segments[s].WithPoint(index - n, to);
                return this with { Segments = segments };
            }
            n += count;
        }
        return this;
    }

    /// <summary>Lines tying each control point to the points it shapes, for the canvas.</summary>
    public IEnumerable<(Vec2 From, Vec2 To)> Ties()
    {
        var from = new Vec2(StartX, StartY);
        foreach (var segment in Segments)
        {
            switch (segment)
            {
                case PathSegment.Quad q:
                    yield return (from, new Vec2(q.ControlX, q.ControlY));
                    yield return (new Vec2(q.X, q.Y), new Vec2(q.ControlX, q.ControlY));
                    break;
                case PathSegment.Cubic c:
                    yield return (from, new Vec2(c.Control1X, c.Control1Y));
                    yield return (new Vec2(c.X, c.Y), new Vec2(c.Control2X, c.Control2Y));
                    break;
            }
            from = new Vec2(segment.X, segment.Y);
        }
    }

    /// <summary>The op that sets the path of a PathView whose unmodelled members are <paramref name="preserved"/>.</summary>
    public Op SetOp(ItemId id, IReadOnlyList<string> preserved)
    {
        var old = preserved.FirstOrDefault(p => p.TrimStart().StartsWith("path:", StringComparison.Ordinal));
        return old is not null ? new Op.ReplacePreserved(id, old, ToQml()) : new Op.SetPreserved(id, [.. preserved, ToQml()]);
    }

    /// <summary>The path as QML, <c>path: Path { ... }</c>.</summary>
    public string ToQml()
    {
        static string N(double v) => PropValue.FormatNumber(v);
        var output = new System.Text.StringBuilder($"path: Path {{\n    startX: {N(StartX)}\n    startY: {N(StartY)}\n");
        foreach (var segment in Segments)
            output.Append($"    {segment.TypeName} {{ {string.Join("; ", segment.Props().Select(p => $"{p.Name}: {N(p.Value)}"))} }}\n");
        output.Append('}');
        return output.ToString();
    }
}
