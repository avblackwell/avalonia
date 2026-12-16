using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using DesignStudio.Player;
using DesignStudio.Scene;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Studio.Tests;

public class RichTextRenderTests
{
    private static string Example => Path.Combine(AppContext.BaseDirectory, "examples", "text", "richtext.qml");

    private static IEnumerable<(int R, int G, int B)> Pixels(WriteableBitmap bitmap, PixelRect area)
    {
        using var buffer = bitmap.Lock();
        var row = new byte[area.Width * 4];
        for (var y = area.Y; y < area.Bottom; y++)
        {
            Marshal.Copy(buffer.Address + y * buffer.RowBytes + area.X * 4, row, 0, row.Length);
            for (var x = 0; x < area.Width; x++)
                yield return buffer.Format == Avalonia.Platform.PixelFormat.Bgra8888
                    ? (row[x * 4 + 2], row[x * 4 + 1], row[x * 4]) : (row[x * 4], row[x * 4 + 1], row[x * 4 + 2]);
        }
    }

    [AvaloniaFact]
    public void RichTextAndMarkdownDrawStyledAndMeasureWithoutTags()
    {
        var text = File.ReadAllText(Example);
        var doc = QmlReader.Load(text);
        Assert.Equal(text, QmlWriter.Write(doc));
        var view = new SceneView { Document = doc, Zoom = 1 };
        var window = new Window { Content = view, Width = 520, Height = 280 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame()!;
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "canvas-richtext.png"));
#pragma warning restore CS0618
        var layout = view.Layout!;
        Scene.Rect Box(string name) => layout.SceneRect(doc.FindByName(name)!.Id);
        PixelRect Area(Scene.Rect r) => new((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);

        Assert.Equal("Hello bold, italic, underlined and red text", layout.DisplayText(doc.FindByName("html")!.Id).Text);
        Assert.Equal("<b>Shown as typed</b>", layout.DisplayText(doc.FindByName("plain")!.Id).Text);
        // Tags are not measured: the styled line is narrower than its source.
        var raw = new AvaloniaMetrics(new ImageCache()).MeasureText(layout.Text(doc.FindByName("html")!.Id, "text"), layout.Style(doc.FindByName("html")!.Id), null);
        Assert.True(Box("html").Width < raw.X - 100);
        // The red word and the green price are drawn in their colors.
        Assert.Contains(Pixels(frame, Area(Box("html"))), p => p.R > 180 && p.G < 100 && p.B < 100);
        Assert.Contains(Pixels(frame, Area(Box("styled"))), p => p.G > 120 && p.R < 100 && p.B < 140);
        Assert.Equal("Release notes\nNow with Markdown, emphasis and strikes.", layout.DisplayText(doc.FindByName("markdown")!.Id).Text);
    }
}
