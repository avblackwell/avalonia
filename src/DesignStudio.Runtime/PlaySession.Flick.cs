using DesignStudio.Scene;
using DesignStudio.Scene.Eval;

namespace DesignStudio.Runtime;

/// <summary>Flicking: a press on a Flickable, ListView, GridView or ScrollView that nothing inside takes drags its
/// content, and a quick release lets it run on, slowing by <c>flickDeceleration</c> until it stops or reaches an end.
/// It sets <c>dragging</c>, <c>flicking</c> and <c>moving</c> and runs their handlers, as Qt does.</summary>
public sealed partial class PlaySession
{
    /// <summary>How far, in pixels, the pointer moves before a press on a view becomes a drag.</summary>
    public const double DragThreshold = 4;

    /// <summary>Below this speed, in pixels a second, a release stops instead of flicking.</summary>
    public const double MinimumFlickVelocity = 50;

    private sealed class FlickDrag
    {
        public required ItemId Id;
        public required (double X, double Y) Start;
        public required (double X, double Y) Content;
        public required bool AlongX;
        public required bool AlongY;
        public bool Dragging;
        public readonly List<(double T, double X, double Y)> Samples = [];
    }

    private sealed class Fling
    {
        public required ItemId Id;
        public double Vx;
        public double Vy;
    }

    private FlickDrag? _flickDrag;
    private Fling? _fling;

    /// <summary>The time in milliseconds that pointer moves are measured against; tests set their own.</summary>
    public Func<double> Now { get; set; } = () => System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

    /// <summary>Whether a flicked view is still running on.</summary>
    public bool IsFlicking => _fling is not null;

    /// <summary>A press nothing took: on a view that scrolls, it may become a drag.</summary>
    private bool PressFlickable(double x, double y)
    {
        _fling = null;
        foreach (var id in ItemsAt(x, y))
        {
            if (!SceneLayout.Scrolls(Document[id].TypeName) || !Layout.Bool(id, "interactive", true))
                continue;
            var (alongX, alongY) = FlickAxes(id);
            if (!alongX && !alongY)
                continue;
            _flickDrag = new FlickDrag
            {
                Id = id,
                Start = (x, y),
                Content = (Layout.Number(id, "contentX"), Layout.Number(id, "contentY")),
                AlongX = alongX,
                AlongY = alongY,
            };
            _flickDrag.Samples.Add((Now(), x, y));
            return true;
        }
        return false;
    }

    /// <summary>The directions a view flicks in: a list along its orientation, a Flickable as
    /// <c>flickableDirection</c> says, by default where its content is bigger than it.</summary>
    private (bool X, bool Y) FlickAxes(ItemId id)
    {
        var view = Layout.Geometry(id);
        var content = Layout.ScrollExtent(id);
        var item = Document[id];
        if (item.TypeName == "ListView")
            return Layout.Text(id, "orientation") == "ListView.Horizontal" ? (content.X > view.Width, false) : (false, content.Y > view.Height);
        return Layout.Text(id, "flickableDirection") switch
        {
            "Flickable.HorizontalFlick" => (true, false),
            "Flickable.VerticalFlick" => (false, true),
            "Flickable.HorizontalAndVerticalFlick" => (true, true),
            _ => (content.X > view.Width, content.Y > view.Height),
        };
    }

    private bool MoveFlickable(double x, double y)
    {
        if (_flickDrag is not { } drag)
            return false;
        drag.Samples.Add((Now(), x, y));
        if (drag.Samples.Count > 8)
            drag.Samples.RemoveAt(0);
        var (dx, dy) = (x - drag.Start.X, y - drag.Start.Y);
        if (!drag.Dragging)
        {
            if (Math.Max(drag.AlongX ? Math.Abs(dx) : 0, drag.AlongY ? Math.Abs(dy) : 0) < DragThreshold)
                return true;
            drag.Dragging = true;
            SetFlag(drag.Id, "dragging", true, "onDraggingChanged");
            SetFlag(drag.Id, "moving", true, "onMovingChanged");
            RunHandler(drag.Id, "onMovementStarted");
        }
        ScrollTo(drag.Id, drag.AlongX ? drag.Content.X - dx : null, drag.AlongY ? drag.Content.Y - dy : null);
        Refresh();
        return true;
    }

