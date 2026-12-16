namespace DesignStudio.Scene.Eval;

public enum AlignEdge { Left, HorizontalCenter, Right, Top, VerticalCenter, Bottom }

/// <summary>What items line up with: the bounds of the selection, the root item, or one item that stays put (the
/// first selected).</summary>
public enum AlignTo { Selection, Root, KeyObject }

/// <summary>The ops of an align or distribute, and how many items stayed where they were because anchors or a
/// positioner place them.</summary>
public sealed record Arranged(IReadOnlyList<Op> Ops, int Skipped);

/// <summary>Aligning and distributing the selection. Port of the align and distribute half of
/// <c>layout_commands.rs</c>.</summary>
public static class Arrange
{
    public static bool IsHorizontal(this AlignEdge edge) => edge is AlignEdge.Left or AlignEdge.HorizontalCenter or AlignEdge.Right;

    public static string Label(this AlignEdge edge) => edge switch
    {
        AlignEdge.Left => "Align left edges",
        AlignEdge.HorizontalCenter => "Align horizontal centers",
        AlignEdge.Right => "Align right edges",
        AlignEdge.Top => "Align top edges",
        AlignEdge.VerticalCenter => "Align vertical centers",
        _ => "Align bottom edges",
    };

    public static double Edge(Rect r, AlignEdge edge) => edge switch
    {
        AlignEdge.Left => r.X,
        AlignEdge.HorizontalCenter => r.X + r.Width / 2,
        AlignEdge.Right => r.Right,
        AlignEdge.Top => r.Y,
        AlignEdge.VerticalCenter => r.Y + r.Height / 2,
        _ => r.Bottom,
    };

    /// <summary>Moves of items by a scene-coordinate delta, as x or y edits in <paramref name="state"/>.</summary>
    private static List<Op> Moves(SceneLayout layout, StateId? state, IEnumerable<(ItemId Id, double Delta)> moved, bool horizontal)
    {
        var prop = horizontal ? "x" : "y";
        return moved.Where(m => Math.Abs(m.Delta) > 1e-9).Select(m =>
        {
            var r = layout.Geometry(m.Id);
            return (Op)new Op.SetProp(m.Id, state, prop, new PropValue.Number(Math.Round((horizontal ? r.X : r.Y) + m.Delta, 2)));
        }).ToList();
    }

    private static (List<ItemId> Items, int Skipped) Movable(SceneLayout layout, IReadOnlyList<ItemId> ids, bool horizontal)
    {
        var items = ids.Where(id => !layout.PlacedOnAxis(id, horizontal)).ToList();
        return (items, ids.Count - items.Count);
    }

    /// <summary>Lines up the items' <paramref name="edge"/> with the selection's bounds, the root, or the first item.</summary>
    public static Arranged Align(SceneLayout layout, StateId? state, IReadOnlyList<ItemId> ids, AlignEdge edge, AlignTo to)
    {
        var horizontal = edge.IsHorizontal();
        var (items, skipped) = Movable(layout, ids, horizontal);
        var rects = ids.Select(layout.SceneRect).ToList();
        if (rects.Count == 0)
            return new Arranged([], 0);
        var line = to switch
        {
            AlignTo.KeyObject => Edge(layout.SceneRect(ids[0]), edge),
            AlignTo.Root => Edge(layout.SceneRect(layout.Document.RootId), edge),
            _ => edge switch
            {
                AlignEdge.Left or AlignEdge.Top => rects.Min(r => Edge(r, edge)),
                AlignEdge.Right or AlignEdge.Bottom => rects.Max(r => Edge(r, edge)),
                _ => (rects.Min(r => Edge(r, horizontal ? AlignEdge.Left : AlignEdge.Top))
                    + rects.Max(r => Edge(r, horizontal ? AlignEdge.Right : AlignEdge.Bottom))) / 2,
            },
        };
        var moved = items.Where(id => !(to == AlignTo.KeyObject && id == ids[0]))
            .Select(id => (id, line - Edge(layout.SceneRect(id), edge)));
        return new Arranged(Moves(layout, state, moved, horizontal), skipped);
    }

    /// <summary>Spaces the items' <paramref name="edge"/>s evenly from the first item to the last; needs three.</summary>
    public static Arranged DistributeLines(SceneLayout layout, StateId? state, IReadOnlyList<ItemId> ids, AlignEdge edge)
    {
        var horizontal = edge.IsHorizontal();
        var (items, skipped) = Movable(layout, ids, horizontal);
        var placed = items.Select(id => (Id: id, Rect: layout.SceneRect(id))).OrderBy(p => Edge(p.Rect, edge)).ToList();
        if (placed.Count < 3)
            return new Arranged([], skipped);
        var first = Edge(placed[0].Rect, edge);
        var step = (Edge(placed[^1].Rect, edge) - first) / (placed.Count - 1);
        var moved = placed.Select((p, i) => (p.Id, first + step * i - Edge(p.Rect, edge)));
        return new Arranged(Moves(layout, state, moved, horizontal), skipped);
    }

    /// <summary>Equal gaps between the items, across or down. With a <paramref name="spacing"/> the items are laid out
    /// from the first one with that gap (two items are enough); without, the gaps share the space between the first
    /// item and the last (three are needed).</summary>
    public static Arranged DistributeSpacing(SceneLayout layout, StateId? state, IReadOnlyList<ItemId> ids, bool horizontal, double? spacing)
    {
        var (items, skipped) = Movable(layout, ids, horizontal);
        var (start, end) = horizontal ? (AlignEdge.Left, AlignEdge.Right) : (AlignEdge.Top, AlignEdge.Bottom);
        var placed = items.Select(id => (Id: id, Rect: layout.SceneRect(id))).OrderBy(p => Edge(p.Rect, start)).ToList();
        if (placed.Count < (spacing is null ? 3 : 2))
            return new Arranged([], skipped);
        double Length(Rect r) => Edge(r, end) - Edge(r, start);
        var gap = spacing ?? (Edge(placed[^1].Rect, end) - Edge(placed[0].Rect, start) - placed.Sum(p => Length(p.Rect))) / (placed.Count - 1);
        var at = Edge(placed[0].Rect, start);
        var moved = new List<(ItemId, double)>();
        foreach (var (id, rect) in placed)
        {
            moved.Add((id, at - Edge(rect, start)));
            at += Length(rect) + gap;
        }
        return new Arranged(Moves(layout, state, moved, horizontal), skipped);
    }
}
