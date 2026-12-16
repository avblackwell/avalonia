namespace DesignStudio.Scene;

/// <summary>What a snap line belongs to: the parent (<see cref="Sibling"/> null) or a sibling, and which of its lines:
/// 0 for the left or top edge, 1 for the center, 2 for the right or bottom edge.</summary>
public readonly record struct SnapSource(int? Sibling, int Line);

/// <summary>A snap made while moving: the line, the moving item's edge that met it (0 start, 1 center, 2 end) and
/// what the line belongs to.</summary>
public readonly record struct SnapHit(double Line, int Edge, SnapSource Source);

/// <summary>Lines that moved or resized edges snap to, in scene coordinates: the parent's edges, its edges inset by
/// the padding and its center, plus each sibling's edges, center, and edges pushed out by the spacing.</summary>
public sealed class SnapTargets
{
    public List<double> Xs { get; } = [];
    public List<double> Ys { get; } = [];
    public List<SnapSource> XSources { get; } = [];
    public List<SnapSource> YSources { get; } = [];

    public SnapTargets(Rect parent, IReadOnlyList<Rect> siblings, double padding = Snapping.DefaultGap, double spacing = Snapping.DefaultGap)
    {
        Add(parent, null, padding);
        for (var i = 0; i < siblings.Count; i++)
            Add(siblings[i], i, -spacing); // Outside a sibling: the gap is pushed out from its edges.
    }

    private void Add(Rect r, int? sibling, double gap)
    {
        int[] lines = [0, 2, 1, 0, 2];
        Xs.AddRange([r.X, r.Right, r.X + r.Width / 2, r.X + gap, r.Right - gap]);
        Ys.AddRange([r.Y, r.Bottom, r.Y + r.Height / 2, r.Y + gap, r.Bottom - gap]);
        foreach (var line in lines)
        {
            XSources.Add(new SnapSource(sibling, line));
            YSources.Add(new SnapSource(sibling, line));
        }
    }
}

/// <summary>Which marker is dragged: -1, 0 or 1 on each axis (left, middle, right; top, middle, bottom).</summary>
public readonly record struct ResizeHandle(int X, int Y)
{
    /// <summary>The eight markers, clockwise from the top-left corner.</summary>
    public static IReadOnlyList<ResizeHandle> All { get; } =
        [new(-1, -1), new(0, -1), new(1, -1), new(1, 0), new(1, 1), new(0, 1), new(-1, 1), new(-1, 0)];
}

/// <summary>
/// Geometry for the canvas tools, free of any UI so it is tested directly: snapping edges and centers to the parent and
/// siblings, resizing from a marker, and rotation angles. Port of <c>snap.rs</c>.
/// </summary>
public static class Snapping
{
    /// <summary>Qt Design Studio's "parent item padding" and "sibling item spacing".</summary>
    public const double DefaultGap = 10;

    /// <summary>How close, in screen pixels, an edge must come to a line to snap to it.</summary>
    public const double ThresholdPx = 6;

    /// <summary>The nearest line to any of <paramref name="values"/> within <paramref name="threshold"/>: the offset
    /// to add to snap, the line, and which value and line met.</summary>
    public static (double Offset, double Line, int Value, int LineIndex)? Nearest(IReadOnlyList<double> values, IReadOnlyList<double> lines, double threshold)
    {
        (double Offset, double Line, int Value, int LineIndex)? best = null;
        for (var v = 0; v < values.Count; v++)
            for (var l = 0; l < lines.Count; l++)
            {
                var offset = lines[l] - values[v];
                if (Math.Abs(offset) <= threshold && (best is null || Math.Abs(offset) < Math.Abs(best.Value.Offset)))
                    best = (offset, lines[l], v, l);
            }
        return best;
    }

    /// <summary>Snaps a rectangle moved by (<paramref name="dx"/>, <paramref name="dy"/>): the adjusted move and what
    /// each axis snapped to. A negative threshold turns snapping off.</summary>
    public static (double Dx, double Dy, SnapHit? X, SnapHit? Y) Move(Rect rect, double dx, double dy, SnapTargets targets, double threshold)
    {
        var l = rect.X + dx;
        var t = rect.Y + dy;
        var sx = Nearest([l, l + rect.Width / 2, l + rect.Width], targets.Xs, threshold);
        var sy = Nearest([t, t + rect.Height / 2, t + rect.Height], targets.Ys, threshold);
        SnapHit? Hit((double Offset, double Line, int Value, int LineIndex)? found, List<SnapSource> sources) =>
            found is { } f ? new SnapHit(f.Line, f.Value, sources[f.LineIndex]) : null;
        return (dx + (sx?.Offset ?? 0), dy + (sy?.Offset ?? 0), Hit(sx, targets.XSources), Hit(sy, targets.YSources));
    }

    /// <summary>The rectangle after dragging <paramref name="handle"/> by (<paramref name="dx"/>, <paramref name="dy"/>).
    /// <paramref name="snap"/> is offered each moved edge's new coordinate (true for x) and returns a snapped one.
    /// Alt resizes around the center (<paramref name="fromCenter"/>), Shift keeps the aspect ratio. Sizes stay at
    /// least 1.</summary>
    public static Rect Resize(Rect start, ResizeHandle handle, double dx, double dy, bool fromCenter, bool keepAspect, Func<bool, double, double>? snap = null)
    {
        snap ??= (_, v) => v;
        var k = fromCenter ? 2 : 1;
        double Length(double pos, double len, int side, double d, bool horizontal) => side switch
        {
            1 => len + k * (snap(horizontal, pos + len + d) - (pos + len)),
            -1 => len - k * (snap(horizontal, pos + d) - pos),
            _ => len,
        };
        var w = Math.Max(1, Length(start.X, start.Width, handle.X, dx, true));
        var h = Math.Max(1, Length(start.Y, start.Height, handle.Y, dy, false));
        if (keepAspect && start.Width > 0 && start.Height > 0)
        {
            var ratio = start.Width / start.Height;
            var byWidth = (handle.X, handle.Y) switch
            {
                (0, _) => false,
                (_, 0) => true,
                _ => Math.Abs(w / start.Width - 1) >= Math.Abs(h / start.Height - 1),
            };
            if (byWidth)
                h = w / ratio;
            else
                w = h * ratio;
        }
        // Keep the opposite side, or the center, where it was.
        double Place(double pos, double len, double newLen, int side) =>
            fromCenter || (side == 0 && newLen != len) ? pos + (len - newLen) / 2 : side == -1 ? pos + len - newLen : pos;
        return new Rect(Place(start.X, start.Width, w, handle.X), Place(start.Y, start.Height, h, handle.Y), w, h);
    }

    /// <summary>The rotation after turning from <paramref name="startAngle"/> to <paramref name="angle"/> (degrees,
    /// around the item's center), starting at <paramref name="startRotation"/>. Shift snaps to 5°, Alt to 45°.</summary>
    public static double Rotation(double startRotation, double startAngle, double angle, bool shift, bool alt)
    {
        var r = startRotation + (angle - startAngle);
        r = ((r + 180) % 360 + 360) % 360 - 180;
        var step = alt ? 45 : shift ? 5 : 0.1;
        r = Math.Round(r / step) * step;
        return Math.Round(r * 10) / 10;
    }
}
