using Avalonia;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DesignStudio.Player;
using DesignStudio.Scene;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Studio.Tests;

public class MultiEffectRenderTests
{
    private static string Example => Path.Combine(AppContext.BaseDirectory, "examples", "effects", "effects.qml");

    /// <summary>The pixel at (x, y) as (r, g, b).</summary>
    private static (int R, int G, int B) Pixel(WriteableBitmap bitmap, int x, int y)
    {
        using var buffer = bitmap.Lock();
        var bytes = new byte[4];
        Marshal.Copy(buffer.Address + y * buffer.RowBytes + x * 4, bytes, 0, 4);
        return buffer.Format == Avalonia.Platform.PixelFormat.Bgra8888 ? (bytes[2], bytes[1], bytes[0]) : (bytes[0], bytes[1], bytes[2]);
    }

    [AvaloniaFact]
    public void EffectsDrawTheirHiddenSourceWithShadowBlurAndColor()
    {
        var text = File.ReadAllText(Example);
        var doc = QmlReader.Load(text);
        Assert.Equal(text, QmlWriter.Write(doc));
        Assert.DoesNotContain(Diagnostics.Check(doc), d => d.Severity == Severity.Error);
        var view = new SceneView { Document = doc, BaseDirectory = Path.GetDirectoryName(Example), Zoom = 1 };
        var window = new Window { Content = view, Width = 700, Height = 420 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame()!;
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "canvas-effects.png"));
#pragma warning restore CS0618

        var layout = view.Layout!;
        var origin = view.TranslatePoint(new Avalonia.Point(0, 0), window)!.Value;
        (int R, int G, int B) At(string name, double fx, double fy, double dx = 0, double dy = 0)
        {
            var r = layout.SceneRect(doc.FindByName(name)!.Id);
            var p = new Avalonia.Point(r.X + r.Width * fx + dx, r.Y + r.Height * fy + dy) * view.Zoom + origin;
            return Pixel(frame, (int)p.X, (int)p.Y);
        }
        // The hidden card draws white through its effect, with a darker shadow below it.
        Assert.Equal((255, 255, 255), At("card", 0.8, 0.8));
        var below = At("card", 0.5, 1, dy: 4);
        Assert.True(below.R < 225, $"shadow {below}");
        // The badge's blue shows; the tile is tinted towards red.
        var badge = At("badge", 0.15, 0.5);
        Assert.True(badge.B > badge.R + 60, $"badge {badge}");
        var tile = At("tile", 0.1, 0.9);
        Assert.True(tile.R > tile.G, $"tile {tile}");
    }
}