    private bool ReleaseFlickable(double x, double y)
    {
        if (_flickDrag is not { } drag)
            return false;
        _flickDrag = null;
        if (!drag.Dragging)
            return true;
        drag.Samples.Add((Now(), x, y));
        SetFlag(drag.Id, "dragging", false, "onDraggingChanged");
        // The speed over the last moves, at most maximumFlickVelocity.
        var now = drag.Samples[^1];
        var from = drag.Samples.LastOrDefault(s => now.T - s.T >= 30, drag.Samples[0]);
        var dt = Math.Max(1, now.T - from.T) / 1000;
        var max = Layout.Number(drag.Id, "maximumFlickVelocity", 2500);
        var vx = drag.AlongX ? Math.Clamp(-(now.X - from.X) / dt, -max, max) : 0;
        var vy = drag.AlongY ? Math.Clamp(-(now.Y - from.Y) / dt, -max, max) : 0;
        if (Math.Max(Math.Abs(vx), Math.Abs(vy)) < MinimumFlickVelocity)
        {
            EndMovement(drag.Id);
        }
        else
        {
            _fling = new Fling { Id = drag.Id, Vx = vx, Vy = vy };
            SetFlag(drag.Id, "flicking", true, "onFlickingChanged");
            RunHandler(drag.Id, "onFlickStarted");
        }
        Refresh();
        return true;
    }

    /// <summary>Moves a flicked view on by <paramref name="milliseconds"/>, slowing it down.</summary>
    private void StepFling(double milliseconds)
    {
        if (_fling is not { } fling)
            return;
        var dt = milliseconds / 1000;
        var deceleration = Math.Max(1, Layout.Number(fling.Id, "flickDeceleration", 1500));
        var speed = Math.Sqrt(fling.Vx * fling.Vx + fling.Vy * fling.Vy);
        var slower = Math.Max(0, speed - deceleration * dt);
        // The distance covered while slowing evenly from one speed to the other.
        var scale = speed > 0 ? (speed + slower) / 2 * dt / speed : 0;
        var x = Layout.Number(fling.Id, "contentX");
        var y = Layout.Number(fling.Id, "contentY");
        var moved = ScrollTo(fling.Id, fling.Vx != 0 ? x + fling.Vx * scale : null, fling.Vy != 0 ? y + fling.Vy * scale : null);
        var ratio = speed > 0 ? slower / speed : 0;
        fling.Vx *= ratio;
        fling.Vy *= ratio;
        if (slower <= 0 || !moved)
        {
            _fling = null;
            SetFlag(fling.Id, "flicking", false, "onFlickingChanged");
            RunHandler(fling.Id, "onFlickEnded");
            EndMovement(fling.Id);
        }
    }

    private void EndMovement(ItemId id)
    {
        SetFlag(id, "moving", false, "onMovingChanged");
        RunHandler(id, "onMovementEnded");
    }

    /// <summary>Sets contentX and contentY within the view's extent. False when neither moved.</summary>
    private bool ScrollTo(ItemId id, double? x, double? y)
    {
        var view = Layout.Geometry(id);
        var content = Layout.ScrollExtent(id);
        var moved = false;
        foreach (var (prop, value, extent, size) in new[] { ("contentX", x, content.X, view.Width), ("contentY", y, content.Y, view.Height) })
        {
            if (value is not { } v)
                continue;
            var next = Math.Clamp(v, 0, Math.Max(0, extent - size));
            if (Math.Abs(next - Layout.Number(id, prop)) < 0.01)
                continue;
            Write(id, prop, next);
            RunHandler(id, $"on{char.ToUpperInvariant(prop[0])}{prop[1..]}Changed");
            moved = true;
        }
        return moved;
    }

    private void SetFlag(ItemId id, string prop, bool value, string handler)
    {
        if (Layout.Bool(id, prop) == value && _written.ContainsKey((id, prop)))
            return;
        Write(id, prop, value);
        RunHandler(id, handler);
    }
}
