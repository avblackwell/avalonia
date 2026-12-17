using Avalonia;
using Avalonia.Media;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Projects;

namespace DesignStudio.Player;

/// <summary>Colours and sizes that set one Qt Quick Controls style apart.</summary>
/// <param name="ButtonRadius">Corner radius of buttons; null for fully round ends.</param>
/// <param name="FilledChecks">Check boxes and radio buttons filled with the accent when on, rather than marked.</param>
/// <param name="BarHandle">A slider handle drawn as an upright bar rather than a round knob.</param>
public sealed record ControlPalette(
    Rgba Button, Rgba ButtonText, Rgba? ButtonBorder, double? ButtonRadius, Rgba Accent, bool FilledChecks,
    Rgba Track, double Groove, Rgba Handle, Rgba? HandleBorder, double HandleSize, bool BarHandle,
    Rgba Field, Rgba FieldBorder, double FieldBorderWidth, double Radius, double BoxSize, Rgba BoxBorder,
    Rgba Text, Rgba Placeholder, Rgba Toolbar, Rgba ToolbarText, Rgba Frame, Rgba Pane)
{
    private static Rgba C(uint hex) => Rgba.Rgb(hex);

    internal static Rgba Fade(Rgba c, double alpha) => c with { A = (float)alpha };

    public static ControlPalette For(ControlStyle style) => style switch
    {
        ControlStyle.Fusion => new(C(0xf0f0f0), C(0x000000), C(0xb5b5b5), 2, C(0x308cc6), false,
            C(0xe1e1e1), 4, C(0xf0f0f0), C(0x9a9a9a), 16, false,
            C(0xffffff), C(0xb5b5b5), 1, 2, 14, C(0x9a9a9a),
            C(0x000000), C(0x9a9a9a), C(0xf0f0f0), C(0x000000), C(0xc0c0c0), C(0xefefef)),
        ControlStyle.Material => new(C(0xd6d7d7), C(0x1c1b1f), null, null, C(0xe91e63), true,
            Fade(C(0xe91e63), 0.3), 4, C(0xe91e63), null, 14, false,
            C(0xffffff), C(0x79747e), 1, 4, 18, C(0x49454f),
            C(0x1c1b1f), C(0x938f96), C(0x3f51b5), C(0xffffff), C(0xcac4d0), C(0xffffff)),
        ControlStyle.Universal => new(C(0xcccccc), C(0x000000), null, 0, C(0x3e65ff), true,
            C(0x999999), 2, C(0x3e65ff), null, 8, true,
            C(0xffffff), C(0x666666), 2, 0, 20, C(0x333333),
            C(0x000000), C(0x666666), C(0xe6e6e6), C(0x000000), C(0x999999), C(0xffffff)),
        ControlStyle.Imagine => new(C(0xaab2bd), C(0xffffff), null, 3, C(0x4fc1e9), true,
            C(0xe6e9ed), 8, C(0xffffff), C(0xe6e9ed), 30, false,
            C(0xffffff), C(0xaab2bd), 1, 3, 20, C(0xaab2bd),
            C(0x434a54), C(0xaab2bd), C(0x4fc1e9), C(0xffffff), C(0xe6e9ed), C(0xffffff)),
        _ => new(C(0xe0e0e0), C(0x26282a), null, 0, C(0x353637), false,
            C(0xe0e0e0), 4, C(0xf6f6f6), C(0xbdbebf), 28, false,
            C(0xffffff), C(0xbdbebf), 1, 0, 28, C(0x353637),
            C(0x26282a), C(0x99a0a6), C(0xe0e0e0), C(0x26282a), C(0xbdbebf), C(0xffffff)),
    };
}

/// <summary>
/// Draws Qt Quick Controls as Qt shows them in one of the built-in styles (Basic, Fusion, Material, Universal,
/// Imagine): buttons, check boxes, radio buttons, switches, delegates, sliders, dial, spin box, combo box, tumbler,
/// progress and busy indicators, page indicator, tab and tool bars, text fields and areas, and the containers' frames.
/// </summary>
public sealed class ControlPainter(SceneLayout layout, ControlStyle style)
{
    private readonly ControlPalette _p = ControlPalette.For(style);
    private static readonly Rgba White = Rgba.Rgb(0xffffff);

