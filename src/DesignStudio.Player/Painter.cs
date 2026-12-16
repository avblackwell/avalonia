using System.Globalization;
using Avalonia;
using Avalonia.Media;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Player;

/// <summary>Draws a laid-out scene the way Qt Quick shows it.</summary>
public sealed class Painter(SceneLayout layout, ImageCache images)
{

    /// <summary>The Qt Quick Controls style controls are drawn in.</summary>
    public DesignStudio.Scene.Projects.ControlStyle Style { get; init; }

    private ControlPainter? _controls;
    private ControlPainter Controls => _controls ??= new ControlPainter(layout, Style);

    /// <summary>Whether items the editor hides (◉ in the Navigator) are skipped.</summary>
    public bool HonorEditorFlags { get; init; } = true;

    public static Color ToColor(Rgba c) =>
        Color.FromArgb((byte)Math.Round(c.A * 255), (byte)Math.Round(c.R * 255), (byte)Math.Round(c.G * 255), (byte)Math.Round(c.B * 255));

    public static FormattedText Format(string text, TextStyle style, IBrush brush)
    {
        var family = string.IsNullOrWhiteSpace(style.Family) ? FontFamily.Default : new FontFamily(style.Family);
        var typeface = new Typeface(family, style.Italic ? FontStyle.Italic : FontStyle.Normal, style.Bold ? FontWeight.Bold : FontWeight.Normal);
        return new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, style.PixelSize, brush);
    }

    public void Draw(DrawingContext context)
    {
        var root = layout.Document.RootId;
        DrawItem(context, root);
    }

    private void DrawItem(DrawingContext context, ItemId id)
    {
        var item = layout.Document[id];
        if (!layout.IsVisual(item) || !layout.Bool(id, "visible", true) || (HonorEditorFlags && item.Editor.Hidden))
            return;
        var rect = layout.Geometry(id);
        if (id == layout.Document.RootId)
            rect = rect with { X = 0, Y = 0 };
        var rotation = layout.Number(id, "rotation");
        var opacity = Math.Clamp(layout.Number(id, "opacity", 1), 0, 1);
        var transform = Matrix.CreateTranslation(rect.X, rect.Y);
        if (rotation != 0)
        {
            // Qt turns items about their center by default.
            var (cx, cy) = (rect.Width / 2, rect.Height / 2);
            transform = Matrix.CreateTranslation(-cx, -cy) * Matrix.CreateRotation(rotation * Math.PI / 180) * Matrix.CreateTranslation(cx, cy) * transform;
        }
        using var _ = context.PushTransform(transform);
        using var __ = opacity < 1 ? context.PushOpacity(opacity) : default(DrawingContext.PushedState?);
        var bounds = new Avalonia.Rect(0, 0, Math.Max(0, rect.Width), Math.Max(0, rect.Height));
        DrawContent(context, item, bounds);
        // A project component's instance shows its file, at the instance's size.
        if (layout.Instance(id) is { } inner)
            new Painter(inner, images) { HonorEditorFlags = false, Style = Style }.Draw(context);
        var clips = layout.Bool(id, "clip") || item.TypeName is "SwipeView" or "ScrollView" or "StackView";
        using var ___ = clips ? context.PushClip(bounds) : default(DrawingContext.PushedState?);
        foreach (var child in layout.OrderedChildren(id))
            DrawItem(context, child);
    }

    private IBrush? Brush(ItemId id, string prop) =>
        layout.Color(id, prop) is { } c ? new SolidColorBrush(ToColor(c)) : null;

    private void DrawContent(DrawingContext context, Item item, Avalonia.Rect bounds)
    {
        var id = item.Id;
        if (item.TypeName != "Label" && Controls.Draw(context, item, bounds))
            return;
        switch (item.TypeName)
        {
            case "Rectangle":
            {
                var radius = Math.Min(layout.Number(id, "radius"), Math.Min(bounds.Width, bounds.Height) / 2);
                var fill = Gradient(item) ?? Brush(id, "color");
                var borderWidth = layout.Number(id, "border.width");
                var pen = borderWidth > 0 && Brush(id, "border.color") is { } stroke ? new Pen(stroke, borderWidth) : null;
                // Qt draws the border inside the rectangle.
                var inset = pen is null ? bounds : bounds.Deflate(borderWidth / 2);
                context.DrawRectangle(fill, pen, inset, radius, radius);
                break;
            }
            case "Window" or "ApplicationWindow":
                context.DrawRectangle(Brush(id, "color"), null, bounds);
                break;
            case "Text" or "Label":
                DrawText(context, id, layout.Text(id, "text"), bounds, Brush(id, "color") ?? Brushes.Black);
                break;
            case "Image":
                DrawImage(context, id, bounds);
                break;
        }
    }

    private void DrawText(DrawingContext context, ItemId id, string text, Avalonia.Rect bounds, IBrush brush)
    {
        var formatted = Format(text, layout.Style(id), brush);
        var wraps = layout.Text(id, "wrapMode") is not ("" or "NoWrap");
        if (wraps && bounds.Width > 0)
            formatted.MaxTextWidth = bounds.Width;
        formatted.TextAlignment = layout.Text(id, "horizontalAlignment") switch
        {
            "AlignHCenter" => TextAlignment.Center,
            "AlignRight" => TextAlignment.Right,
            "AlignJustify" => TextAlignment.Justify,
            _ => TextAlignment.Left,
        };
        if (!wraps && bounds.Width > 0)
            formatted.MaxTextWidth = Math.Max(bounds.Width, formatted.WidthIncludingTrailingWhitespace);
        var y = layout.Text(id, "verticalAlignment") switch
        {
            "AlignVCenter" => (bounds.Height - formatted.Height) / 2,
            "AlignBottom" => bounds.Height - formatted.Height,
            _ => 0,
        };
        context.DrawText(formatted, new Point(0, y));
    }

    private void DrawImage(DrawingContext context, ItemId id, Avalonia.Rect bounds)
    {
        if (images.Get(layout.Text(id, "source")) is not { } bitmap || bounds.Width <= 0 || bounds.Height <= 0)
            return;
        var source = new Avalonia.Rect(bitmap.Size);
        var dest = bounds;
        switch (layout.Text(id, "fillMode"))
        {
            case "PreserveAspectFit":
            {
                var scale = Math.Min(bounds.Width / source.Width, bounds.Height / source.Height);
                var size = source.Size * scale;
                dest = new Avalonia.Rect((bounds.Width - size.Width) / 2, (bounds.Height - size.Height) / 2, size.Width, size.Height);
                break;
            }
            case "PreserveAspectCrop":
            {
                var scale = Math.Max(bounds.Width / source.Width, bounds.Height / source.Height);
                var crop = new Size(bounds.Width / scale, bounds.Height / scale);
                source = new Avalonia.Rect((source.Width - crop.Width) / 2, (source.Height - crop.Height) / 2, crop.Width, crop.Height);
                break;
            }
            case "Pad":
            {
                var w = Math.Min(source.Width, bounds.Width);
                var h = Math.Min(source.Height, bounds.Height);
                source = new Avalonia.Rect((source.Width - w) / 2, (source.Height - h) / 2, w, h);
                dest = new Avalonia.Rect((bounds.Width - w) / 2, (bounds.Height - h) / 2, w, h);
                break;
            }
        }
        context.DrawImage(bitmap, source, dest);
    }

    /// <summary>A Rectangle's <c>gradient: Gradient { GradientStop {...} }</c>, which the editor keeps as text.</summary>
    private IBrush? Gradient(Item item)
    {
        var text = item.Preserved.FirstOrDefault(p => p.StartsWith("gradient:", StringComparison.Ordinal));
        if (text is null)
            return null;
        try
        {
            var file = QmlParser.Parse($"Item {{\n{text}\n}}");
            if (file.Root.Members.FirstOrDefault()?.Kind is not QmlMemberKind.Property { Value: QmlValue.Object { Value: var gradient } })
                return null;
            var horizontal = gradient.Members.Any(m => m.Kind is QmlMemberKind.Property { Name: "orientation", Value: QmlValue.Expr { Source: var o } } && o.Contains("Horizontal"));
            var stops = new GradientStops();
            foreach (var stop in gradient.Members.Select(m => m.Kind).OfType<QmlMemberKind.Object>().Where(o => o.Value.TypeName == "GradientStop"))
            {
                double position = 0;
                Rgba? color = null;
                foreach (var m in stop.Value.Members.Select(m => m.Kind).OfType<QmlMemberKind.Property>())
                {
                    if (m.Value is not QmlValue.Expr e)
                        continue;
                    if (m.Name == "position")
                        double.TryParse(e.Source, NumberStyles.Float, CultureInfo.InvariantCulture, out position);
                    else if (m.Name == "color" && QmlReader.StringLiteral(e.Source.Trim()) is { } c)
                        color = Rgba.Parse(c);
                }
                if (color is { } rgba)
                    stops.Add(new GradientStop(ToColor(rgba), position));
            }
            return stops.Count == 0 ? null : new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = horizontal ? new RelativePoint(1, 0, RelativeUnit.Relative) : new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = stops,
            };
        }
        catch (QmlSyntaxException)
        {
            return null;
        }
    }
}
