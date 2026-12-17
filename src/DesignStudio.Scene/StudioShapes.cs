namespace DesignStudio.Scene;

/// <summary>One run of a shape's outline, in the item's own coordinates.</summary>
public sealed record Contour(IReadOnlyList<Vec2> Points, bool Closed);

/// <summary>A shape's outlines: what is filled (even-odd) and what is stroked.</summary>
public sealed record Outline(IReadOnlyList<Contour> Fill, IReadOnlyList<Contour> Stroke)
{
    public static Outline ClosedShape(IReadOnlyList<Vec2> points)
    {
        var contour = new Contour(points, true);
        return new Outline([contour], [contour]);
    }
}

/// <summary>The four corners, clockwise from the top left.</summary>
public readonly record struct Corners(double[] Radius, bool[] Bevel);

/// <summary>
/// Qt Quick Studio Components shapes from <c>QtQuick.Studio.Components</c>: Rectangle (with per-corner radii and
/// bevels), Border, Ellipse, Triangle, Arc and Pie, and the Group and Flipable containers. The outlines are worked
/// out here as polygons, so the painter only fills and strokes them.
/// </summary>
public static class StudioShapes
{
    public const string Module = "QtQuick.Studio.Components";
    public const string Category = "Studio Components";

    public static readonly string[] StrokeStyles = ["ShapePath.SolidLine", "ShapePath.DashLine"];
    public static readonly string[] JoinStyles = ["ShapePath.MiterJoin", "ShapePath.BevelJoin", "ShapePath.RoundJoin"];
    public static readonly string[] CapStyles = ["ShapePath.FlatCap", "ShapePath.SquareCap", "ShapePath.RoundCap"];

    public static bool IsShape(string type) => type is "ArcItem" or "BorderItem" or "EllipseItem" or "PieItem" or "RectangleItem" or "TriangleItem";

    /// <summary>The size a new instance starts with, as Qt Design Studio's library does.</summary>
    public static (double Width, double Height)? InitialSize(string type) => type switch
    {
        "ArcItem" or "PieItem" or "EllipseItem" => (150, 150),
        "FlipableItem" => (200, 200),
        "TriangleItem" => (150, 120),
        "RectangleItem" or "BorderItem" => (200, 150),
        _ => null,
    };

    internal static IEnumerable<(string Name, bool Container, PropSpec[] Props)> Types()
    {
        static PropSpec Num(string g, string n, string l, double d) => new(n, l, g, PropKind.Number, new PropValue.Number(d));
        static PropSpec Flag(string g, string n, string l, bool d) => new(n, l, g, PropKind.Bool, new PropValue.Bool(d));
        static PropSpec Col(string g, string n, string l, Rgba c) => new(n, l, g, PropKind.Color, new PropValue.Color(c));
        static PropSpec Choice(string g, string n, string l, string[] names) => new(n, l, g, PropKind.Enum(names), new PropValue.Enum(names[0]));
        var white = Rgba.Rgb(0xffffff);
        var red = Rgba.Rgb(0xff0000);
        List<PropSpec> Stroke(bool withFill)
        {
            var output = new List<PropSpec>();
            if (withFill)
                output.Add(Col("Fill", "fillColor", "Fill color", white));
            output.AddRange([
                Col("Stroke", "strokeColor", "Stroke color", red),
                Num("Stroke", "strokeWidth", "Stroke width", 4),
                Choice("Stroke", "strokeStyle", "Stroke style", StrokeStyles),
                Choice("Stroke", "joinStyle", "Join style", JoinStyles),
            ]);
            return output;
        }
        PropSpec[] CornerProps() =>
        [
            Num("Corners", "radius", "Radius", 10),
            Num("Corners", "topLeftRadius", "Top left", 10),
            Num("Corners", "topRightRadius", "Top right", 10),
            Num("Corners", "bottomRightRadius", "Bottom right", 10),
            Num("Corners", "bottomLeftRadius", "Bottom left", 10),
            Flag("Bevels", "bevel", "All corners", false),
            Flag("Bevels", "topLeftBevel", "Top left", false),
            Flag("Bevels", "topRightBevel", "Top right", false),
            Flag("Bevels", "bottomRightBevel", "Bottom right", false),
            Flag("Bevels", "bottomLeftBevel", "Bottom left", false),
        ];
        PropSpec[] Angles() => [Num("Angles", "begin", "Begin", 0), Num("Angles", "end", "End", 90)];

        yield return ("ArcItem", false, [Col("Fill", "fillColor", "Fill color", new Rgba(0, 0, 0, 0)), .. Stroke(false), .. Angles(),
            Num("Arc", "arcWidth", "Arc width", 10), Flag("Arc", "outlineArc", "Outline arc", false),
            Flag("Arc", "round", "Round ends", false), Choice("Arc", "capStyle", "Cap style", CapStyles)]);
        yield return ("BorderItem", true, [.. Stroke(false), .. CornerProps(),
            Flag("Sides", "drawTop", "Draw top", true), Flag("Sides", "drawRight", "Draw right", true),
            Flag("Sides", "drawBottom", "Draw bottom", true), Flag("Sides", "drawLeft", "Draw left", true)]);
        yield return ("EllipseItem", true, [.. Stroke(true)]);
        yield return ("FlipableItem", true, [Num("Flipable", "flipAngle", "Flip angle", 0),
            Num("Flipable", "opacityFront", "Front opacity", 1), Num("Flipable", "opacityBack", "Back opacity", 1)]);
        yield return ("GroupItem", true, []);
        yield return ("PieItem", false, [.. Stroke(true), .. Angles()]);
        yield return ("RectangleItem", true, [.. Stroke(true), .. CornerProps()]);
        yield return ("TriangleItem", true, [.. Stroke(true), Num("Margins", "topMargin", "Top", 0),
            Num("Margins", "rightMargin", "Right", 0), Num("Margins", "bottomMargin", "Bottom", 0), Num("Margins", "leftMargin", "Left", 0)]);
    }

