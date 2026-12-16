using System.Globalization;

namespace DesignStudio.Scene.Eval;

/// <summary>A side an item can anchor: an edge, a center or the baseline.</summary>
public enum AnchorSide { Top, Bottom, Left, Right, HorizontalCenter, VerticalCenter, Baseline }

/// <summary>One side's anchor: the target (<c>parent</c> or a sibling's id) and the target's line.</summary>
public sealed record Anchor(string Target, AnchorSide Line)
{
    public string Source => $"{Target}.{Line.QmlName()}";

    public static Anchor? Parse(string source)
    {
        var s = source.Trim();
        var dot = s.LastIndexOf('.');
        return dot > 0 && AnchorEditing.SideNamed(s[(dot + 1)..]) is { } line ? new Anchor(s[..dot], line) : null;
    }
}

/// <summary>An item's anchors as the file writes them.</summary>
public sealed record Anchors(string? Fill, string? CenterIn, IReadOnlyList<(AnchorSide Side, Anchor Anchor)> Sides)
{
    public Anchor? Side(AnchorSide side) => Sides.FirstOrDefault(s => s.Side == side).Anchor;

    public bool IsEmpty => Fill is null && CenterIn is null && Sides.Count == 0;

    /// <summary>Whether anchors decide the item's width (horizontal) or height.</summary>
    public bool Sizes(bool horizontal) => Fill is not null || (horizontal
        ? Side(AnchorSide.Left) is not null && Side(AnchorSide.Right) is not null
        : Side(AnchorSide.Top) is not null && Side(AnchorSide.Bottom) is not null);

    /// <summary>Whether anchors decide the item's position on an axis.</summary>
    public bool Positions(bool horizontal) => Fill is not null || CenterIn is not null || Sides.Any(s => s.Side.IsHorizontal() == horizontal);
}

/// <summary>
/// Editing anchors and margins from Properties: anchoring a side to the parent or a sibling while keeping the item
/// where it is, fill and center in, and resetting anchors into plain geometry. Port of the anchors half of
/// <c>layout_commands.rs</c>.
/// </summary>
public static class AnchorEditing
{
    public static IReadOnlyList<AnchorSide> All { get; } = Enum.GetValues<AnchorSide>();

    public static string QmlName(this AnchorSide side) => side switch
    {
        AnchorSide.Left => "left",
        AnchorSide.HorizontalCenter => "horizontalCenter",
        AnchorSide.Right => "right",
        AnchorSide.Top => "top",
        AnchorSide.VerticalCenter => "verticalCenter",
        AnchorSide.Bottom => "bottom",
        _ => "baseline",
    };

    public static string Label(this AnchorSide side) => side switch
    {
        AnchorSide.HorizontalCenter => "H center",
        AnchorSide.VerticalCenter => "V center",
        var s => s.ToString(),
    };

    public static AnchorSide? SideNamed(string name) => All.Cast<AnchorSide?>().FirstOrDefault(s => s!.Value.QmlName() == name);

    public static bool IsHorizontal(this AnchorSide side) => side is AnchorSide.Left or AnchorSide.HorizontalCenter or AnchorSide.Right;

    /// <summary>The property that offsets a side from its line: a margin for edges, an offset for centers and the
    /// baseline.</summary>
    public static string MarginName(this AnchorSide side) => side is AnchorSide.HorizontalCenter or AnchorSide.VerticalCenter or AnchorSide.Baseline
        ? $"anchors.{side.QmlName()}Offset" : $"anchors.{side.QmlName()}Margin";

    /// <summary>The lines of a target a side can attach to.</summary>
    public static IReadOnlyList<AnchorSide> Lines(this AnchorSide side) => side.IsHorizontal()
        ? [AnchorSide.Left, AnchorSide.HorizontalCenter, AnchorSide.Right]
        : [AnchorSide.Top, AnchorSide.VerticalCenter, AnchorSide.Bottom, AnchorSide.Baseline];

    /// <summary>The line a side attaches to by default: the same line of the parent, and a sibling's facing edge, so
    /// the item sits next to it.</summary>
    public static AnchorSide DefaultLine(this AnchorSide side, string target) => target == "parent" ? side : side switch
    {
        AnchorSide.Left => AnchorSide.Right,
        AnchorSide.Right => AnchorSide.Left,
        AnchorSide.Top => AnchorSide.Bottom,
        AnchorSide.Bottom => AnchorSide.Top,
        var other => other,
    };

