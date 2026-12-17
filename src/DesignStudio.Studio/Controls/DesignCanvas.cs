using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using DesignStudio.Player;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Studio.ViewModels;

namespace DesignStudio.Studio.Controls;

/// <summary>
/// The 2D design surface: the scene as Qt shows it, with the selection drawn on top. Click to
/// select (Shift or Ctrl adds), drag to move, drag a marker to resize (Shift keeps the aspect
/// ratio, Alt resizes around the center), Escape cancels a drag, Ctrl with the wheel zooms.
/// Moving and resizing snap to the parent's edges, padding and center and to the siblings'
/// edges, centers and spacing, unless Snap is off or Ctrl is held; the lines snapped to show
/// while dragging.
/// </summary>
public sealed class DesignCanvas : SceneView
{
    private const double HandleSize = 8;
    private static readonly IBrush SelectionBrush = new SolidColorBrush(Color.Parse("#2d9cdb"));
    private static readonly IBrush HoverBrush = new SolidColorBrush(Color.Parse("#802d9cdb"));

    private EditorViewModel? _editor;
    private Point _pressScene;
    private int _handle = -1;
    /// <summary>While turning with the rotation handle: the item's center, and the angle and rotation it began at.</summary>
    private (Point Center, double StartAngle, double StartRotation)? _rotating;
    private bool _dragging;
    /// <summary>The handle of a PathView's path being dragged.</summary>
    private int? _pathPoint;
    private bool _moved;
    private List<(ItemId Id, Scene.Rect Start)> _dragItems = [];
    private ItemId? _hover;
    private static readonly IBrush GuideBrush = new SolidColorBrush(Color.Parse("#e0459b"));
    /// <summary>The dragged items' bounds in scene coordinates, the lines they snap to, and the parent's origin.</summary>
    private Scene.Rect _dragBounds;
    private SnapTargets? _targets;
    private Point _parentOrigin;
    /// <summary>The lines the drag snapped to, drawn while dragging: true for a vertical line at x.</summary>
    private readonly List<(bool Vertical, double At)> _guides = [];

