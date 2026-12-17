using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using DesignStudio.Studio.Services;

namespace DesignStudio.Studio.Controls;

/// <summary>The Performance view's chart: the latest frames as stacked bars (clock, bindings, drawing) with the
/// 16.7 ms line.</summary>
public sealed class FrameChart : Control
{
    public static readonly StyledProperty<ObservableCollection<FrameSample>?> FramesProperty =
        AvaloniaProperty.Register<FrameChart, ObservableCollection<FrameSample>?>(nameof(Frames));

    /// <summary>The time the chart's height stands for, in milliseconds.</summary>
    public const double ScaleMs = 40;

    public static readonly IBrush UpdateBrush = new SolidColorBrush(Color.Parse("#a78bfa"));
    public static readonly IBrush ScriptBrush = new SolidColorBrush(Color.Parse("#f59e0b"));
    public static readonly IBrush DrawBrush = new SolidColorBrush(Color.Parse("#38bdf8"));

    public ObservableCollection<FrameSample>? Frames
    {
        get => GetValue(FramesProperty);
        set => SetValue(FramesProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FramesProperty)
        {
            if (change.OldValue is ObservableCollection<FrameSample> old)
                old.CollectionChanged -= OnFramesChanged;
            if (change.NewValue is ObservableCollection<FrameSample> frames)
                frames.CollectionChanged += OnFramesChanged;
            InvalidateVisual();
        }
    }

    private void OnFramesChanged(object? sender, NotifyCollectionChangedEventArgs e) => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        var bounds = Bounds;
        context.FillRectangle(new SolidColorBrush(Color.Parse("#18808080")), new Rect(bounds.Size));
        const double bar = 4, gap = 1;
        var shown = (int)Math.Max(0, bounds.Width / (bar + gap));
        var frames = Frames?.TakeLast(shown).ToList() ?? [];
        double Y(double ms) => bounds.Height - Math.Min(ms, ScaleMs) / ScaleMs * bounds.Height;
        for (var i = 0; i < frames.Count; i++)
        {
            var x = bounds.Width - (frames.Count - i) * (bar + gap);
            var f = frames[i].Frame;
            var bottom = 0.0;
            foreach (var (ms, brush) in new[] { (f.UpdateMs, UpdateBrush), (f.ScriptMs, ScriptBrush), (f.DrawMs, DrawBrush) })
            {
                var top = bottom + ms;
                if (ms > 0)
                    context.FillRectangle(brush, new Rect(x, Y(top), bar, Math.Max(1, Y(bottom) - Y(top))));
                bottom = top;
            }
        }
        var budget = Y(Profiler.BudgetMs);
        context.DrawLine(new Pen(new SolidColorBrush(Color.Parse("#ef4444")), 1, new DashStyle([4, 3], 0)),
            new Point(0, budget), new Point(bounds.Width, budget));
    }
}
