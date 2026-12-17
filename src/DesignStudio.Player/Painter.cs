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
        DrawOverlay(context);
    }

    /// <summary>What shows above the scene: tool tips, and open popups over a dim when modal.</summary>
    private void DrawOverlay(DrawingContext context)
    {
        var doc = layout.Document;
        var size = layout.Geometry(doc.RootId);
        foreach (var item in doc.AllItems())
        {
            var id = item.Id;
            if (layout.Get(id, "ToolTip.visible") is true && layout.Text(id, "ToolTip.text") is { Length: > 0 } tip)
            {
                // An attached tool tip shows centred above its item.
                var r = layout.SceneRect(id);
                var text = Format(tip, new TextStyle("", 13, false, false), Brushes.White);
                var (w, h) = (text.Width + 12, text.Height + 8);
                var box = new Avalonia.Rect(Math.Max(0, r.X + (r.Width - w) / 2), Math.Max(0, r.Y - h - 4), w, h);
                context.DrawRectangle(new SolidColorBrush(Color.FromArgb(230, 0x30, 0x30, 0x30)), null, box, 2, 2);
                context.DrawText(text, new Point(box.X + 6, box.Y + 4));
            }
            if (!Popups.IsPopup(item.TypeName) || !layout.Bool(id, "visible", true))
                continue;
            // `dim` follows `modal` unless set, except that menus never dim.
            var dim = item.Props.ContainsKey("dim") ? layout.Bool(id, "dim") : item.TypeName != "Menu" && layout.Bool(id, "modal");
            if (dim)
                context.DrawRectangle(new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0)), null, new Avalonia.Rect(0, 0, size.Width, size.Height));
            var parent = item.Parent is { } p ? layout.SceneRect(p) : default;
            using var _ = context.PushTransform(Matrix.CreateTranslation(parent.X, parent.Y));
            DrawItem(context, id, popup: true);
        }
    }

    private void DrawItem(DrawingContext context, ItemId id, bool popup = false, bool asSource = false)
    {
        var item = layout.Document[id];
        // A MultiEffect's source draws through the effect even when hidden, as Qt's does.
        if (!layout.IsVisual(item) || (!asSource && !layout.Bool(id, "visible", true)) || (HonorEditorFlags && item.Editor.Hidden && !asSource))
            return;
        // Popups draw above everything, in the overlay.
        if (!popup && Popups.IsPopup(item.TypeName))
            return;
        var rect = layout.Geometry(id);
        if (id == layout.Document.RootId)
            rect = rect with { X = 0, Y = 0 };
        var rotation = layout.Number(id, "rotation");
        var opacity = Math.Clamp(layout.Number(id, "opacity", 1), 0, 1);
        var scale = layout.Number(id, "scale", 1);
        var transform = Matrix.CreateTranslation(rect.X, rect.Y);
        if (rotation != 0 || scale != 1)
        {
            // Qt turns and scales items about their center by default.
            var (cx, cy) = (rect.Width / 2, rect.Height / 2);
            transform = Matrix.CreateTranslation(-cx, -cy) * Matrix.CreateScale(scale, scale) * Matrix.CreateRotation(rotation * Math.PI / 180)
                * Matrix.CreateTranslation(cx, cy) * transform;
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
        // What a Loader or StackView loaded; a StackView changing pages slides the old one out and the new one in.
        if (layout.Overrides is IStackTransitions stacks && stacks.StackTransition(id) is { } move)
        {
            var p = move.Eased;
            var direction = move.Pop ? -1 : 1;
            if (layout.LoadedPage(id, move.From) is { } leaving)
            {
                using var _l = context.PushTransform(Matrix.CreateTranslation(-direction * bounds.Width * p, 0));
                new Painter(leaving, images) { HonorEditorFlags = false, Style = Style }.Draw(context);
            }
            if (layout.Loaded(id) is { } entering)
            {
                using var _e = context.PushTransform(Matrix.CreateTranslation(direction * bounds.Width * (1 - p), 0));
                new Painter(entering, images) { HonorEditorFlags = false, Style = Style }.Draw(context);
            }
        }
        else if (layout.Loaded(id) is { } loaded)
            new Painter(loaded, images) { HonorEditorFlags = false, Style = Style }.Draw(context);
        // A view's delegates, one per model row.
        foreach (var (cell, row) in layout.ViewCells(id))
        {
            using var ____ = context.PushTransform(Matrix.CreateTranslation(cell.X, cell.Y));
            new Painter(row, images) { HonorEditorFlags = false, Style = Style }.Draw(context);
        }
        if (item.TypeName == "FlipableItem")
        {
            // The front is the first child; turned past 90 degrees, the back (the second) shows.
            var back = StudioShapes.ShowsBack(layout.Number(id, "flipAngle"));
            var children = layout.Document[id].Children;
            if (children.Count > (back ? 1 : 0))
            {
                var face = layout.Number(id, back ? "opacityBack" : "opacityFront", 1);
                using var ____ = face < 1 ? context.PushOpacity(Math.Clamp(face, 0, 1)) : default(DrawingContext.PushedState?);
                DrawItem(context, children[back ? 1 : 0]);
            }
            return;
        }
        foreach (var child in layout.OrderedChildren(id))
            DrawItem(context, child);
    }

    /// <summary>Fills and strokes a Studio Components shape.</summary>
    private void DrawShape(DrawingContext context, Item item, Avalonia.Rect bounds)
    {
        var id = item.Id;
        var outline = StudioShapes.OutlineOf(item.TypeName, bounds.Width, bounds.Height,
            (name, fallback) => layout.Get(id, name) is double d ? d : fallback,
            (name, fallback) => layout.Get(id, name) is bool b ? b : fallback,
            name => layout.Document.Value(id, name, layout.State) is not null);
        if (outline is null)
            return;
        static StreamGeometry Geometry(IEnumerable<Contour> contours, bool filled)
        {
            var geometry = new StreamGeometry();
            using var g = geometry.Open();
            g.SetFillRule(FillRule.EvenOdd);
            foreach (var contour in contours.Where(c => c.Points.Count >= 2))
            {
                g.BeginFigure(new Point(contour.Points[0].X, contour.Points[0].Y), filled);
                foreach (var p in contour.Points.Skip(1))
                    g.LineTo(new Point(p.X, p.Y));
                g.EndFigure(contour.Closed);
            }
            return geometry;
        }
        if (outline.Fill.Count > 0 && (Gradient(item) ?? (layout.Color(id, "fillColor") is { A: > 0 } fill ? new SolidColorBrush(ToColor(fill)) : null)) is { } brush)
            context.DrawGeometry(brush, null, Geometry(outline.Fill, true));
        var width = Math.Max(0, layout.Number(id, "strokeWidth", 4));
        if (width <= 0 || layout.Color(id, "strokeColor") is not { A: > 0 } stroke)
            return;
        var pen = new Pen(new SolidColorBrush(ToColor(stroke)), width)
        {
            LineJoin = layout.Text(id, "joinStyle") switch
            {
                "ShapePath.BevelJoin" => PenLineJoin.Bevel,
                "ShapePath.RoundJoin" => PenLineJoin.Round,
                _ => PenLineJoin.Miter,
            },
            // A plain arc ends in its cap; round ends are round caps.
            LineCap = item.TypeName == "ArcItem" && layout.Bool(id, "round") ? PenLineCap.Round : layout.Text(id, "capStyle") switch
            {
                "ShapePath.SquareCap" => PenLineCap.Square,
                "ShapePath.RoundCap" => PenLineCap.Round,
                _ => PenLineCap.Flat,
            },
        };
        if (layout.Text(id, "strokeStyle") == "ShapePath.DashLine")
        {
            var pattern = item.Preserved.Select(p => p.Trim()).FirstOrDefault(p => p.StartsWith("dashPattern:", StringComparison.Ordinal)) is { } text
                ? StudioShapes.ParseDashPattern(text["dashPattern:".Length..]) : null;
            pen.DashStyle = new DashStyle(pattern ?? [4, 2], 0);
        }
        context.DrawGeometry(null, pen, Geometry(outline.Stroke, false));
    }

    private IBrush? Brush(ItemId id, string prop) =>
        layout.Color(id, prop) is { } c ? new SolidColorBrush(ToColor(c)) : null;

    private void DrawContent(DrawingContext context, Item item, Avalonia.Rect bounds)
    {
        var id = item.Id;
        if (item.TypeName != "Label" && Controls.Draw(context, item, bounds))
            return;
        if (StudioShapes.IsShape(item.TypeName))
        {
            DrawShape(context, item, bounds);
            return;
        }
        switch (item.TypeName)
        {
            case "MultiEffect":
                DrawMultiEffect(context, item, bounds);
                break;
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
            case "Text" or "Label" or "TextEdit":
            {
                var shown = layout.DisplayText(id);
                DrawText(context, id, shown.Text, bounds, Brush(id, "color") ?? Brushes.Black, shown.Spans);
                break;
            }
            case "TextInput":
            {
                var text = layout.Text(id, "text");
                text = layout.Text(id, "echoMode") switch
                {
                    "TextInput.Password" or "TextInput.PasswordEchoOnEdit" => new string('•', text.Length),
                    "TextInput.NoEcho" => "",
                    _ => text,
                };
                DrawText(context, id, text, bounds, Brush(id, "color") ?? Brushes.Black);
                break;
            }
            case "Image":
                DrawImage(context, id, bounds);
                break;
            case "AnimatedImage":
                if (images.Frames(layout.Text(id, "source")) is { Count: > 0 } frames)
                    DrawImage(context, id, bounds, frames[AnimatedFrame(id, frames)].Bitmap);
                break;
            case "BorderImage":
                DrawBorderImage(context, id, bounds);
                break;
        }
    }

    private void DrawText(DrawingContext context, ItemId id, string text, Avalonia.Rect bounds, IBrush brush, IReadOnlyList<TextSpan>? spans = null)
    {
        var formatted = Format(text, layout.Style(id), brush);
        // Rich text and Markdown: bold, italic, underlined, struck and colored ranges.
        foreach (var span in spans ?? [])
        {
            if (span.Start >= text.Length)
                continue;
            var length = Math.Min(span.Length, text.Length - span.Start);
            if (span.Style.Bold is { } bold)
                formatted.SetFontWeight(bold ? FontWeight.Bold : FontWeight.Normal, span.Start, length);
            if (span.Style.Italic is { } italic)
                formatted.SetFontStyle(italic ? FontStyle.Italic : FontStyle.Normal, span.Start, length);
            var decorations = new TextDecorationCollection();
            if (span.Style.Underline == true)
                decorations.AddRange(TextDecorations.Underline);
            if (span.Style.Strike == true)
                decorations.AddRange(TextDecorations.Strikethrough);
            if (decorations.Count > 0)
                formatted.SetTextDecorations(decorations, span.Start, length);
            if (span.Style.Color is { } color)
                formatted.SetForegroundBrush(new SolidColorBrush(ToColor(color)), span.Start, length);
        }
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

    /// <summary>The frame an AnimatedImage shows: while a running design plays it, the one its clock has reached at
    /// its speed; otherwise its <c>currentFrame</c>.</summary>
    private int AnimatedFrame(ItemId id, IReadOnlyList<(Avalonia.Media.Imaging.Bitmap Bitmap, int DelayMs)> frames)
    {
        if (layout.Overrides is IClock { } clock && layout.Bool(id, "playing", true) && !layout.Bool(id, "paused"))
        {
            var total = frames.Sum(f => f.DelayMs);
            var at = total > 0 ? clock.Clock * Math.Max(0, layout.Number(id, "speed", 1)) % total : 0;
            for (var i = 0; i < frames.Count; i++)
            {
                if (at < frames[i].DelayMs)
                    return i;
                at -= frames[i].DelayMs;
            }
            return frames.Count - 1;
        }
        return Math.Clamp((int)layout.Number(id, "currentFrame"), 0, frames.Count - 1);
    }

    /// <summary>A BorderImage: the corners as they are, the edges stretched or tiled along, the middle filled.</summary>
    private void DrawBorderImage(DrawingContext context, ItemId id, Avalonia.Rect bounds)
    {
        if (images.Get(layout.Text(id, "source")) is not { } bitmap || bounds.Width <= 0 || bounds.Height <= 0)
            return;
        var size = bitmap.Size;
        var (l, r) = (Math.Clamp(layout.Number(id, "border.left"), 0, size.Width), Math.Clamp(layout.Number(id, "border.right"), 0, size.Width));
        var (t, b) = (Math.Clamp(layout.Number(id, "border.top"), 0, size.Height), Math.Clamp(layout.Number(id, "border.bottom"), 0, size.Height));
        // Borders wider than the item shrink to fit, as in Qt.
        var sx = l + r > bounds.Width && l + r > 0 ? bounds.Width / (l + r) : 1;
        var sy = t + b > bounds.Height && t + b > 0 ? bounds.Height / (t + b) : 1;
        double[] srcX = [0, l, size.Width - r, size.Width], srcY = [0, t, size.Height - b, size.Height];
        double[] dstX = [0, l * sx, bounds.Width - r * sx, bounds.Width], dstY = [0, t * sy, bounds.Height - b * sy, bounds.Height];
        var tileH = layout.Text(id, "horizontalTileMode");
        var tileV = layout.Text(id, "verticalTileMode");
        for (var row = 0; row < 3; row++)
        {
            for (var col = 0; col < 3; col++)
            {
                var source = new Avalonia.Rect(srcX[col], srcY[row], srcX[col + 1] - srcX[col], srcY[row + 1] - srcY[row]);
                var dest = new Avalonia.Rect(dstX[col], dstY[row], dstX[col + 1] - dstX[col], dstY[row + 1] - dstY[row]);
                if (source.Width <= 0 || source.Height <= 0 || dest.Width <= 0 || dest.Height <= 0)
                    continue;
                // Edges and the middle repeat along their length when asked; corners never do.
                var repeatX = col == 1 && tileH is "BorderImage.Repeat" or "BorderImage.Round";
                var repeatY = row == 1 && tileV is "BorderImage.Repeat" or "BorderImage.Round";
                var stepW = repeatX ? (tileH == "BorderImage.Round" ? dest.Width / Math.Max(1, Math.Round(dest.Width / source.Width)) : source.Width) : dest.Width;
                var stepH = repeatY ? (tileV == "BorderImage.Round" ? dest.Height / Math.Max(1, Math.Round(dest.Height / source.Height)) : source.Height) : dest.Height;
                using (context.PushClip(dest))
                    for (var y = dest.Y; y < dest.Bottom - 0.01; y += stepH)
                        for (var x = dest.X; x < dest.Right - 0.01; x += stepW)
                            context.DrawImage(bitmap, source, new Avalonia.Rect(x, y, stepW, stepH));
            }
        }
    }

    private void DrawImage(DrawingContext context, ItemId id, Avalonia.Rect bounds, Avalonia.Media.Imaging.Bitmap? frame = null)
    {
        if ((frame ?? images.Get(layout.Text(id, "source"))) is not { } bitmap || bounds.Width <= 0 || bounds.Height <= 0)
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

    private readonly HashSet<ItemId> _drawingEffects = [];

    /// <summary>The item a property such as a MultiEffect's <c>source: card</c> names.</summary>
    private ItemId? Named(ItemId id, string prop) =>
        layout.Document.Value(id, prop, layout.State) is PropValue.Binding { Source: var source } && source.Trim() is var name
            ? name == "parent" ? layout.Document[id].Parent : layout.Document.FindByName(name)?.Id
            : null;

    /// <summary>
    /// An approximation of Qt's MultiEffect: the source drawn into the effect's bounds, with a soft shadow of the
    /// source's outline, a blur made of offset copies, and colorization and brightness as tints over the outline.
    /// Contrast, saturation and masks are not drawn.
    /// </summary>
    private void DrawMultiEffect(DrawingContext context, Item item, Avalonia.Rect bounds)
    {
        var id = item.Id;
        if (Named(id, "source") is not { } source || source == id || !_drawingEffects.Add(id))
            return;
        try
        {
            var from = layout.Geometry(source);
            if (from.Width <= 0 || from.Height <= 0)
                return;
            var radius = layout.Document[source].TypeName == "Rectangle"
                ? Math.Min(layout.Number(source, "radius"), Math.Min(bounds.Width, bounds.Height) / 2) : 0;
            var blurMax = Math.Max(0, layout.Number(id, "blurMax", 32));
            if (layout.Bool(id, "shadowEnabled") && layout.Color(id, "shadowColor") is { } shadowColor)
            {
                var spread = Math.Clamp(layout.Number(id, "shadowBlur", 1), 0, 1) * blurMax / 2;
                var scale = layout.Number(id, "shadowScale", 1);
                var shadow = new Avalonia.Rect(
                    bounds.Center.X - bounds.Width * scale / 2 + layout.Number(id, "shadowHorizontalOffset"),
                    bounds.Center.Y - bounds.Height * scale / 2 + layout.Number(id, "shadowVerticalOffset"),
                    bounds.Width * scale, bounds.Height * scale);
                var alpha = Math.Clamp(layout.Number(id, "shadowOpacity", 1), 0, 1) * shadowColor.A;
                // Layers growing outwards, each faint, so the edge fades over the blur.
                const int layers = 8;
                for (var i = layers; i >= 0; i--)
                {
                    var grow = spread * i / layers;
                    var layer = shadow.Inflate(grow - spread / 2);
                    if (layer.Width <= 0 || layer.Height <= 0)
                        continue;
                    var brush = new SolidColorBrush(ToColor(shadowColor with { A = (float)(alpha / (layers + 1) * (spread > 0 ? 1.6 : layers + 1)) }));
                    context.DrawRectangle(brush, null, layer, radius + grow, radius + grow);
                    if (spread <= 0)
                        break;
                }
            }
            var toBounds = Matrix.CreateTranslation(-from.X, -from.Y) * Matrix.CreateScale(bounds.Width / from.Width, bounds.Height / from.Height);
            var blur = layout.Bool(id, "blurEnabled") ? Math.Clamp(layout.Number(id, "blur"), 0, 1) * blurMax / 4 : 0;
            if (blur >= 0.5)
            {
                (double X, double Y)[] offsets = [(0, 0), (-1, 0), (1, 0), (0, -1), (0, 1), (-0.7, -0.7), (0.7, 0.7), (-0.7, 0.7), (0.7, -0.7)];
                using var faint = context.PushOpacity(1.0 / 3);
                foreach (var (dx, dy) in offsets)
                {
                    using var _ = context.PushTransform(toBounds * Matrix.CreateTranslation(dx * blur, dy * blur));
                    DrawItem(context, source, asSource: true);
                }
            }
            else
            {
                using var _ = context.PushTransform(toBounds);
                DrawItem(context, source, asSource: true);
            }
            var colorization = Math.Clamp(layout.Number(id, "colorization"), 0, 1);
            if (colorization > 0 && layout.Color(id, "colorizationColor") is { } tint)
                context.DrawRectangle(new SolidColorBrush(ToColor(tint with { A = (float)(tint.A * colorization) })), null, bounds, radius, radius);
            var brightness = Math.Clamp(layout.Number(id, "brightness"), -1, 1);
            if (brightness != 0)
                context.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(Math.Abs(brightness) * 160), brightness > 0 ? (byte)255 : (byte)0,
                    brightness > 0 ? (byte)255 : (byte)0, brightness > 0 ? (byte)255 : (byte)0)), null, bounds, radius, radius);
        }
        finally
        {
            _drawingEffects.Remove(id);
        }
    }

    /// <summary>A Rectangle's <c>gradient: Gradient { GradientStop {...} }</c>, which the editor keeps as text.</summary>
    private IBrush? Gradient(Item item)
    {
        if (GradientSpec.Of(item) is not { } gradient)
            return null;
        var stops = new GradientStops();
        foreach (var stop in gradient.Stops)
            stops.Add(new GradientStop(ToColor(stop.Color), stop.Position));
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = gradient.Horizontal ? new RelativePoint(1, 0, RelativeUnit.Relative) : new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = stops,
        };
    }
}