    public DesignCanvas()
    {
        NullStateIsDefault = false;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Arrow);
    }

    public EditorViewModel? Editor
    {
        get => _editor;
        set
        {
            if (_editor is not null)
            {
                _editor.SelectionChanged -= OnSelectionChanged;
                _editor.TranslationResultsChanged -= OnSelectionChanged;
                _editor.SimulatedValuesChanged -= OnSimulatedValuesChanged;
            }
            _editor = value;
            if (_editor is not null)
            {
                _editor.SelectionChanged += OnSelectionChanged;
                _editor.TranslationResultsChanged += OnSelectionChanged;
                _editor.SimulatedValuesChanged += OnSimulatedValuesChanged;
            }
            InvalidateVisual();
        }
    }

    /// <summary>The canvas connects itself to the editor it shows: Play sessions and Properties use its layout.</summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is EditorViewModel editor && editor != _editor)
        {
            Editor = editor;
            editor.SessionFactory = StartSession;
            editor.LayoutProvider = () => Layout;
            LayoutChanged += (_, _) => editor.RefreshPropertiesSoon();
            FrameTimed += (_, frame) => editor.AddFrame(frame);
            editor.RecordingChanged += (_, _) =>
            {
                TimeFrames = editor.IsRecording;
                InvalidateVisual();
            };
            TimeFrames = editor.IsRecording;
        }
    }

    private void OnSelectionChanged(object? sender, EventArgs e) => InvalidateVisual();

    private void OnSimulatedValuesChanged(object? sender, EventArgs e) => Refresh();

    protected override void RenderOverlay(DrawingContext context, SceneLayout layout)
    {
        if (_editor is null || Session is not null)
            return;
        var thin = 1 / Zoom;
        // The last translation test: green fine, red missing, orange too wide.
        foreach (var ((id, _), result) in _editor.TranslationResults)
            if (layout.Document.Contains(id))
                context.DrawRectangle(null, new Pen(EditorViewModel.ResultBrush(result), thin * 2), ToAvalonia(layout.SceneRect(id)).Inflate(thin * 2));
        if (_hover is { } hover && layout.Document.Contains(hover) && !_editor.Selection.Contains(hover))
            context.DrawRectangle(null, new Pen(HoverBrush, thin), ToAvalonia(layout.SceneRect(hover)));
        foreach (var id in _editor.Selection.Where(layout.Document.Contains))
            context.DrawRectangle(null, new Pen(SelectionBrush, thin * 1.5), ToAvalonia(layout.SceneRect(id)));
        if (_dragging && _guides.Count > 0)
        {
            var root = layout.SceneRect(layout.Document.RootId);
            var pen = new Pen(GuideBrush, thin);
            foreach (var (vertical, at) in _guides)
                context.DrawLine(pen, vertical ? new Point(at, root.Y) : new Point(root.X, at), vertical ? new Point(at, root.Bottom) : new Point(root.Right, at));
        }
        if (_editor.Selection is [var single] && single != layout.Document.RootId && layout.Document.Contains(single))
        {
            var box = layout.SceneRect(single);
            foreach (var handle in Handles(box))
                context.DrawRectangle(Brushes.White, new Pen(SelectionBrush, thin), handle);
            // The rotation handle above the top edge.
            var knob = RotationKnob(box);
            context.DrawLine(new Pen(SelectionBrush, thin), new Point(knob.X, box.Y), knob);
            context.DrawEllipse(Brushes.White, new Pen(SelectionBrush, thin * 1.5), knob, HandleSize / 2 / Zoom, HandleSize / 2 / Zoom);
        }
        // A selected PathView shows the path its delegates follow.
        if (_editor.Selection is [var view] && layout.Document.Get(view) is { TypeName: "PathView" } pathView)
        {
            var box = layout.SceneRect(view);
            var path = ViewPath.Of(pathView) ?? ViewPath.Ellipse(box.Width, box.Height);
            var points = path.Polyline();
            var pen = new Pen(SelectionBrush, thin, new DashStyle([4, 3], 0));
            for (var i = 1; i < points.Count; i++)
                context.DrawLine(pen, new Point(box.X + points[i - 1].X, box.Y + points[i - 1].Y), new Point(box.X + points[i].X, box.Y + points[i].Y));
            // A path the file writes out can be reshaped: its points (round) and controls (square) drag.
            if (ViewPath.Of(pathView) is { } editable)
            {
                var tie = new Pen(SelectionBrush, thin);
                foreach (var (from, to) in editable.Ties())
                    context.DrawLine(tie, new Point(box.X + from.X, box.Y + from.Y), new Point(box.X + to.X, box.Y + to.Y));
                var size = HandleSize / Zoom;
                foreach (var (at, control) in editable.Handles())
                {
                    var center = new Point(box.X + at.X, box.Y + at.Y);
                    if (control)
                        context.DrawRectangle(SelectionBrush, new Pen(Brushes.White, thin), new Avalonia.Rect(center.X - size / 2, center.Y - size / 2, size, size));
                    else
                        context.DrawEllipse(Brushes.White, new Pen(SelectionBrush, thin * 1.5), center, size / 2, size / 2);
                }
            }
        }
    }

    /// <summary>The handle of the selected PathView's path under a point in scene coordinates, if any.</summary>
    private int? PathHandleAt(SceneLayout layout, Point at)
    {
        if (_editor?.SelectedViewPath is not { } path || _editor.Selection is not [var view] || !layout.Document.Contains(view))
            return null;
        var box = layout.SceneRect(view);
        var reach = (HandleSize / 2 + 2) / Zoom;
        var handles = path.Handles();
        // The last drawn is on top.
        for (var i = handles.Count - 1; i >= 0; i--)
            if (Math.Abs(box.X + handles[i].At.X - at.X) <= reach && Math.Abs(box.Y + handles[i].At.Y - at.Y) <= reach)
                return i;
        return null;
    }

    private static Avalonia.Rect ToAvalonia(Scene.Rect r) => new(r.X, r.Y, Math.Max(0, r.Width), Math.Max(0, r.Height));

    /// <summary>Where the rotation handle sits: centered above the item's top edge.</summary>
    private Point RotationKnob(Scene.Rect r) => new(r.X + r.Width / 2, r.Y - 22 / Zoom);

    /// <summary>The angle in degrees of <paramref name="point"/> around <paramref name="center"/>, 0 pointing up.</summary>
    private static double AngleAround(Point center, Point point) =>
        Math.Atan2(point.X - center.X, -(point.Y - center.Y)) * 180 / Math.PI;

    /// <summary>The eight resize markers, clockwise from the top-left corner.</summary>
    private IEnumerable<Avalonia.Rect> Handles(Scene.Rect r)
    {
        var s = HandleSize / Zoom;
        double[] xs = [r.X, r.X + r.Width / 2, r.Right, r.Right, r.Right, r.X + r.Width / 2, r.X, r.X];
        double[] ys = [r.Y, r.Y, r.Y, r.Y + r.Height / 2, r.Bottom, r.Bottom, r.Bottom, r.Y + r.Height / 2];
        for (var i = 0; i < 8; i++)
            yield return new Avalonia.Rect(xs[i] - s / 2, ys[i] - s / 2, s, s);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Session is not null)
            return;
        if (_editor is null || Layout is not { } layout || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        Focus();
        _pressScene = ToScene(e.GetPosition(this));
        _handle = -1;
        if (PathHandleAt(layout, _pressScene) is { } pathHandle && _editor.BeginPathPoint(pathHandle))
        {
            _pathPoint = pathHandle;
            _dragging = true;
            _moved = false;
            e.Pointer.Capture(this);
            return;
        }
        if (_editor.Selection is [var single] && single != layout.Document.RootId)
        {
            var box = layout.SceneRect(single);
            var handles = Handles(box).ToList();
            _handle = handles.FindIndex(h => h.Inflate(2 / Zoom).Contains(_pressScene));
            var knob = RotationKnob(box);
            if (_handle < 0 && Math.Abs(_pressScene.X - knob.X) * Zoom <= HandleSize && Math.Abs(_pressScene.Y - knob.Y) * Zoom <= HandleSize)
            {
                var center = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
                _rotating = (center, AngleAround(center, _pressScene), layout.Number(single, "rotation"));
                _dragItems = [(single, layout.Geometry(single))];
                _dragging = true;
                _moved = false;
                e.Pointer.Capture(this);
                _editor.BeginGesture("Rotate");
                return;
            }
        }
        if (_handle < 0)
        {
            var hit = layout.HitTest(_pressScene.X, _pressScene.Y);
            var additive = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0;
            if (hit is null || !_editor.Selection.Contains(hit.Value) || additive)
                _editor.Click(hit, additive);
        }
        var movable = _editor.Selection.Where(id => id != layout.Document.RootId).ToList();
        if (movable.Count == 0)
            return;
        _dragItems = movable.Select(id => (id, layout.Geometry(id))).ToList();
        PrepareSnapping(layout, movable);
        _dragging = true;
        _moved = false;
        e.Pointer.Capture(this);
        _editor.BeginGesture(_handle >= 0 ? "Resize" : "Move");
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_editor is null || Layout is not { } layout || Session is not null)
            return;
        var point = ToScene(e.GetPosition(this));
        if (!_dragging)
        {
            var hover = layout.HitTest(point.X, point.Y);
            if (hover != _hover)
            {
                _hover = hover;
                InvalidateVisual();
            }
            return;
        }
        var (dx, dy) = (point.X - _pressScene.X, point.Y - _pressScene.Y);
        if (!_moved && Math.Abs(dx) * Zoom < 3 && Math.Abs(dy) * Zoom < 3)
            return;
        _moved = true;
        if (_pathPoint is not null)
        {
            _editor.MovePathPoint(dx, dy);
            return;
        }
        if (_rotating is { } turn)
        {
            var rotation = Scene.Snapping.Rotation(turn.StartRotation, turn.StartAngle, AngleAround(turn.Center, point),
                (e.KeyModifiers & KeyModifiers.Shift) != 0, (e.KeyModifiers & KeyModifiers.Alt) != 0);
            _editor.UpdateGesture([(_dragItems[0].Id, "rotation", rotation)], round: false);
            return;
        }
        var changes = new List<(ItemId, string, double)>();
        var threshold = _editor.Snapping && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0 && _targets is not null
            ? Scene.Snapping.ThresholdPx / Zoom : -1;
        _guides.Clear();
        if (_handle >= 0)
        {
            var (id, r) = _dragItems[0];
            var targets = _targets;
            var origin = _parentOrigin;
            var rect = Scene.Snapping.Resize(r, ResizeHandle.All[_handle], Math.Round(dx), Math.Round(dy),
                fromCenter: (e.KeyModifiers & KeyModifiers.Alt) != 0, keepAspect: (e.KeyModifiers & KeyModifiers.Shift) != 0,
                (horizontal, v) =>
                {
                    if (threshold < 0 || targets is null)
                        return v;
                    var at = (horizontal ? origin.X : origin.Y) + v;
                    if (Scene.Snapping.Nearest([at], horizontal ? targets.Xs : targets.Ys, threshold) is not { } hit)
                        return v;
                    _guides.Add((horizontal, hit.Line));
                    return v + hit.Offset;
                });
            changes.AddRange([(id, "width", rect.Width), (id, "height", rect.Height)]);
            if (rect.X != r.X)
                changes.Add((id, "x", rect.X));
            if (rect.Y != r.Y)
                changes.Add((id, "y", rect.Y));
        }
        else
        {
            var (sdx, sdy, hx, hy) = _targets is { } targets
                ? Scene.Snapping.Move(_dragBounds, Math.Round(dx), Math.Round(dy), targets, threshold)
                : (dx, dy, null, null);
            if (hx is { } gx)
                _guides.Add((true, gx.Line));
            if (hy is { } gy)
                _guides.Add((false, gy.Line));
            _snapHits = (hx, hy);
            foreach (var (id, r) in _dragItems)
                changes.AddRange([(id, "x", r.X + sdx), (id, "y", r.Y + sdy)]);
        }
        _editor.UpdateGesture(changes);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        FinishDrag(commit: true);
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        FinishDrag(commit: true);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hover = null;
        InvalidateVisual();
    }

    /// <summary>The lines a drag of <paramref name="ids"/> snaps to: their parent's and the other children's.</summary>
    private void PrepareSnapping(SceneLayout layout, IReadOnlyList<ItemId> ids)
    {
        _targets = null;
        _guides.Clear();
        var doc = layout.Document;
        if (doc[ids[0]].Parent is not { } parent || ids.Any(id => doc[id].Parent != parent))
            return;
        var rects = ids.Select(layout.SceneRect).ToList();
        var left = rects.Min(r => r.X);
        var top = rects.Min(r => r.Y);
        _dragBounds = new Scene.Rect(left, top, rects.Max(r => r.Right) - left, rects.Max(r => r.Bottom) - top);
        var parentRect = layout.SceneRect(parent);
        _parentOrigin = new Point(parentRect.X, parentRect.Y);
        _snapSiblings = doc[parent].Children
            .Where(c => !ids.Contains(c) && layout.IsVisual(doc[c]) && layout.IsShown(c)).ToList();
        var siblings = _snapSiblings.Select(layout.SceneRect).ToList();
        _targets = new SnapTargets(parentRect, siblings, _editor?.SnapPadding ?? Scene.Snapping.DefaultGap, _editor?.SnapSpacing ?? Scene.Snapping.DefaultGap);
    }

    private (SnapHit? X, SnapHit? Y) _snapHits;
    private List<ItemId> _snapSiblings = [];

    private void FinishDrag(bool commit)
    {
        if (!_dragging)
            return;
        _dragging = false;
        if (_pathPoint is not null)
        {
            _pathPoint = null;
            _editor?.EndPathPoint(commit && _moved);
            return;
        }
        // Snapping with anchors anchors a moved item to what it snapped to.
        if (commit && _moved && _handle < 0 && _rotating is null && _editor is { Snapping: true, SnapAnchors: true } editor
            && _dragItems.Count == 1 && Layout is { } layout)
        {
            var hits = new List<(bool, int, string, int)>();
            foreach (var (horizontal, hit) in new[] { (true, _snapHits.X), (false, _snapHits.Y) })
            {
                if (hit is not { } h)
                    continue;
                var target = h.Source.Sibling is { } i ? _snapSiblings.ElementAtOrDefault(i) is var s && layout.Document.Contains(s) ? layout.Document[s].Name : null : "parent";
                if (!string.IsNullOrEmpty(target))
                    hits.Add((horizontal, h.Edge, target, h.Source.Line));
            }
            if (hits.Count > 0)
                editor.AnchorSnappedMove(_dragItems[0].Id, hits);
        }
        _snapHits = (null, null);
        _rotating = null;
        _guides.Clear();
        _editor?.EndGesture(commit && _moved);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && _dragging)
        {
            FinishDrag(commit: false);
            e.Handled = true;
        }
        // Arrows nudge the selection a pixel, ten with Shift.
        if (_editor is not null && Session is null && !_dragging && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            var step = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? 10 : 1;
            var (dx, dy) = e.Key switch { Key.Left => (-step, 0), Key.Right => (step, 0), Key.Up => (0, -step), _ => (0, step) };
            _editor.Nudge(dx, dy);
            e.Handled = true;
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (_editor is not null && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
        {
            if (e.Delta.Y > 0)
                _editor.ZoomInCommand.Execute(null);
            else if (e.Delta.Y < 0)
                _editor.ZoomOutCommand.Execute(null);
            e.Handled = true;
            return;
        }
        base.OnPointerWheelChanged(e);
    }
}
