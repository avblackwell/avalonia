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
    /// <summary>The design as the session shows it now, drawn off screen so no clock moves it meanwhile.</summary>
    private static RenderTargetBitmap Draw(DesignStudio.Runtime.PlaySession session)
    {
        var bitmap = new RenderTargetBitmap(new Avalonia.PixelSize(400, 300));
        using (var context = bitmap.CreateDrawingContext())
            new Painter(session.Layout, new ImageCache()).Draw(context);
        return bitmap;
    }

    private static (int R, int G, int B) Pixel(RenderTargetBitmap bitmap, int x, int y)
    {
        var bytes = new byte[4];
        var handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new Avalonia.PixelRect(x, y, 1, 1), handle.AddrOfPinnedObject(), 4, 4);
        }
        finally
        {
            handle.Free();
        }
        return bitmap.Format == Avalonia.Platform.PixelFormat.Rgba8888 ? (bytes[0], bytes[1], bytes[2]) : (bytes[2], bytes[1], bytes[0]);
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
        var session = new DesignStudio.Runtime.PlaySession(doc);
        var stack = doc.FindByName("stack")!.Id;

        session.Click(100, 100);
        var move = session.StackTransition(stack)!;
        Assert.Equal(0, move.Progress);
        Assert.False(move.Pop);
        Assert.True(session.NeedsClock);
        // A quarter of the way in time, OutCubic has slid most of the way: blue enters from the right.
        session.Advance(100);
        Assert.Equal(1 - Math.Pow(0.75, 3), session.StackTransition(stack)!.Eased, 6);
        var frame = Draw(session);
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
        frame = Draw(session);
        edge = 400 * session.StackTransition(stack)!.Eased;
        Assert.Equal((255, 0, 0), Pixel(frame, (int)edge - 20, 150));
        Assert.Equal((0, 0, 255), Pixel(frame, (int)edge + 20, 150));
    }
}
