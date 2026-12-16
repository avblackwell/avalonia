namespace DesignStudio.Scene.Tests;

public sealed class SnappingTests
{
    private static readonly SnapTargets Targets = new(new Rect(0, 0, 400, 300), [new Rect(100, 100, 50, 50)]);

    [Fact]
    public void MovesSnapToTheParentAndSiblings()
    {
        // The left edge 3 px from the parent's padding line at 10.
        var (dx, dy, hx, hy) = Snapping.Move(new Rect(20, 50, 40, 40), -13, 0, Targets, 6);
        Assert.Equal(-10, dx);
        Assert.Equal(10, hx!.Value.Line);
        Assert.Equal(new SnapSource(null, 0), hx.Value.Source);
        // The bottom at 90 meets the sibling's top pushed out by the spacing.
        Assert.Equal(0, dy);
        Assert.Equal(90, hy!.Value.Line);
        Assert.Equal(new SnapSource(0, 0), hy.Value.Source);
        Assert.Equal(2, hy.Value.Edge);
        // The center lines up with the parent's center.
        Assert.Equal(180, Snapping.Move(new Rect(0, 0, 40, 40), 178, 0, Targets, 6).Dx);
        // Too far from everything, or snapping off: unchanged.
        Assert.Null(Snapping.Move(new Rect(0, 0, 4, 4), 60, 0, Targets, 2).X);
        Assert.Equal(-13, Snapping.Move(new Rect(20, 50, 40, 40), -13, 0, Targets, -1).Dx);
    }

    [Fact]
    public void ResizesFromMarkersWithAspectCenterAndSnapping()
    {
        var start = new Rect(10, 10, 100, 50);
        Assert.Equal(new Rect(10, 10, 120, 50), Snapping.Resize(start, new ResizeHandle(1, 0), 20, 99, false, false));
        Assert.Equal(new Rect(30, 20, 80, 40), Snapping.Resize(start, new ResizeHandle(-1, -1), 20, 10, false, false));
        // Shift keeps 2:1 from the larger change; Alt grows both sides.
        Assert.Equal(new Rect(10, 10, 200, 100), Snapping.Resize(start, new ResizeHandle(1, 1), 100, 10, false, true));
        Assert.Equal(new Rect(0, 10, 120, 50), Snapping.Resize(start, new ResizeHandle(1, 0), 10, 0, true, false));
        // Never smaller than 1.
        Assert.Equal(1, Snapping.Resize(start, new ResizeHandle(1, 0), -500, 0, false, false).Width);
        // The moved edge snaps: right edge 107 → 110.
        Assert.Equal(100, Snapping.Resize(new Rect(10, 10, 95, 50), new ResizeHandle(1, 0), 2, 0, false, false,
            (horizontal, v) => horizontal && Math.Abs(v - 110) < 6 ? 110 : v).Width);
    }

    [Fact]
    public void RotationSnapsWithShiftAndAlt()
    {
        Assert.Equal(12.3, Snapping.Rotation(10, 0, 2.3, false, false));
        Assert.Equal(15, Snapping.Rotation(10, 0, 3.4, true, false));
        Assert.Equal(-90, Snapping.Rotation(0, 0, 260, false, true));
    }
}
