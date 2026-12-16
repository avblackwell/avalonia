using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DesignStudio.Player;
using DesignStudio.Scene;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Studio.Tests;

public class MediaTests
{
    private static string Example => Path.Combine(AppContext.BaseDirectory, "examples", "media", "media.qml");

    [Fact]
    public void GifFramesAreDecoded()
    {
        var frames = GifDecoder.Decode(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "examples", "media", "spinner.gif")))!;
        Assert.Equal(8, frames.Count);
        Assert.All(frames, f => Assert.Equal((64, 64, 80), (f.Width, f.Height, f.DelayMs)));
        // Transparent corners, and a lit dot that moves from frame to frame.
        Assert.Equal(0, frames[0].Rgba[3]);
        static byte Alpha(GifFrame f, int x, int y) => f.Rgba[(y * f.Width + x) * 4 + 3];
        static (byte, byte, byte, byte) Pixel(GifFrame f, int x, int y) => (f.Rgba[(y * f.Width + x) * 4], f.Rgba[(y * f.Width + x) * 4 + 1], f.Rgba[(y * f.Width + x) * 4 + 2], Alpha(f, x, y));
        Assert.Equal(((byte)79, (byte)70, (byte)229, (byte)255), Pixel(frames[0], 54, 32));
        Assert.Equal(((byte)205, (byte)210, (byte)251, (byte)255), Pixel(frames[1], 54, 32));
        Assert.All(frames, f => Assert.Equal(0, Alpha(f, 0, 0)));
        Assert.Null(GifDecoder.Decode([1, 2, 3]));
    }

    [AvaloniaFact]
    public void TheMediaExampleDrawsAndItsPathViewTurns()
    {
        var doc = QmlReader.Load(File.ReadAllText(Example));
        Assert.Equal(File.ReadAllText(Example), QmlWriter.Write(doc));
        Assert.DoesNotContain(Diagnostics.Check(doc), d => d.Severity == Severity.Error);
        var view = new SceneView { Document = doc, BaseDirectory = Path.GetDirectoryName(Example) };
        var window = new Window { Content = view, Width = 520, Height = 400 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var carousel = doc.FindByName("carousel")!.Id;
        var path = ViewPath.Of(doc[carousel])!;
        Assert.Equal(2, path.Segments.Count);
        Assert.True(path.Closed);
        var cells = view.Layout!.ViewCells(carousel);
        Assert.Equal(6, cells.Count);
        // The current item sits at the path's start.
        Assert.Equal(new Rect(176, 146, 48, 48), cells[0].Cell);

        view.Session = view.StartSession(doc);
        var session = view.Session!;
        var next = session.Layout.SceneRect(doc.FindByName("next")!.Id);
        session.Click(next.X + 5, next.Y + 5);
        Assert.Empty(session.Runtime.Output);
        Assert.Equal(1.0, session.Layout.Number(carousel, "currentIndex"));
        Assert.Equal(new Rect(176, 146, 48, 48), session.Layout.ViewCells(carousel)[1].Cell);
        var previous = session.Layout.SceneRect(doc.FindByName("previous")!.Id);
        session.Click(previous.X + 5, previous.Y + 5);
        session.Click(previous.X + 5, previous.Y + 5);
        Assert.Equal(5.0, session.Layout.Number(carousel, "currentIndex"));
        // The GIF plays on the design's clock.
        Assert.True(session.NeedsClock);
        session.Advance(100);
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "play-media.png"));
#pragma warning restore CS0618
        window.Close();
    }
}
