using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using DesignStudio.Studio.ViewModels;

namespace DesignStudio.Studio.Controls;

/// <summary>The Gradient section's bar: the gradient from left to right over a checkerboard, with a handle under
/// each stop. Click a handle to select it, drag it to move the stop, and click the bar to add a stop there.</summary>
public sealed class GradientBar : Control
{
    private const double Inset = 7;
    private const double BarHeight = 22;
    private const double HandleSize = 10;

    private static readonly IBrush Light = new SolidColorBrush(Color.Parse("#c8c8c8"));
    private static readonly IBrush Dark = new SolidColorBrush(Color.Parse("#8c8c8c"));
    private static readonly IPen FramePen = new Pen(new SolidColorBrush(Color.Parse("#80808080")), 1);
    private static readonly IPen HandlePen = new Pen(Brushes.White, 1.5);
    private static readonly IPen SelectedPen = new Pen(new SolidColorBrush(Color.Parse("#2d9cdb")), 2.5);

    private GradientEditorViewModel? _editor;
    private int? _dragging;
    private Point _pressedAt;
    private bool _moved;

    public GradientBar()
    {
        Height = BarHeight + HandleSize + 8;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor is not null)
            _editor.PropertyChanged -= OnEditorChanged;
        _editor = DataContext as GradientEditorViewModel;
        if (_editor is not null)
            _editor.PropertyChanged += OnEditorChanged;
        InvalidateVisual();
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    private Rect Bar => new(Inset, 2, Math.Max(1, Bounds.Width - 2 * Inset), BarHeight);

    public double PositionAt(double x) => Math.Clamp((x - Bar.X) / Bar.Width, 0, 1);

    public double XAt(double position) => Bar.X + position * Bar.Width;

    /// <summary>The stop whose handle or line is under <paramref name="point"/>, nearest first.</summary>
    public int? StopAt(Point point)
    {
        if (_editor?.Gradient is not { } gradient)
            return null;
        int? best = null;
        var bestDistance = HandleSize;
        for (var i = 0; i < gradient.Stops.Count; i++)
        {
            var d = Math.Abs(XAt(gradient.Stops[i].Position) - point.X);
            if (d <= bestDistance && point.Y >= Bar.Bottom - 4)
                (best, bestDistance) = (i, d);
        }
        return best;
    }

    public override void Render(DrawingContext context)
    {
        if (_editor?.Gradient is not { } gradient)
            return;
        var bar = Bar;
        using (context.PushClip(bar))
        {
            const double cell = 6;
            for (var y = 0; y * cell < bar.Height; y++)
                for (var x = 0; x * cell < bar.Width; x++)
                    context.FillRectangle((x + y) % 2 == 0 ? Light : Dark, new Rect(bar.X + x * cell, bar.Y + y * cell, cell, cell));
        }
        var stops = new GradientStops();
        foreach (var stop in gradient.Stops.OrderBy(s => s.Position))
            stops.Add(new GradientStop(Player.Painter.ToColor(stop.Color), stop.Position));
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = stops,
        };
        context.DrawRectangle(brush, FramePen, bar, 3, 3);
        for (var i = 0; i < gradient.Stops.Count; i++)
        {
            var stop = gradient.Stops[i];
            var x = XAt(stop.Position);
            var selected = i == _editor.SelectedStop;
            context.DrawLine(selected ? SelectedPen : HandlePen, new Point(x, bar.Y), new Point(x, bar.Bottom));
            var handle = new Rect(x - HandleSize / 2, bar.Bottom + 3, HandleSize, HandleSize);
            context.DrawRectangle(new SolidColorBrush(Player.Painter.ToColor(stop.Color with { A = 1 })), selected ? SelectedPen : HandlePen, handle, 2, 2);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_editor is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        var point = e.GetPosition(this);
        _pressedAt = point;
        _moved = false;
        if (StopAt(point) is { } index)
        {
            _editor.SelectedStop = index;
            _dragging = index;
            e.Pointer.Capture(this);
        }
        else if (Bar.Contains(point))
            _editor.AddStopAt(PositionAt(point.X));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging is not { } index || _editor is null)
            return;
        var point = e.GetPosition(this);
        if (!_moved && Math.Abs(point.X - _pressedAt.X) < 2)
            return;
        _moved = true;
        _editor.DragStop(index, PositionAt(point.X));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging is null)
            return;
        _dragging = null;
        e.Pointer.Capture(null);
        if (_moved)
            _editor?.Finish();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_dragging is not null && _moved)
            _editor?.Finish();
        _dragging = null;
    }
}