    public static bool IsControl(string type) => type is "Button" or "DelayButton" or "RoundButton" or "ToolButton"
        or "TabButton" or "CheckBox" or "RadioButton" or "Switch" or "ItemDelegate" or "MenuItem" or "CheckDelegate"
        or "RadioDelegate" or "SwitchDelegate" or "SwipeDelegate" or "TextField" or "TextArea" or "Slider"
        or "RangeSlider" or "Dial" or "ProgressBar" or "BusyIndicator" or "PageIndicator" or "SpinBox" or "ComboBox"
        or "Tumbler" or "TabBar" or "ToolBar" or "ToolSeparator" or "Frame" or "GroupBox" or "Pane" or "Page"
        or "Popup" or "Dialog" or "Menu" or "Drawer" or "ToolTip" or "MenuSeparator";

    private static Rgba Fade(Rgba c, double alpha) => ControlPalette.Fade(c, alpha);

    private static IBrush B(Rgba c) => new SolidColorBrush(Painter.ToColor(c));
    private static Pen P(Rgba c, double width) => new(B(c), width);

    /// <summary>Draws the control <paramref name="item"/> in <paramref name="bounds"/> (its own coordinates).
    /// Returns false for a type that is not a control.</summary>
    public bool Draw(DrawingContext context, Item item, Avalonia.Rect bounds)
    {
        var type = item.TypeName;
        if (!IsControl(type))
            return false;
        var id = item.Id;
        var p = _p;
        var (w, h) = (bounds.Width, bounds.Height);
        var enabled = layout.Bool(id, "enabled", true);
        Rgba Fg(Rgba c) => enabled ? c : Fade(c, 0.4);
        string Text(string prop) => layout.Text(id, prop);
        bool Flag(string prop) => layout.Bool(id, prop);
        const double pad = ControlMetrics.Padding;

        switch (type)
        {
            case "Button" or "DelayButton" or "RoundButton":
            {
                var on = Flag("checked") || Flag("highlighted");
                var radius = type == "RoundButton" ? Math.Min(w, h) / 2 : p.ButtonRadius ?? h / 2;
                if (!Flag("flat") || on)
                    ButtonBox(context, new Avalonia.Rect(0, 0, w, h), on ? p.Accent : p.Button, radius);
                Label(context, Text("text"), new Avalonia.Rect(pad, 0, w - 2 * pad, h), Fg(on ? White : p.ButtonText), TextAlignment.Center);
                break;
            }
            case "ToolButton":
            {
                var onBar = item.Parent is { } parent && layout.Document[parent].TypeName == "ToolBar";
                if (Flag("checked"))
                    ButtonBox(context, new Avalonia.Rect(0, 0, w, h), p.Button, p.ButtonRadius ?? h / 2);
                Label(context, Text("text"), new Avalonia.Rect(pad, 0, w - 2 * pad, h), Fg(onBar ? p.ToolbarText : p.Text), TextAlignment.Center);
                break;
            }
            case "TabButton":
            {
                // A tab is current when its bar's currentIndex points at it.
                var current = item.Parent is { } parent && layout.Document[parent] is { TypeName: "TabBar" } bar
                    ? bar.Children.IndexOf(id) == (int)layout.Number(parent, "currentIndex")
                    : Flag("checked");
                var (bg, fg) = style switch
                {
                    ControlStyle.Basic => current ? (p.Pane, p.Text) : (p.Accent, White),
                    ControlStyle.Material or ControlStyle.Universal => (p.Pane, current ? p.Accent : Fade(p.Text, 0.6)),
                    _ => current ? (p.Accent, White) : (p.Button, p.ButtonText),
                };
                context.DrawRectangle(B(bg), null, new Avalonia.Rect(0, 0, w, h));
                if (current && style == ControlStyle.Material)
                    context.DrawRectangle(B(p.Accent), null, new Avalonia.Rect(0, h - 2, w, 2));
                Label(context, Text("text"), new Avalonia.Rect(pad, 0, w - 2 * pad, h), Fg(fg), TextAlignment.Center);
                break;
            }
            case "CheckBox" or "RadioButton" or "Switch":
            {
                var on = Flag("checked");
                var size = type == "Switch" ? ControlMetrics.SwitchWidth : p.BoxSize;
                var y = (h - p.BoxSize) / 2;
                if (type == "CheckBox")
                    CheckBox(context, pad, y, on);
                else if (type == "RadioButton")
                    Radio(context, pad, y, on);
                else
                    Switch(context, pad, 0, h, on);
                var x = pad + size + ControlMetrics.Spacing;
                Label(context, Text("text"), new Avalonia.Rect(x, 0, Math.Max(0, w - x - pad), h), Fg(p.Text), TextAlignment.Left);
                break;
            }
            case "ItemDelegate" or "MenuItem" or "SwipeDelegate" or "CheckDelegate" or "RadioDelegate" or "SwitchDelegate":
            {
                var on = Flag("checked");
                if (Flag("highlighted") || (type == "MenuItem" && Flag("hovered")))
                    context.DrawRectangle(B(p.Button), null, new Avalonia.Rect(0, 0, w, h));
                var indicator = type switch
                {
                    "CheckDelegate" or "RadioDelegate" => p.BoxSize,
                    "SwitchDelegate" => ControlMetrics.SwitchWidth,
                    _ => 0,
                };
                var right = w - 12 - indicator;
                var y = (h - p.BoxSize) / 2;
                if (type == "CheckDelegate")
                    CheckBox(context, right, y, on);
                else if (type == "RadioDelegate")
                    Radio(context, right, y, on);
                else if (type == "SwitchDelegate")
                    Switch(context, right, 0, h, on);
                Label(context, Text("text"), new Avalonia.Rect(12, 0, Math.Max(0, right - 24), h), Fg(p.Text), TextAlignment.Left);
                break;
            }
            case "TextField" or "TextArea":
            {
                var field = type == "TextField";
                if (field || style != ControlStyle.Basic)
                    FieldBox(context, new Avalonia.Rect(0, 0, w, h));
                var value = Text("text");
                var (shown, color) = value.Length == 0 ? (Text("placeholderText"), p.Placeholder) : (value, p.Text);
                var line = field ? h : Math.Min(24, h);
                Label(context, shown, new Avalonia.Rect(10, 0, w - 20, line), Fg(color), TextAlignment.Left);
                break;
            }
            case "Slider":
            {
                var t = Fraction(id, "value", 0);
                Slider(context, w, h, Vertical(id), 0, t, [t]);
                break;
            }
            case "RangeSlider":
            {
                var a = Fraction(id, "first.value", 0);
                var b = Fraction(id, "second.value", 1);
                Slider(context, w, h, Vertical(id), a, b, [a, b]);
                break;
            }
            case "ProgressBar":
            {
                var g = style == ControlStyle.Fusion ? Math.Min(h, 24) : Math.Min(Math.Max(p.Groove, 6), h);
                var y = (h - g) / 2;
                var t = Flag("indeterminate") ? 0.3 : Fraction(id, "value", 0);
                context.DrawRectangle(B(p.Track), null, new Avalonia.Rect(0, y, w, g), p.Radius, p.Radius);
                context.DrawRectangle(B(p.Accent), null, new Avalonia.Rect(0, y, w * t, g), p.Radius, p.Radius);
                break;
            }
            case "Dial":
            {
                var r = Math.Min(w, h) / 2 - 2;
                var center = new Point(w / 2, h / 2);
                context.DrawEllipse(B(style == ControlStyle.Fusion ? p.Button : p.Pane), P(p.Frame, 1), center, r, r);
                // Qt dials turn from -140° to 140° around 12 o'clock.
                var t = Fraction(id, "value", 0);
                var angle = -140 + 280 * t;
                if (t > 0 && style is ControlStyle.Basic or ControlStyle.Imagine)
                {
                    var inner = r - 6;
                    var arc = new StreamGeometry();
                    using (var g = arc.Open())
                    {
                        g.BeginFigure(OnCircle(center, inner, -140), isFilled: false);
                        g.ArcTo(OnCircle(center, inner, angle), new Size(inner, inner), 0, isLargeArc: angle + 140 > 180, SweepDirection.Clockwise);
                        g.EndFigure(false);
                    }
                    context.DrawGeometry(null, new Pen(B(style == ControlStyle.Basic ? p.Accent : p.BoxBorder), 6, lineCap: PenLineCap.Round), arc);
                }
                var dot = OnCircle(center, r * 0.75, angle);
                var dr = Math.Clamp(r * 0.07, 3, 8);
                context.DrawEllipse(B(p.Accent), null, dot, dr, dr);
                break;
            }
            case "BusyIndicator":
            {
                if (!layout.Bool(id, "running", true))
                    break;
                var r = Math.Min(w, h) / 2 - 6;
                for (var i = 0; i < 8; i++)
                {
                    var at = OnCircle(new Point(w / 2, h / 2), r, i * 45);
                    var dr = Math.Max(r / 6, 2);
                    context.DrawEllipse(B(Fade(p.Accent, 0.25 + 0.75 * (i / 7.0))), null, at, dr, dr);
                }
                break;
            }
            case "PageIndicator":
            {
                var count = (int)Math.Max(0, layout.Number(id, "count"));
                var current = (int)layout.Number(id, "currentIndex");
                const double d = 8, gap = 6;
                var total = count * d + Math.Max(0, count - 1) * gap;
                var x0 = (w - total) / 2;
                for (var i = 0; i < count; i++)
                    context.DrawEllipse(B(i == current ? p.Text : Fade(p.Text, 0.35)), null,
                        new Point(x0 + d / 2 + i * (d + gap), h / 2), d / 2, d / 2);
                break;
            }
            case "SpinBox":
            {
                var b = Math.Min(h, w / 3);
                FieldBox(context, new Avalonia.Rect(0, 0, w, h));
                foreach (var (x, glyph) in new[] { (0.0, "−"), (w - b, "+") })
                {
                    if (style is not (ControlStyle.Material or ControlStyle.Universal))
                        ButtonBox(context, new Avalonia.Rect(x, 0, b, h), p.Button, p.ButtonRadius ?? h / 2);
                    Label(context, glyph, new Avalonia.Rect(x, 0, b, h), Fg(p.ButtonText), TextAlignment.Center, 20);
                }
                Label(context, PropValue.FormatNumber(layout.Number(id, "value")), new Avalonia.Rect(b, 0, w - 2 * b, h), Fg(p.Text), TextAlignment.Center);
                break;
            }
            case "ComboBox":
            {
                var entries = Entries(id);
                var index = (int)layout.Number(id, "currentIndex");
                var shown = Text("displayText") is { Length: > 0 } display ? display
                    : index >= 0 && index < entries.Count ? entries[index] : "";
                var outlined = style is ControlStyle.Material or ControlStyle.Universal;
                if (outlined)
                    FieldBox(context, new Avalonia.Rect(0, 0, w, h));
                else
                    ButtonBox(context, new Avalonia.Rect(0, 0, w, h), p.Button, p.ButtonRadius ?? h / 2);
                var fg = outlined ? p.Text : p.ButtonText;
                Label(context, shown, new Avalonia.Rect(12, 0, w - 40, h), Fg(fg), TextAlignment.Left);
                var (ax, ay) = (w - 20, h / 2);
                Lines(context, [new Point(ax - 5, ay - 2.5), new Point(ax, ay + 2.5), new Point(ax + 5, ay - 2.5)], fg, 1.5);
                break;
            }
            case "Tumbler":
            {
                var entries = Entries(id);
                if (entries.Count == 0)
                    break;
                var shown = (int)Math.Max(1, layout.Number(id, "visibleItemCount", 5));
                var current = (int)Math.Max(0, layout.Number(id, "currentIndex"));
                var row = h / shown;
                var half = shown / 2;
                for (var k = 0; k < shown; k++)
                {
                    var offset = k - half;
                    var index = ((current + offset) % entries.Count + entries.Count) % entries.Count;
                    var fade = 1 - Math.Abs(offset) / (half + 1.0);
                    Label(context, entries[index], new Avalonia.Rect(0, k * row, w, row), Fade(p.Text, Math.Max(fade, 0.2)), TextAlignment.Center);
                }
                break;
            }
            case "TabBar":
                context.DrawRectangle(B(p.Pane), null, new Avalonia.Rect(0, 0, w, h));
                break;
            case "ToolBar":
                context.DrawRectangle(B(p.Toolbar), null, new Avalonia.Rect(0, 0, w, h));
                break;
            case "ToolSeparator":
                context.DrawRectangle(B(p.Frame), null, new Avalonia.Rect(w / 2 - 0.5, 6, 1, Math.Max(0, h - 12)));
                break;
            case "Frame":
                context.DrawRectangle(null, P(p.Frame, 1), new Avalonia.Rect(0.5, 0.5, Math.Max(0, w - 1), Math.Max(0, h - 1)), p.Radius, p.Radius);
                break;
            case "GroupBox":
            {
                var title = Text("title");
                var top = title.Length == 0 ? 0 : 24;
                context.DrawRectangle(null, P(p.Frame, 1), new Avalonia.Rect(0.5, top + 0.5, Math.Max(0, w - 1), Math.Max(0, h - top - 1)), p.Radius, p.Radius);
                if (title.Length > 0)
                    Label(context, title, new Avalonia.Rect(6, 0, w - 12, 22), Fg(p.Text), TextAlignment.Left);
                break;
            }
            case "Pane" or "Page":
                context.DrawRectangle(B(p.Pane), null, new Avalonia.Rect(0, 0, w, h));
                break;
            case "Popup" or "Menu" or "Drawer":
                context.DrawRectangle(B(p.Pane), P(p.Frame, 1), new Avalonia.Rect(0.5, 0.5, Math.Max(0, w - 1), Math.Max(0, h - 1)), p.Radius, p.Radius);
                break;
            case "Dialog":
            {
                context.DrawRectangle(B(p.Pane), P(p.Frame, 1), new Avalonia.Rect(0.5, 0.5, Math.Max(0, w - 1), Math.Max(0, h - 1)), p.Radius, p.Radius);
                var title = Text("title");
                if (title.Length > 0)
                    Label(context, title, new Avalonia.Rect(Popups.Padding, 0, Math.Max(0, w - 2 * Popups.Padding), Popups.HeaderHeight), p.Text, TextAlignment.Left, 16);
                foreach (var (button, r) in Popups.ButtonRects(layout, id, w, h))
                {
                    var box = new Avalonia.Rect(r.X, r.Y, r.Width, r.Height);
                    ButtonBox(context, box, p.Button, p.ButtonRadius ?? r.Height / 2);
                    Label(context, Popups.Label(button), box, p.ButtonText, TextAlignment.Center);
                }
                break;
            }
            case "ToolTip":
                context.DrawRectangle(B(Fade(p.Text, 0.9)), null, new Avalonia.Rect(0, 0, w, h), 2, 2);
                Label(context, Text("text"), new Avalonia.Rect(6, 0, Math.Max(0, w - 12), h), White, TextAlignment.Left, 13);
                break;
            case "MenuSeparator":
                context.DrawRectangle(B(p.Frame), null, new Avalonia.Rect(pad, h / 2 - 0.5, Math.Max(0, w - 2 * pad), 1));
                break;
        }
        return true;
    }