    /// <summary>Sides that cannot be anchored together with this one.</summary>
    private static AnchorSide[] Conflicts(this AnchorSide side) => side switch
    {
        AnchorSide.Left or AnchorSide.Right => [AnchorSide.HorizontalCenter],
        AnchorSide.HorizontalCenter => [AnchorSide.Left, AnchorSide.Right],
        AnchorSide.Top or AnchorSide.Bottom => [AnchorSide.VerticalCenter, AnchorSide.Baseline],
        AnchorSide.VerticalCenter => [AnchorSide.Top, AnchorSide.Bottom, AnchorSide.Baseline],
        _ => [AnchorSide.Top, AnchorSide.Bottom, AnchorSide.VerticalCenter],
    };

    private static string? Binding(SceneDocument doc, ItemId id, string name) =>
        doc.BaseValue(id, name) is PropValue.Binding { Source: var source } ? source.Trim() : null;

    public static Anchors Read(SceneDocument doc, ItemId id) => new(
        Binding(doc, id, "anchors.fill"),
        Binding(doc, id, "anchors.centerIn"),
        All.Select(side => (side, Anchor: Binding(doc, id, $"anchors.{side.QmlName()}") is { } source ? Anchor.Parse(source) : null))
            .Where(s => s.Anchor is not null).Select(s => (s.side, s.Anchor!)).ToList());

    /// <summary>A margin or offset as a number, when it is one.</summary>
    public static double? Margin(SceneDocument doc, ItemId id, string name) => doc.BaseValue(id, name) switch
    {
        PropValue.Number n => n.Value,
        PropValue.Int i => i.Value,
        PropValue.Binding { Source: var s } when double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
        _ => null,
    };

    /// <summary>What an item can anchor to: its parent, then its siblings by id.</summary>
    public static List<string> Targets(SceneDocument doc, ItemId id) =>
        ["parent", .. doc[id].Parent is { } parent ? doc[parent].Children.Where(c => c != id && !doc[c].ImplicitName).Select(c => doc[c].Name) : []];

    /// <summary>Why the item cannot be anchored, or null when it can.</summary>
    public static string? Blocked(SceneLayout layout, ItemId id) =>
        layout.Document[id].Parent is null ? "The root item cannot be anchored."
        : layout.PlacedOnAxis(id, true) && Read(layout.Document, id).IsEmpty ? "Its parent positions it, so anchors have no effect."
        : null;

    private static Op Set(ItemId id, string name, PropValue? value) => new Op.SetProp(id, null, name, value);

    private static Op SetBinding(ItemId id, string name, string? source) =>
        Set(id, name, source is null ? null : new PropValue.Binding(source));

    private static double Round(double value) => Math.Round(value, 2);

    private static double Edge(Rect r, AnchorSide side) => side switch
    {
        AnchorSide.Left => r.X,
        AnchorSide.HorizontalCenter => r.X + r.Width / 2,
        AnchorSide.Right => r.Right,
        AnchorSide.Top or AnchorSide.Baseline => r.Y,
        AnchorSide.VerticalCenter => r.Y + r.Height / 2,
        _ => r.Bottom,
    };

    /// <summary>Where the target's line is, in the coordinates of the item's parent.</summary>
    private static double? LinePosition(SceneLayout layout, ItemId id, string target, AnchorSide line)
    {
        var doc = layout.Document;
        if (doc[id].Parent is not { } parent)
            return null;
        Rect rect;
        if (target == "parent")
            rect = layout.Geometry(parent) with { X = 0, Y = 0 };
        else if (doc.FindByName(target) is { } found)
        {
            var scene = layout.SceneRect(found.Id);
            var origin = layout.SceneRect(parent);
            rect = scene with { X = scene.X - origin.X, Y = scene.Y - origin.Y };
        }
        else
            return null;
        return Edge(rect, line);
    }

    private static List<Op> Clear(SceneDocument doc, ItemId id, bool keepMargins) => doc[id].Props.Keys
        .Where(name => name.StartsWith("anchors.", StringComparison.Ordinal))
        .Where(name => !(keepMargins && (name.EndsWith("Margin", StringComparison.Ordinal) || name == "anchors.margins")))
        .Select(name => Set(id, name, null)).ToList();

    /// <summary>Keeps the last op for each property, where the first one was.</summary>
    private static List<Op> Dedupe(IEnumerable<Op> ops)
    {
        var output = new List<Op>();
        foreach (var op in ops)
        {
            var at = op is Op.SetProp set ? output.FindIndex(o => o is Op.SetProp other && other.Prop == set.Prop) : -1;
            if (at >= 0)
                output[at] = op;
            else
                output.Add(op);
        }
        return output;
    }

