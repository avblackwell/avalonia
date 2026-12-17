using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public class FlickTests
{
    [Fact]
    public void DraggingAListFlicksItOnUntilItSlowsDown()
    {
        var doc = QmlReader.Load("""
            Item {
                id: root
                width: 300; height: 300
                property int started: 0
                property int ended: 0
                ListView {
                    id: list
                    width: 200; height: 200; clip: true
                    model: 50
                    delegate: Rectangle { width: 200; height: 40 }
                    onMovementStarted: root.started++
                    onMovementEnded: root.ended++
                }
            }
            """);
        var session = new PlaySession(doc);
        var (root, list) = (doc.RootId, doc.FindByName("list")!.Id);
        var now = 0.0;
        session.Now = () => now;

        Assert.True(session.Press(100, 180));
        // A small move is still a press.
        session.Move(100, 178);
        Assert.Equal(0.0, session.Layout.Number(list, "contentY"));
        Assert.False(session.Layout.Bool(list, "dragging"));
        // Dragging up moves the content with the pointer.
        for (var i = 1; i <= 5; i++)
        {
            now += 16;
            session.Move(100, 180 - i * 20);
        }
        Assert.Equal(100.0, session.Layout.Number(list, "contentY"));
        Assert.True(session.Layout.Bool(list, "dragging"));
        Assert.True(session.Layout.Bool(list, "moving"));
        Assert.Equal(1.0, session.Layout.Get(root, "started"));

        // Let go while moving: it runs on, slowing down.
        now += 16;
        session.Release(100, 60);
        Assert.True(session.IsFlicking);
        Assert.True(session.NeedsClock);
        Assert.True(session.Layout.Bool(list, "flicking"));
        Assert.False(session.Layout.Bool(list, "dragging"));
        var last = session.Layout.Number(list, "contentY");
        var steps = new List<double>();
        for (var i = 0; i < 200 && session.IsFlicking; i++)
        {
            session.Advance(16);
            var y = session.Layout.Number(list, "contentY");
            steps.Add(y - last);
            last = y;
        }
        Assert.False(session.IsFlicking);
        Assert.True(last > 600, $"stopped at {last}");
        // Each step is smaller than the one before.
        Assert.True(steps.Zip(steps.Skip(1)).All(p => p.Second <= p.First + 0.001));
        Assert.False(session.Layout.Bool(list, "flicking"));
        Assert.False(session.Layout.Bool(list, "moving"));
        Assert.Equal(1.0, session.Layout.Get(root, "ended"));

        // A slow drag stops where it is let go; a hard flick stops at the end.
        now += 1000;
        session.Press(100, 100);
        session.Move(100, 110);
        now += 500;
        session.Move(100, 120);
        now += 500;
        session.Release(100, 120);
        Assert.False(session.IsFlicking);
        Assert.Equal(last - 20, session.Layout.Number(list, "contentY"), 3);
        session.Press(100, 190);
        for (var i = 1; i <= 9; i++)
        {
            now += 10;
            session.Move(100, 190 - i * 20);
        }
        session.Release(100, 10);
        for (var i = 0; i < 500 && session.IsFlicking; i++)
            session.Advance(16);
        Assert.Equal(50 * 40 - 200.0, session.Layout.Number(list, "contentY"));
    }

    [Fact]
    public void AButtonInsideAFlickableStillClicks()
    {
        var doc = QmlReader.Load("""
            import QtQuick.Controls
            Item {
                id: root
                width: 300; height: 300
                property int clicks: 0
                Flickable {
                    id: flick
                    width: 200; height: 100
                    contentHeight: 400
                    Button { id: button; width: 100; height: 40; onClicked: root.clicks++ }
                }
            }
            """);
        var session = new PlaySession(doc);
        session.Click(20, 20);
        Assert.Equal(1.0, session.Layout.Get(doc.RootId, "clicks"));
        // Outside the button, a drag scrolls.
        session.Press(150, 90);
        session.Move(150, 40);
        session.Release(150, 40);
        Assert.Equal(50.0, session.Layout.Number(doc.FindByName("flick")!.Id, "contentY"), 3);
    }
}
