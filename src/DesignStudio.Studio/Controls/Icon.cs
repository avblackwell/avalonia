using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace DesignStudio.Studio.Controls;

/// <summary>A Lucide line icon, drawn in the text colour at <see cref="Size"/> pixels square.</summary>
public sealed class Icon : Control
{
    public static readonly StyledProperty<string?> KindProperty =
        AvaloniaProperty.Register<Icon, string?>(nameof(Kind));

    public static readonly StyledProperty<double> SizeProperty =
        AvaloniaProperty.Register<Icon, double>(nameof(Size), 16);

    /// <summary>The stroke width on the icon's 24 x 24 grid: 1.5 draws a 1 px line at 16 px.</summary>
    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<Icon, double>(nameof(StrokeThickness), 1.5);

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<Icon>();

    static readonly Dictionary<string, Geometry> Cache = [];

    static Icon()
    {
        AffectsRender<Icon>(KindProperty, SizeProperty, StrokeThicknessProperty, ForegroundProperty);
        AffectsMeasure<Icon>(SizeProperty);
    }

    public string? Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public double StrokeThickness { get => GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    /// <summary>The parsed outline for a Lucide name, or null for an unknown one.</summary>
    public static Geometry? GeometryFor(string? kind)
    {
        if (kind is null || !LucideIcons.Data.TryGetValue(kind, out var data))
            return null;
        if (!Cache.TryGetValue(kind, out var geometry))
            Cache[kind] = geometry = Geometry.Parse(data);
        return geometry;
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    public override void Render(DrawingContext context)
    {
        if (GeometryFor(Kind) is not { } geometry || Foreground is not { } brush)
            return;
        var scale = Size / 24;
        var offset = new Point((Bounds.Width - Size) / 2, (Bounds.Height - Size) / 2);
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offset.X, offset.Y)))
            context.DrawGeometry(null, new Pen(brush, StrokeThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), geometry);
    }
}
