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
/// select (Shift or Ctrl adds), drag to move, drag a marker to resize, Escape cancels a drag,
/// Ctrl with the wheel zooms.
/// </summary>
public sealed class DesignCanvas : SceneView
{
    private const double HandleSize = 8;
    private static readonly IBrush SelectionBrush = new SolidColorBrush(Color.Parse("#2d9cdb"));
    private static readonly IBrush HoverBrush = new SolidColorBrush(Color.Parse("#802d9cdb"));

    private EditorViewModel? _editor;
    private Point _pressScene;
    private int _handle = -1;
    private bool _dragging;
    private bool _moved;
    private List<(ItemId Id, Scene.Rect Start)> _dragItems = [];
    private ItemId? _hover;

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
            }
            _editor = value;
            if (_editor is not null)
            {
                _editor.SelectionChanged += OnSelectionChanged;
                _editor.TranslationResultsChanged += OnSelectionChanged;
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
        }
    }

    private void OnSelectionChanged(object? sender, EventArgs e) => InvalidateVisual();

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
        // A selected PathView shows the path its delegates follow.
        if (_editor.Selection is [var view] && layout.Document.Get(view) is { TypeName: "PathView" } pathView)
        {
            var box = layout.SceneRect(view);
            var path = ViewPath.Of(pathView) ?? ViewPath.Ellipse(box.Width, box.Height);
            var points = path.Polyline();
            var pen = new Pen(SelectionBrush, thin, new DashStyle([4, 3], 0));
            for (var i = 1; i < points.Count; i++)
                context.DrawLine(pen, new Point(box.X + points[i - 1].X, box.Y + points[i - 1].Y), new Point(box.X + points[i].X, box.Y + points[i].Y));
        }
        if (_editor.Selection is [var single] && single != layout.Document.RootId && layout.Document.Contains(single))
        {
            foreach (var handle in Handles(layout.SceneRect(single)))
                context.DrawRectangle(Brushes.White, new Pen(SelectionBrush, thin), handle);
        }
    }

    private static Avalonia.Rect ToAvalonia(Scene.Rect r) => new(r.X, r.Y, Math.Max(0, r.Width), Math.Max(0, r.Height));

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
        if (_editor.Selection is [var single] && single != layout.Document.RootId)
        {
            var handles = Handles(layout.SceneRect(single)).ToList();
            _handle = handles.FindIndex(h => h.Inflate(2 / Zoom).Contains(_pressScene));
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
        var changes = new List<(ItemId, string, double)>();
        if (_handle >= 0)
        {
            var (id, r) = _dragItems[0];
            double x = r.X, y = r.Y, w = r.Width, h = r.Height;
            if (_handle is 0 or 6 or 7) { x += Math.Min(dx, w - 1); w = Math.Max(1, w - dx); }
            if (_handle is 2 or 3 or 4) w = Math.Max(1, w + dx);
            if (_handle is 0 or 1 or 2) { y += Math.Min(dy, h - 1); h = Math.Max(1, h - dy); }
            if (_handle is 4 or 5 or 6) h = Math.Max(1, h + dy);
            changes.AddRange([(id, "x", x), (id, "y", y), (id, "width", w), (id, "height", h)]);
        }
        else
        {
            foreach (var (id, r) in _dragItems)
                changes.AddRange([(id, "x", r.X + dx), (id, "y", r.Y + dy)]);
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

    private void FinishDrag(bool commit)
    {
        if (!_dragging)
            return;
        _dragging = false;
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