    private static Point OnCircle(Point center, double r, double degreesFromTop)
    {
        var a = (degreesFromTop - 90) * Math.PI / 180;
        return new Point(center.X + r * Math.Cos(a), center.Y + r * Math.Sin(a));
    }

    private bool Vertical(ItemId id) => layout.Text(id, "orientation").EndsWith("Vertical", StringComparison.Ordinal);

    private double Fraction(ItemId id, string prop, double fallback)
    {
        var from = layout.Number(id, "from");
        var to = layout.Number(id, "to", 1);
        var v = layout.Get(id, prop) is double d ? d : fallback;
        return Math.Abs(to - from) < double.Epsilon ? 0 : Math.Clamp((v - from) / (to - from), 0, 1);
    }

    /// <summary>The entries of a <c>model</c>: an array's items, or 0..n-1 for a number.</summary>
    private List<string> Entries(ItemId id) => layout.Get(id, "model") switch
    {
        IEnumerable<object?> items when layout.Get(id, "model") is not string => items.Select(v => v switch
        {
            double d => PropValue.FormatNumber(d),
            _ => v?.ToString() ?? "",
        }).ToList(),
        double n => Count(n),
        string s when double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) => Count(n),
        _ => [],
    };

    private static List<string> Count(double n) =>
        Enumerable.Range(0, (int)Math.Clamp(n, 0, 10_000)).Select(i => i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();

    private void Label(DrawingContext context, string text, Avalonia.Rect box, Rgba color, TextAlignment align, double size = 14)
    {
        if (text.Length == 0 || box.Width <= 0 || box.Height <= 0)
            return;
        var formatted = Painter.Format(text, new TextStyle("", size, false, false), B(color));
        formatted.MaxTextWidth = box.Width;
        formatted.MaxLineCount = 1;
        formatted.Trimming = TextTrimming.CharacterEllipsis;
        formatted.TextAlignment = align;
        using var _ = context.PushClip(box);
        context.DrawText(formatted, new Point(box.X, box.Y + (box.Height - formatted.Height) / 2));
    }

    private static void Lines(DrawingContext context, Point[] points, Rgba color, double width)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(points[0], isFilled: false);
            foreach (var point in points.Skip(1))
                g.LineTo(point);
            g.EndFigure(false);
        }
        context.DrawGeometry(null, new Pen(B(color), width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), geometry);
    }

    private void ButtonBox(DrawingContext context, Avalonia.Rect box, Rgba fill, double radius)
    {
        var pen = _p.ButtonBorder is { } border ? P(border, 1) : null;
        context.DrawRectangle(B(fill), pen, pen is null ? box : box.Deflate(0.5), radius, radius);
    }

    private void FieldBox(DrawingContext context, Avalonia.Rect box) =>
        context.DrawRectangle(B(_p.Field), P(_p.FieldBorder, _p.FieldBorderWidth), box.Deflate(_p.FieldBorderWidth / 2), _p.Radius, _p.Radius);

    private void CheckBox(DrawingContext context, double x, double y, bool on)
    {
        var p = _p;
        var s = p.BoxSize;
        var filled = on && p.FilledChecks;
        var r = Math.Min(p.Radius, 3);
        context.DrawRectangle(B(filled ? p.Accent : p.Field), filled ? null : P(p.BoxBorder, 1),
            new Avalonia.Rect(x, y, s, s).Deflate(filled ? 0 : 0.5), r, r);
        if (on)
            Lines(context, [new Point(x + s * 0.22, y + s * 0.52), new Point(x + s * 0.42, y + s * 0.72), new Point(x + s * 0.78, y + s * 0.3)],
                filled ? White : p.Accent, Math.Max(s / 9, 1.5));
    }

    private void Radio(DrawingContext context, double x, double y, bool on)
    {
        var p = _p;
        var r = p.BoxSize / 2;
        var center = new Point(x + r, y + r);
        var ring = on && p.FilledChecks ? p.Accent : p.BoxBorder;
        var width = p.FilledChecks && on ? 2 : 1;
        context.DrawEllipse(B(p.Field), P(ring, width), center, r - width / 2.0, r - width / 2.0);
        if (on)
            context.DrawEllipse(B(p.Accent), null, center, r * 0.5, r * 0.5);
    }

    private void Switch(DrawingContext context, double x, double y, double h, bool on)
    {
        var p = _p;
        var w = ControlMetrics.SwitchWidth;
        var trackH = Math.Max(p.BoxSize * 0.6, 14);
        var cy = y + h / 2;
        var knob = Math.Max(p.BoxSize, trackH + 4) / 2;
        context.DrawRectangle(B(on ? p.Accent : p.Track), null, new Avalonia.Rect(x, cy - trackH / 2, w, trackH), trackH / 2, trackH / 2);
        var kx = on ? x + w - knob : x + knob;
        context.DrawEllipse(B(White), P(p.HandleBorder ?? p.BoxBorder, 1), new Point(kx, cy), knob - 0.5, knob - 0.5);
    }

    /// <summary>A slider's groove, filled between <paramref name="lo"/> and <paramref name="hi"/> (fractions), with
    /// knobs at <paramref name="knobs"/>.</summary>
    private void Slider(DrawingContext context, double w, double h, bool vertical, double lo, double hi, double[] knobs)
    {
        var p = _p;
        var hs = p.HandleSize;
        var length = (vertical ? h : w) - hs;
        double Along(double t) => hs / 2 + length * (vertical ? 1 - t : t);
        var g = p.Groove;
        void Groove(double from, double to, Rgba color)
        {
            var (a, b) = (Math.Min(Along(from), Along(to)), Math.Max(Along(from), Along(to)));
            var box = vertical ? new Avalonia.Rect(w / 2 - g / 2, a, g, b - a) : new Avalonia.Rect(a, h / 2 - g / 2, b - a, g);
            context.DrawRectangle(B(color), null, box, g / 2, g / 2);
        }
        Groove(0, 1, p.Track);
        Groove(lo, hi, p.Accent);
        foreach (var t in knobs)
        {
            var c = Along(t);
            var center = vertical ? new Point(w / 2, c) : new Point(c, h / 2);
            var pen = p.HandleBorder is { } border ? P(border, 1) : null;
            if (p.BarHandle)
            {
                var (kw, kh) = vertical ? (24.0, 8.0) : (8.0, 24.0);
                context.DrawRectangle(B(p.Handle), pen, new Avalonia.Rect(center.X - kw / 2, center.Y - kh / 2, kw, kh), 4, 4);
            }
            else
                context.DrawEllipse(B(p.Handle), pen, center, hs / 2, hs / 2);
        }
    }
}
