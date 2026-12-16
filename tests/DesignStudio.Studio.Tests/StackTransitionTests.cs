using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using DesignStudio.Player;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Studio.Tests;

public class StackTransitionTests
{
    private static (int R, int G, int B) Pixel(WriteableBitmap bitmap, int x, int y)
    {
        using var buffer = bitmap.Lock();
        var bytes = new byte[4];
        Marshal.Copy(buffer.Address + y * buffer.RowBytes + x * 4, bytes, 0, 4);
        return buffer.Format == Avalonia.Platform.PixelFormat.Bgra8888 ? (bytes[2], bytes[1], bytes[0]) : (bytes[0], bytes[1], bytes[2]);
    }

    [AvaloniaFact]
    public void AStackViewSlidesBetweenPages()
    {
        var doc = QmlReader.Load("""
            import QtQuick
            import QtQuick.Controls
            Item {
                width: 400; height: 300
                Component { id: home; Rectangle { color: "#ff0000"; MouseArea { anchors.fill: parent; onClicked: stack.push(details) } } }
                Component { id: details; Rectangle { color: "#0000ff"; MouseArea { anchors.fill: parent; onClicked: stack.pop() } } }
                StackView { id: stack; width: 400; height: 300; initialItem: home }
            }
            """);
        var view = new SceneView { Document = doc, Zoom = 1 };
        var window = new Window { Content = view, Width = 400, Height = 300 };
        window.Show();
        var session = view.StartSession(doc);
        view.Session = session;
        Dispatcher.UIThread.RunJobs();
        var stack = doc.FindByName("stack")!.Id;

        session.Click(100, 100);
        var move = session.StackTransition(stack)!;
        Assert.Equal(0, move.Progress);
        Assert.False(move.Pop);
        Assert.True(session.NeedsClock);
        // A quarter of the way in time, OutCubic has slid most of the way: blue enters from the right.
        session.Advance(100);
        Assert.Equal(1 - Math.Pow(0.75, 3), session.StackTransition(stack)!.Eased, 6);
        view.Refresh();
        var frame = window.CaptureRenderedFrame()!;
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "canvas-stack-transition.png"));
#pragma warning restore CS0618
        var edge = 400 * (1 - session.StackTransition(stack)!.Eased);
        Assert.Equal((255, 0, 0), Pixel(frame, (int)edge - 20, 150));
        Assert.Equal((0, 0, 255), Pixel(frame, (int)edge + 20, 150));

        session.Advance(400);
        Assert.Null(session.StackTransition(stack));
        Assert.False(session.NeedsClock);
        // Popping slides the other way.
        session.Click(100, 100);
        Assert.True(session.StackTransition(stack)!.Pop);
        session.Advance(100);
        view.Refresh();
        frame = window.CaptureRenderedFrame()!;
        edge = 400 * session.StackTransition(stack)!.Eased;
        Assert.Equal((255, 0, 0), Pixel(frame, (int)edge - 20, 150));
        Assert.Equal((0, 0, 255), Pixel(frame, (int)edge + 20, 150));
        window.Close();
    }
}
