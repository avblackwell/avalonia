using DesignStudio.Runtime;
using DesignStudio.Scene;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public class ScrollAndBehaviorTests
{
    [Fact]
    public void BehaviorsAreReadFromTheirCode()
    {
        var doc = QmlReader.Load("""
            Item {
                Rectangle {
                    id: box
                    Behavior on x { NumberAnimation { duration: 400; easing.type: Easing.OutCubic } }
                    Behavior on color { ColorAnimation { duration: 200 } }
                    Behavior on opacity { enabled: false; NumberAnimation {} }
                    Behavior on y { SmoothedAnimation { velocity: 200 } }
                }
            }
            """);
        var specs = Behaviors.Read(doc.FindByName("box")!);
        Assert.Equal(3, specs.Count);
        Assert.Equal(new BehaviorSpec("x", 400, "OutCubic", "NumberAnimation"), specs[0]);
        Assert.Equal(new BehaviorSpec("color", 200, "Linear", "ColorAnimation"), specs[1]);
        Assert.Equal("y", specs[2].Property);
        Assert.Equal("SmoothedAnimation", specs[2].Kind);
    }

    [Fact]
    public void ABehaviorAnimatesAWrittenValue()
    {
        var doc = QmlReader.Load("""
            Item {
                width: 400; height: 200
                Rectangle {
                    id: box
                    x: 0; y: 0; width: 50; height: 50; color: "red"
                    Behavior on x { NumberAnimation { duration: 200 } }
                    Behavior on color { ColorAnimation { duration: 200 } }
                    MouseArea { anchors.fill: parent; onClicked: { box.x = 100; box.color = "blue" } }
                }
            }
            """);
        var session = new PlaySession(doc);
        var box = doc.FindByName("box")!.Id;
        Assert.True(session.Click(10, 10));
        Assert.True(session.NeedsClock);
        Assert.Equal(0.0, session.Layout.Number(box, "x"));
        session.Advance(100);
        Assert.Equal(50.0, session.Layout.Number(box, "x"), 3);
        var mid = session.Layout.Color(box, "color")!.Value;
        Assert.InRange(mid.B, 0.4f, 0.6f);
        session.Advance(150);
        Assert.Equal(100.0, session.Layout.Number(box, "x"));
        Assert.Equal(Rgba.Rgb(0x0000ff), session.Layout.Color(box, "color"));
        Assert.False(session.NeedsClock);
    }

    [Fact]
    public void TheWheelScrollsAFlickableWithinItsContent()
    {
        var doc = QmlReader.Load("""
            Item {
                width: 300; height: 300
                Flickable {
                    id: flick
                    width: 200; height: 100; clip: true
                    contentHeight: 300
                    Rectangle { id: inner; y: 150; width: 200; height: 50 }
                }
            }
            """);
        var session = new PlaySession(doc);
        var (flick, inner) = (doc.FindByName("flick")!.Id, doc.FindByName("inner")!.Id);
        Assert.Equal(150.0, session.Layout.SceneRect(inner).Y);
        Assert.True(session.Wheel(50, 50, 0, -120));
        Assert.Equal(PlaySession.WheelStep, session.Layout.Number(flick, "contentY"));
        Assert.Equal(150.0 - PlaySession.WheelStep, session.Layout.SceneRect(inner).Y);
        for (var i = 0; i < 10; i++)
            session.Wheel(50, 50, 0, -120);
        Assert.Equal(200.0, session.Layout.Number(flick, "contentY"));
        Assert.False(session.Wheel(50, 50, 0, -120));
        session.Wheel(50, 50, 0, 240 * 10);
        Assert.Equal(0.0, session.Layout.Number(flick, "contentY"));
        // Outside the Flickable, nothing scrolls.
        Assert.False(session.Wheel(250, 250, 0, -120));
    }

    [Fact]
    public void TheWheelScrollsAListViewsDelegates()
    {
        var doc = QmlReader.Load("""
            Item {
                width: 300; height: 300
                ListView {
                    id: list
                    width: 200; height: 100; clip: true
                    model: 10
                    delegate: Rectangle { width: 200; height: 40 }
                }
            }
            """);
        var session = new PlaySession(doc);
        var list = doc.FindByName("list")!.Id;
        Assert.Equal(400.0, session.Layout.ScrollExtent(list).Y);
        session.Wheel(20, 20, 0, -120);
        Assert.Equal(-PlaySession.WheelStep, session.Layout.ViewCells(list)[0].Cell.Y);
        for (var i = 0; i < 20; i++)
            session.Wheel(20, 20, 0, -120);
        Assert.Equal(300.0, session.Layout.Number(list, "contentY"));
    }

    [Fact]
    public void AMouseAreaGetsTheWheelFirst()
    {
        var doc = QmlReader.Load("""
            Item {
                id: root
                width: 300; height: 300
                property real zoom: 1
                property real seen: 0
                Flickable {
                    id: flick
                    anchors.fill: parent
                    contentHeight: 1000
                    MouseArea {
                        width: 300; height: 100
                        onWheel: (wheel) => { root.zoom += wheel.angleDelta.y / 120 }
                    }
                    MouseArea {
                        y: 100; width: 300; height: 100
                        onWheel: { root.seen += 1; wheel.accepted = false }
                    }
                }
            }
            """);
        var session = new PlaySession(doc);
        var (root, flick) = (doc.RootId, doc.FindByName("flick")!.Id);
        Assert.True(session.Wheel(10, 10, 0, 120));
        Assert.Empty(session.Runtime.Output.Select(m => m.Text));
        Assert.Equal(2.0, session.Layout.Number(root, "zoom"));
        Assert.Equal(0.0, session.Layout.Number(flick, "contentY"));
        // A handler that leaves the wheel unaccepted passes it on to the Flickable.
        Assert.True(session.Wheel(10, 150, 0, -120));
        Assert.Equal(1.0, session.Layout.Number(root, "seen"));
        Assert.Equal(PlaySession.WheelStep, session.Layout.Number(flick, "contentY"));
    }
}
