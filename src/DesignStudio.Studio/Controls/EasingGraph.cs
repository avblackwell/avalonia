using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using DesignStudio.Studio.ViewModels;

namespace DesignStudio.Studio.Controls;

/// <summary>The easing editor's graph: time across, progress up, with room above 1 and below 0 for curves that
/// overshoot. A Bezier curve's points and handles can be dragged; a double-click adds a point.</summary>
public sealed class EasingGraph : Control
{
    /// <summary>How far below 0 and above 1 the graph shows.</summary>
    public const double Overshoot = 0.3;

    private const double Pad = 16;
    private const double Grab = 8;

    private static readonly IBrush Background = new SolidColorBrush(Color.Parse("#1e2127"));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.Parse("#33ffffff")), 1);
    private static readonly IPen FramePen = new Pen(new SolidColorBrush(Color.Parse("#66ffffff")), 1);
    private static readonly IPen CurvePen = new Pen(new SolidColorBrush(Color.Parse("#2d9cdb")), 2.5);
    private static readonly IPen HandlePen = new Pen(new SolidColorBrush(Color.Parse("#aaffffff")), 1);
    private static readonly IBrush PointBrush = Brushes.White;
    private static readonly IBrush SelectedBrush = new SolidColorBrush(Color.Parse("#f2c94c"));
    private static readonly IBrush PreviewBrush = new SolidColorBrush(Color.Parse("#eb5757"));

    private EasingEditorViewModel? _editor;
    private int? _dragging;

    public EasingGraph()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor is not null)
            _editor.PropertyChanged -= OnEditorChanged;
        _editor = DataContext as EasingEditorViewModel;
        if (_editor is not null)
            _editor.PropertyChanged += OnEditorChanged;
        InvalidateVisual();
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    /// <summary>The square the unit curve is drawn in, with the overshoot margins above and below.</summary>
    private Rect Plot
    {
        get
        {
            var side = Math.Max(10, Math.Min(Bounds.Width, Bounds.Height) - 2 * Pad);
            var x = (Bounds.Width - side) / 2;
            var y = (Bounds.Height - side) / 2;
            return new Rect(x, y, side, side);
        }
    }

    public Point ToScreen(double t, double v)
    {
        var p = Plot;
        var span = 1 + 2 * Overshoot;
        return new Point(p.X + t * p.Width, p.Bottom - (v + Overshoot) / span * p.Height);
    }

    public (double T, double V) FromScreen(Point point)
    {
        var p = Plot;
        var span = 1 + 2 * Overshoot;
        return ((point.X - p.X) / p.Width, (p.Bottom - point.Y) / p.Height * span - Overshoot);
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Background, new Rect(Bounds.Size));
        if (_editor is not { } editor)
            return;
        for (var i = 0; i <= 4; i++)
        {
            var f = i / 4.0;
            context.DrawLine(GridPen, ToScreen(f, -Overshoot), ToScreen(f, 1 + Overshoot));
            context.DrawLine(GridPen, ToScreen(0, f), ToScreen(1, f));
        }
        context.DrawRectangle(null, FramePen, new Rect(ToScreen(0, 1), ToScreen(1, 0)));

        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            const int steps = 240;
            g.BeginFigure(ToScreen(0, editor.ValueAt(0)), false);
            for (var i = 1; i <= steps; i++)
            {
                var t = i / (double)steps;
                g.LineTo(ToScreen(t, editor.ValueAt(t)));
            }
            g.EndFigure(false);
        }
        context.DrawGeometry(null, CurvePen, geometry);

        if (editor.IsBezier)
        {
            var points = editor.Points();
            for (var i = 0; i < points.Count; i++)
            {
                var (x, y) = points[i];
                var at = ToScreen(x, y);
                var isEnd = i % 3 == 2;
                if (!isEnd)
                {
                    // A handle hangs off the point it shapes: the first off the segment's start, the second off its end.
                    var anchor = i % 3 == 0 ? (i == 0 ? (0.0, 0.0) : points[i - 1]) : points[i + 1];
                    context.DrawLine(HandlePen, ToScreen(anchor.Item1, anchor.Item2), at);
                }
                var brush = editor.SelectedPoint == i ? SelectedBrush : PointBrush;
                if (isEnd)
                    context.DrawRectangle(brush, null, new Rect(at.X - 4, at.Y - 4, 8, 8));
                else
                    context.DrawEllipse(brush, null, at, 4.5, 4.5);
            }
        }

        if (editor.PreviewProgress is { } progress)
        {
            var value = editor.ValueAt(progress);
            context.DrawEllipse(PreviewBrush, null, ToScreen(progress, value), 5, 5);
            var plot = Plot;
            var bar = ToScreen(1, value);
            context.DrawEllipse(PreviewBrush, null, new Point(plot.Right + Pad / 2, bar.Y), 4, 4);
        }
    }

    /// <summary>The point or handle under the pointer, if any.</summary>
    public int? PointAt(Point position)
    {
        if (_editor is not { IsBezier: true } editor)
            return null;
        var points = editor.Points();
        int? best = null;
        var bestDistance = Grab;
        for (var i = 0; i < points.Count; i++)
        {
            var at = ToScreen(points[i].X, points[i].Y);
            var d = Math.Sqrt(Math.Pow(at.X - position.X, 2) + Math.Pow(at.Y - position.Y, 2));
            if (d <= bestDistance)
                (best, bestDistance) = (i, d);
        }
        return best;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_editor is not { } editor || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        var position = e.GetPosition(this);
        if (e.ClickCount == 2)
        {
            if (!editor.IsBezier)
                editor.MakeBezierCommand.Execute(null);
            editor.AddPoint(Math.Clamp(FromScreen(position).T, 0, 1));
            e.Handled = true;
            return;
        }
        _dragging = PointAt(position);
        editor.SelectedPoint = _dragging;
        if (_dragging is not null)
        {
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging is not { } index || _editor is not { } editor)
            return;
        var (t, v) = FromScreen(e.GetPosition(this));
        editor.MovePoint(index, t, Math.Clamp(v, -Overshoot * 2, 1 + Overshoot * 2));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging is null)
            return;
        _dragging = null;
        e.Pointer.Capture(null);
    }
}