    /// <summary>Anchors <paramref name="side"/> to <paramref name="anchor"/>, or removes that anchor with null. A new
    /// anchor gets the margin that keeps the item where it is; fill and centerIn turn into the sides they stand for
    /// first, and sides that conflict are removed.</summary>
    public static IReadOnlyList<Op> AnchorOps(SceneLayout layout, ItemId id, AnchorSide side, Anchor? anchor)
    {
        var doc = layout.Document;
        var anchors = Read(doc, id);
        var ops = new List<Op>();
        var sides = anchors.Sides.ToList();
        if (anchors.Fill is { } fill)
        {
            ops.Add(Set(id, "anchors.fill", null));
            sides.AddRange(new[] { AnchorSide.Left, AnchorSide.Right, AnchorSide.Top, AnchorSide.Bottom }.Select(l => (l, new Anchor(fill, l))));
        }
        if (anchors.CenterIn is { } center)
        {
            ops.Add(Set(id, "anchors.centerIn", null));
            sides.AddRange(new[] { AnchorSide.HorizontalCenter, AnchorSide.VerticalCenter }.Select(l => (l, new Anchor(center, l))));
        }
        var expanded = anchors.Fill is not null || anchors.CenterIn is not null;
        foreach (var (other, otherAnchor) in sides)
        {
            var drop = other == side || (anchor is not null && side.Conflicts().Contains(other));
            if (drop)
            {
                if (!expanded || anchors.Side(other) is not null)
                    ops.Add(Set(id, $"anchors.{other.QmlName()}", null));
                if (other != side)
                    ops.Add(Set(id, other.MarginName(), null));
            }
            else if (expanded && anchors.Side(other) is null)
                ops.Add(SetBinding(id, $"anchors.{other.QmlName()}", otherAnchor.Source));
        }
        if (anchor is not null)
        {
            var here = Edge(layout.Geometry(id), side);
            var line = LinePosition(layout, id, anchor.Target, anchor.Line);
            var offset = line is { } l ? (side is AnchorSide.Right or AnchorSide.Bottom ? l - here : here - l) : 0;
            ops.Add(SetBinding(id, $"anchors.{side.QmlName()}", anchor.Source));
            // An edge with the shared margin keeps it; otherwise the edge gets its own.
            var shared = Margin(doc, id, "anchors.margins");
            var margin = Round(offset);
            var isCenter = side is AnchorSide.HorizontalCenter or AnchorSide.VerticalCenter or AnchorSide.Baseline;
            var none = (margin == 0 && (isCenter || shared is null)) || (!isCenter && shared == margin);
            ops.Add(Set(id, side.MarginName(), none ? null : new PropValue.Number(margin)));
        }
        else
            ops.Add(Set(id, side.MarginName(), null));
        return Dedupe(ops);
    }

    /// <summary>Fills the target: every other anchor goes, margins stay.</summary>
    public static IReadOnlyList<Op> FillOps(SceneDocument doc, ItemId id, string target) =>
        [.. Clear(doc, id, keepMargins: true).Where(o => o is not Op.SetProp { Prop: "anchors.fill" }), SetBinding(id, "anchors.fill", target)];

    /// <summary>Centers the item in the target: every other anchor and margin goes.</summary>
    public static IReadOnlyList<Op> CenterOps(SceneDocument doc, ItemId id, string target) =>
        [.. Clear(doc, id, keepMargins: false).Where(o => o is not Op.SetProp { Prop: "anchors.centerIn" }), SetBinding(id, "anchors.centerIn", target)];

    /// <summary>Removes every anchor and margin, keeping the item where anchors put it: its position and anchored
    /// sizes become its x, y, width and height.</summary>
    public static IReadOnlyList<Op> ResetOps(SceneLayout layout, ItemId id)
    {
        var anchors = Read(layout.Document, id);
        var rect = layout.Geometry(id);
        var ops = Clear(layout.Document, id, keepMargins: false);
        void Bake(string prop, double value, bool when)
        {
            if (when)
                ops.Add(Set(id, prop, new PropValue.Number(Round(value))));
        }
        Bake("x", rect.X, anchors.Positions(true));
        Bake("y", rect.Y, anchors.Positions(false));
        Bake("width", rect.Width, anchors.Sizes(true));
        Bake("height", rect.Height, anchors.Sizes(false));
        return ops;
    }
}