    /// <summary>Points along an elliptical arc around <paramref name="c"/> with radii <paramref name="r"/>, from
    /// <paramref name="a0"/> to <paramref name="a1"/> degrees clockwise from 12 o'clock.</summary>
    public static List<Vec2> ArcPoints(Vec2 c, Vec2 r, double a0, double a1)
    {
        var sweep = a1 - a0;
        var steps = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / 6));
        var output = new List<Vec2>(steps + 1);
        for (var i = 0; i <= steps; i++)
        {
            var a = (a0 + sweep * i / steps) * Math.PI / 180;
            output.Add(new Vec2(c.X + r.X * Math.Sin(a), c.Y - r.Y * Math.Cos(a)));
        }
        return output;
    }

    /// <summary>A rounded or bevelled rectangle <paramref name="inset"/> in from the edges, clockwise from the top left.
    /// Radii are cut down to fit.</summary>
    public static List<Vec2> RectPoints(double w, double h, Corners corners, double inset)
    {
        var (l, t, r, b) = (inset, inset, w - inset, h - inset);
        var max = Math.Max(0, Math.Min(r - l, b - t) / 2);
        var rad = corners.Radius.Select(v => Math.Clamp(v - inset, 0, max)).ToArray();
        var spec = new (Vec2 Corner, Vec2 Centre, double Start)[]
        {
            (new Vec2(l, t), new Vec2(l + rad[0], t + rad[0]), 270),
            (new Vec2(r, t), new Vec2(r - rad[1], t + rad[1]), 0),
            (new Vec2(r, b), new Vec2(r - rad[2], b - rad[2]), 90),
            (new Vec2(l, b), new Vec2(l + rad[3], b - rad[3]), 180),
        };
        var output = new List<Vec2>();
        for (var i = 0; i < 4; i++)
        {
            var (corner, centre, start) = spec[i];
            if (rad[i] <= 0)
                output.Add(corner);
            else if (corners.Bevel[i])
            {
                var pts = ArcPoints(centre, new Vec2(rad[i], rad[i]), start, start + 90);
                output.Add(pts[0]);
                output.Add(pts[^1]);
            }
            else
                output.AddRange(ArcPoints(centre, new Vec2(rad[i], rad[i]), start, start + 90));
        }
        return output;
    }

    /// <summary>The sides of a border: the whole outline when all four are drawn, else each drawn side alone.</summary>
    public static List<Contour> BorderContours(double w, double h, Corners corners, double inset, bool[] sides)
    {
        if (sides.All(s => s))
            return [new Contour(RectPoints(w, h, corners, inset), true)];
        var (l, t, r, b) = (inset, inset, w - inset, h - inset);
        Vec2[][] lines =
        [
            [new(l, t), new(r, t)],
            [new(r, t), new(r, b)],
            [new(r, b), new(l, b)],
            [new(l, b), new(l, t)],
        ];
        return lines.Where((_, i) => sides[i]).Select(line => new Contour(line, false)).ToList();
    }

    public static List<Vec2> EllipsePoints(double w, double h, double inset)
    {
        var pts = ArcPoints(new Vec2(w / 2, h / 2), new Vec2(Math.Max(0, w / 2 - inset), Math.Max(0, h / 2 - inset)), 0, 360);
        pts.RemoveAt(pts.Count - 1);
        return pts;
    }

    /// <summary>A triangle pointing up inside the margins (top, right, bottom, left).</summary>
    public static List<Vec2> TrianglePoints(double w, double h, double[] margins, double inset)
    {
        var (l, t) = (margins[3] + inset, margins[0] + inset);
        var (r, b) = (w - margins[1] - inset, h - margins[2] - inset);
        return [new Vec2((l + r) / 2, t), new Vec2(r, b), new Vec2(l, b)];
    }

    private static double CircleRadius(double w, double h, double inset) => Math.Max(0, Math.Min(w, h) / 2 - inset);

    /// <summary>A pie slice from <paramref name="begin"/> to <paramref name="end"/> degrees; a whole circle once the
    /// sweep reaches 360.</summary>
    public static List<Vec2> PiePoints(double w, double h, double begin, double end, double inset)
    {
        var c = new Vec2(w / 2, h / 2);
        var r = CircleRadius(w, h, inset);
        if (Math.Abs(end - begin) >= 360)
        {
            var circle = ArcPoints(c, new Vec2(r, r), 0, 360);
            circle.RemoveAt(circle.Count - 1);
            return circle;
        }
        return [c, .. ArcPoints(c, new Vec2(r, r), begin, end)];
    }

    /// <summary>An arc's outline: one open run along the stroke, or with <paramref name="outline"/> a closed band
    /// <paramref name="arcWidth"/> wide, with round ends when <paramref name="round"/>.</summary>
    public static Outline ArcOutline(double w, double h, double begin, double end, double strokeWidth, double arcWidth, bool outline, bool round)
    {
        var c = new Vec2(w / 2, h / 2);
        if (!outline)
        {
            var r = CircleRadius(w, h, strokeWidth / 2);
            return new Outline([], [new Contour(ArcPoints(c, new Vec2(r, r), begin, end), false)]);
        }
        var outer = CircleRadius(w, h, strokeWidth / 2);
        var inner = Math.Max(0, outer - arcWidth);
        var pts = ArcPoints(c, new Vec2(outer, outer), begin, end);
        var mid = (outer + inner) / 2;
        var half = (outer - inner) / 2;
        List<Vec2> Cap(double angle, bool forward)
        {
            var centre = ArcPoints(c, new Vec2(mid, mid), angle, angle)[0];
            var (a0, a1) = forward ? (angle, angle + 180) : (angle + 180, angle + 360);
            return ArcPoints(centre, new Vec2(half, half), a0, a1);
        }
        if (round)
            pts.AddRange(Cap(end, true));
        pts.AddRange(ArcPoints(c, new Vec2(inner, inner), end, begin));
        if (round)
            pts.AddRange(Cap(begin, false));
        var contour = new Contour(pts, true);
        return new Outline([contour], [contour]);
    }

    /// <summary>Whether a Flipable turned by <paramref name="angle"/> degrees shows its back.</summary>
    public static bool ShowsBack(double angle)
    {
        var a = (angle % 360 + 360) % 360;
        return a is > 90 and < 270;
    }

    /// <summary>The dash pattern in a <c>dashPattern: [4, 2]</c> binding, in stroke widths.</summary>
    public static double[]? ParseDashPattern(string source)
    {
        var text = source.Trim();
        if (!text.StartsWith('[') || !text.EndsWith(']'))
            return null;
        var parts = text[1..^1].Split(',');
        var output = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) || v < 0)
                return null;
            output[i] = v;
        }
        return output.Any(d => d > 0) ? output : null;
    }

    /// <summary>The outline of shape item <paramref name="id"/> at size <paramref name="w"/> × <paramref name="h"/>,
    /// with property values read through <paramref name="number"/> and <paramref name="flag"/>.</summary>
    public static Outline? OutlineOf(string type, double w, double h, Func<string, double, double> number, Func<string, bool, bool> flag, Func<string, bool> declared)
    {
        var strokeWidth = Math.Max(0, number("strokeWidth", 4));
        // Qt draws the stroke inside the shape's bounds.
        var inset = strokeWidth / 2;
        Corners CornersOf()
        {
            var radius = number("radius", 10);
            double Corner(string name) => declared(name) ? number(name, radius) : radius;
            var bevel = flag("bevel", false);
            return new Corners(
                [Corner("topLeftRadius"), Corner("topRightRadius"), Corner("bottomRightRadius"), Corner("bottomLeftRadius")],
                [bevel || flag("topLeftBevel", false), bevel || flag("topRightBevel", false),
                    bevel || flag("bottomRightBevel", false), bevel || flag("bottomLeftBevel", false)]);
        }
        return type switch
        {
            "RectangleItem" => Outline.ClosedShape(RectPoints(w, h, CornersOf(), inset)),
            "BorderItem" => new Outline([], BorderContours(w, h, CornersOf(), inset,
                [flag("drawTop", true), flag("drawRight", true), flag("drawBottom", true), flag("drawLeft", true)])),
            "EllipseItem" => Outline.ClosedShape(EllipsePoints(w, h, inset)),
            "TriangleItem" => Outline.ClosedShape(TrianglePoints(w, h,
                [number("topMargin", 0), number("rightMargin", 0), number("bottomMargin", 0), number("leftMargin", 0)], inset)),
            "PieItem" => Outline.ClosedShape(PiePoints(w, h, number("begin", 0), number("end", 90), inset)),
            "ArcItem" => ArcOutline(w, h, number("begin", 0), number("end", 90), strokeWidth, number("arcWidth", 10),
                flag("outlineArc", false), flag("round", false)),
            _ => null,
        };
    }
}
