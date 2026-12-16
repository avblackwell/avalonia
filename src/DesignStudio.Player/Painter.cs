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
    private static readonly Color ControlFace = Color.Parse("#e0e0e0");
    private static readonly Color ControlAccent = Color.Parse("#21be2b");
    private static readonly Color ControlBorder = Color.Parse("#bdbdbd");
    private static readonly Color ControlText = Color.Parse("#26282a");
    private static readonly Color PaneFace = Color.Parse("#ffffff");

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
            new Painter(inner, images) { HonorEditorFlags = false }.Draw(context);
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
            case "Pane" or "Page":
                context.DrawRectangle(new SolidColorBrush(PaneFace), null, bounds);
                break;
            case "Frame":
                context.DrawRectangle(new SolidColorBrush(PaneFace), new Pen(new SolidColorBrush(ControlBorder), 1), bounds.Deflate(0.5), 2, 2);
                break;
            case "ToolBar":
                context.DrawRectangle(new SolidColorBrush(ControlFace), null, bounds);
                break;
            case "PageIndicator":
            {
                var count = (int)Math.Max(0, layout.Number(id, "count"));
                var current = (int)layout.Number(id, "currentIndex");
                for (var i = 0; i < count; i++)
                {
                    var brush = new SolidColorBrush(ControlText, i == current ? 0.95 : 0.35);
                    context.DrawEllipse(brush, null, new Point(10 + i * 20, bounds.Height / 2), 4, 4);
                }
                break;
            }
            case "Text" or "Label":
                DrawText(context, id, layout.Text(id, "text"), bounds, Brush(id, "color") ?? Brushes.Black);
                break;
            case "Image":
                DrawImage(context, id, bounds);
                break;
            case "Button":
            {
                context.DrawRectangle(new SolidColorBrush(ControlFace), null, bounds, 2, 2);
                DrawCentered(context, id, layout.Text(id, "text"), bounds);
                break;
            }
            case "CheckBox" or "Switch":
            {
                var on = layout.Bool(id, "checked");
                var indicator = item.TypeName == "Switch"
                    ? new Avalonia.Rect(6, bounds.Height / 2 - 10, 40, 20)
                    : new Avalonia.Rect(6, bounds.Height / 2 - 14, 28, 28);
                var r = item.TypeName == "Switch" ? 10 : 2;
                context.DrawRectangle(new SolidColorBrush(on && item.TypeName == "Switch" ? ControlAccent : Colors.White),
                    new Pen(new SolidColorBrush(on ? ControlAccent : ControlBorder), 1), indicator, r, r);
                if (item.TypeName == "Switch")
                {
                    var knob = new Avalonia.Rect(on ? indicator.Right - 20 : indicator.X, indicator.Y, 20, 20);
                    context.DrawEllipse(Brushes.White, new Pen(new SolidColorBrush(ControlBorder), 1), knob);
                }
                else if (on)
                    context.DrawRectangle(new SolidColorBrush(ControlAccent), null, indicator.Deflate(7), 1, 1);
                var label = Format(layout.Text(id, "text"), layout.Style(id), new SolidColorBrush(ControlText));
                context.DrawText(label, new Point(indicator.Right + 8, (bounds.Height - label.Height) / 2));
                break;
            }
            case "Slider" or "ProgressBar":
            {
                var from = layout.Number(id, "from");
                var to = layout.Number(id, "to", 1);
                var t = to == from ? 0 : Math.Clamp((layout.Number(id, "value") - from) / (to - from), 0, 1);
                var track = item.TypeName == "Slider"
                    ? new Avalonia.Rect(8, bounds.Height / 2 - 2, Math.Max(0, bounds.Width - 16), 4)
                    : bounds;
                context.DrawRectangle(new SolidColorBrush(ControlFace), null, track, 2, 2);
                context.DrawRectangle(new SolidColorBrush(ControlAccent), null, track.WithWidth(track.Width * t), 2, 2);
                if (item.TypeName == "Slider")
                    context.DrawEllipse(Brushes.White, new Pen(new SolidColorBrush(ControlBorder), 1),
                        new Point(track.X + track.Width * t, bounds.Height / 2), 13, 13);
                break;
            }
            case "TextField":
            {
                context.DrawRectangle(Brushes.White, new Pen(new SolidColorBrush(ControlBorder), 1), bounds.Deflate(0.5), 2, 2);
                var text = layout.Text(id, "text");
                var placeholder = text.Length == 0;
                var formatted = Format(placeholder ? layout.Text(id, "placeholderText") : text, layout.Style(id),
                    new SolidColorBrush(placeholder ? Color.Parse("#7f888888") : ControlText));
                context.DrawText(formatted, new Point(10, (bounds.Height - formatted.Height) / 2));
                break;
            }
        }
    }

    private void DrawCentered(DrawingContext context, ItemId id, string text, Avalonia.Rect bounds)
    {
        var formatted = Format(text, layout.Style(id), new SolidColorBrush(ControlText));
        context.DrawText(formatted, new Point((bounds.Width - formatted.Width) / 2, (bounds.Height - formatted.Height) / 2));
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
