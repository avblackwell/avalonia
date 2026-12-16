using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using DesignStudio.Scene;
using DesignStudio.Studio.ViewModels;
using Point = Avalonia.Point;
using Rect = Avalonia.Rect;

namespace DesignStudio.Studio.Controls;

/// <summary>The Curves view's graph: the shown number tracks of the current timeline, frames across and values
/// up. Drag a keyframe to change its frame and value, or the selected keyframe's spline handles; double-click a
/// curve to add a keyframe; Delete removes the selected one.</summary>
public sealed class CurvesGraph : Control
{
    private const double Left = 48;
    private const double Bottom = 20;
    private const double Pad = 10;
    private const double Grab = 7;

    private static readonly IBrush Background = new SolidColorBrush(Color.Parse("#1e2127"));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.Parse("#22ffffff")), 1);
    private static readonly IPen PlayheadPen = new Pen(new SolidColorBrush(Color.Parse("#eb5757")), 1);
    private static readonly IPen HandlePen = new Pen(new SolidColorBrush(Color.Parse("#aaffffff")), 1);
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.Parse("#88ffffff"));
    private static readonly IBrush SelectedBrush = new SolidColorBrush(Color.Parse("#f2c94c"));

    private EditorViewModel? _editor;

    /// <summary>What a drag holds: a keyframe, or a handle (1 or 2) of the spline into the selected keyframe.</summary>
    private (string Target, string Property, double Frame, int Handle)? _grab;
    private Point _dragAt;
    private (double Min, double Max) _range;

    public CurvesGraph()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor is not null)
            _editor.CurvesChanged -= OnCurvesChanged;
        _editor = DataContext as EditorViewModel;
        if (_editor is not null)
            _editor.CurvesChanged += OnCurvesChanged;
        InvalidateVisual();
    }

    private void OnCurvesChanged(object? sender, EventArgs e) => InvalidateVisual();

    private Rect Plot => new(Left, Pad, Math.Max(1, Bounds.Width - Left - Pad), Math.Max(1, Bounds.Height - Pad - Bottom));

    public Point ToScreen(double frame, double value)
    {
        var (p, e) = (Plot, _editor!);
        var span = Math.Max(1, e.EndFrame - e.StartFrame);
        return new Point(p.X + (frame - e.StartFrame) / span * p.Width,
            p.Bottom - (value - _range.Min) / Math.Max(1e-9, _range.Max - _range.Min) * p.Height);
    }

    public (double Frame, double Value) FromScreen(Point point)
    {
        var (p, e) = (Plot, _editor!);
        var span = Math.Max(1, e.EndFrame - e.StartFrame);
        return (e.StartFrame + (point.X - p.X) / p.Width * span,
            _range.Min + (p.Bottom - point.Y) / p.Height * (_range.Max - _range.Min));
    }

    private static FormattedText Label(string text) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 10, LabelBrush);

    /// <summary>A round step for grid lines about <paramref name="target"/> apart.</summary>
    private static double NiceStep(double target)
    {
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(target, 1e-9))));
        foreach (var m in new[] { 1, 2, 5, 10 })
            if (m * magnitude >= target)
                return m * magnitude;
        return 10 * magnitude;
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Background, new Rect(Bounds.Size));
        if (_editor is not { CurvesTimeline: not null } editor)
            return;
        if (_grab is null)
            _range = editor.CurveValueRange();
        var plot = Plot;

        var frameStep = NiceStep((editor.EndFrame - editor.StartFrame) / Math.Max(1, plot.Width / 80));
        for (var f = Math.Ceiling(editor.StartFrame / frameStep) * frameStep; f <= editor.EndFrame; f += frameStep)
        {
            var x = ToScreen(f, 0).X;
            context.DrawLine(GridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            context.DrawText(Label(Timelines.Format(f)), new Point(x + 2, plot.Bottom + 3));
        }
        var valueStep = NiceStep((_range.Max - _range.Min) / Math.Max(1, plot.Height / 40));
        for (var v = Math.Ceiling(_range.Min / valueStep) * valueStep; v <= _range.Max; v += valueStep)
        {
            var y = ToScreen(editor.StartFrame, v).Y;
            context.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            context.DrawText(Label(Timelines.Format(Math.Round(v, 6))), new Point(4, y - 7));
        }
        var playhead = ToScreen(editor.CurrentFrame, 0).X;
        context.DrawLine(PlayheadPen, new Point(playhead, plot.Top), new Point(playhead, plot.Bottom));

        foreach (var (group, color) in editor.ShownCurves())
        {
            var brush = new SolidColorBrush(Color.Parse(color));
            var pen = new Pen(brush, 2);
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                var first = true;
                for (var x = plot.Left; x <= plot.Right; x += 2)
                {
                    var frame = FromScreen(new Point(x, 0)).Frame;
                    if (EditorViewModel.CurveValue(group, frame) is not { } v)
                        continue;
                    var at = ToScreen(frame, v);
                    if (first)
                        g.BeginFigure(at, false);
                    else
                        g.LineTo(at);
                    first = false;
                }
                if (!first)
                    g.EndFigure(false);
            }
            context.DrawGeometry(null, pen, geometry);

            foreach (var key in group.Keyframes)
            {
                var at = ToScreen(key.Frame, EditorViewModel.CurveValue(group, key.Frame) ?? 0);
                var selected = editor.IsSelectedKeyframe(group.Target, group.Property, key.Frame);
                var diamond = new StreamGeometry();
                using (var g = diamond.Open())
                {
                    g.BeginFigure(new Point(at.X, at.Y - 5), true);
                    g.LineTo(new Point(at.X + 5, at.Y));
                    g.LineTo(new Point(at.X, at.Y + 5));
                    g.LineTo(new Point(at.X - 5, at.Y));
                    g.EndFigure(true);
                }
                context.DrawGeometry(selected ? SelectedBrush : brush, null, diamond);
                if (selected && Handles(group, key.Frame) is var (h1, h2, start, end))
                {
                    context.DrawLine(HandlePen, start, h1);
                    context.DrawLine(HandlePen, end, h2);
                    context.DrawEllipse(Brushes.White, null, h1, 4, 4);
                    context.DrawEllipse(Brushes.White, null, h2, 4, 4);
                }
            }
        }
        DrawDragged(context);
    }

    private void DrawDragged(DrawingContext context)
    {
        if (_grab is not null)
            context.DrawEllipse(null, new Pen(SelectedBrush, 1.5), _dragAt, 6, 6);
    }

    /// <summary>The selected keyframe's spline handles on screen, with the segment's ends.</summary>
    private (Point H1, Point H2, Point Start, Point End)? Handles(KeyframeGroup group, double frame)
    {
        if (EditorViewModel.SplineInto(group, frame) is not var (x1, y1, x2, y2))
            return null;
        var keys = group.Keyframes.ToList();
        var i = keys.FindIndex(k => Timelines.SameFrame(k.Frame, frame));
        var (a, b) = (keys[i - 1], keys[i]);
        var (va, vb) = (EditorViewModel.CurveValue(group, a.Frame) ?? 0, EditorViewModel.CurveValue(group, b.Frame) ?? 0);
        Point At(double x, double y) => ToScreen(a.Frame + x * (b.Frame - a.Frame), va + y * (vb - va));
        return (At(x1, y1), At(x2, y2), At(0, 0), At(1, 1));
    }

    /// <summary>What is under a point: a handle of the selected keyframe first, then a keyframe.</summary>
    public (string Target, string Property, double Frame, int Handle)? HitTest(Point point)
    {
        if (_editor is not { } editor)
            return null;
        static double D(Point a, Point b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
        foreach (var (group, _) in editor.ShownCurves())
            foreach (var key in group.Keyframes)
                if (editor.IsSelectedKeyframe(group.Target, group.Property, key.Frame) && Handles(group, key.Frame) is var (h1, h2, _, _))
                {
                    if (D(h1, point) <= Grab)
                        return (group.Target, group.Property, key.Frame, 1);
                    if (D(h2, point) <= Grab)
                        return (group.Target, group.Property, key.Frame, 2);
                }
        foreach (var (group, _) in editor.ShownCurves().Reverse())
            foreach (var key in group.Keyframes)
                if (D(ToScreen(key.Frame, EditorViewModel.CurveValue(group, key.Frame) ?? 0), point) <= Grab)
                    return (group.Target, group.Property, key.Frame, 0);
        return null;
    }

    /// <summary>The shown curve nearest a point, within a few pixels.</summary>
    private KeyframeGroup? CurveAt(Point point)
    {
        if (_editor is not { } editor)
            return null;
        var frame = FromScreen(point).Frame;
        return editor.ShownCurves()
            .Select(c => (c.Group, Y: EditorViewModel.CurveValue(c.Group, frame) is { } v ? ToScreen(frame, v).Y : double.NaN))
            .Where(c => !double.IsNaN(c.Y) && Math.Abs(c.Y - point.Y) <= Grab * 1.5)
            .OrderBy(c => Math.Abs(c.Y - point.Y)).Select(c => c.Group).FirstOrDefault();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (_editor is not { } editor || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        var point = e.GetPosition(this);
        if (e.ClickCount == 2)
        {
            if (CurveAt(point) is { } group)
                editor.AddCurveKeyframe(group.Target, group.Property, FromScreen(point).Frame);
            e.Handled = true;
            return;
        }
        _grab = HitTest(point);
        _dragAt = point;
        if (_grab is { } grab)
        {
            if (grab.Handle == 0)
                editor.SelectCurveKeyframe(grab.Target, grab.Property, grab.Frame);
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_grab is null)
            return;
        _dragAt = e.GetPosition(this);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_grab is not { } grab || _editor is not { } editor)
            return;
        _grab = null;
        e.Pointer.Capture(null);
        var point = e.GetPosition(this);
        if (grab.Handle == 0)
        {
            var (frame, value) = FromScreen(point);
            editor.MoveCurveKeyframe(grab.Target, grab.Property, grab.Frame, frame, value);
        }
        else if (editor.CurvesTimeline?.Group(grab.Target, grab.Property) is { } group
                 && EditorViewModel.SplineInto(group, grab.Frame) is var (x1, y1, x2, y2))
        {
            var keys = group.Keyframes.ToList();
            var i = keys.FindIndex(k => Timelines.SameFrame(k.Frame, grab.Frame));
            var (a, b) = (keys[i - 1], keys[i]);
            var (va, vb) = (EditorViewModel.CurveValue(group, a.Frame) ?? 0, EditorViewModel.CurveValue(group, b.Frame) ?? 0);
            var (f, v) = FromScreen(point);
            var x = (f - a.Frame) / Math.Max(1e-9, b.Frame - a.Frame);
            var y = Math.Abs(vb - va) < 1e-9 ? 0 : (v - va) / (vb - va);
            if (grab.Handle == 1)
                editor.SetSplineInto(grab.Target, grab.Property, grab.Frame, x, y, x2, y2);
            else
                editor.SetSplineInto(grab.Target, grab.Property, grab.Frame, x1, y1, x, y);
        }
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key is Key.Delete or Key.Back && _editor is { } editor)
        {
            editor.DeleteCurveKeyframeCommand.Execute(null);
            e.Handled = true;
        }
    }
}
