using DesignStudio.Runtime;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public class InputTests
{
    [Fact]
    public void DraggingASliderSetsItsValue()
    {
        var doc = QmlReader.Load("""
            import QtQuick.Controls
            Item {
                width: 400; height: 200
                Slider { id: slider; x: 0; y: 0; width: 228; height: 40; from: 0; to: 100; stepSize: 1 }
            }
            """);
        var session = new PlaySession(doc);
        var slider = doc.FindByName("slider")!.Id;
        Assert.True(session.Press(14, 20));
        Assert.Equal(0.0, session.Layout.Number(slider, "value"));
        session.Move(114, 20);
        Assert.Equal(50.0, session.Layout.Number(slider, "value"));
        session.Move(500, 20);
        session.Release(500, 20);
        Assert.Equal(100.0, session.Layout.Number(slider, "value"));
        Assert.False(session.Layout.Bool(slider, "pressed"));
    }

    [Fact]
    public void DragTargetMovesWithinItsBounds()
    {
        var doc = QmlReader.Load("""
            Item {
                width: 400; height: 400
                Rectangle {
                    id: knob
                    x: 10; y: 10; width: 50; height: 50
                    MouseArea {
                        id: area
                        anchors.fill: parent
                        drag.target: knob
                        drag.axis: Drag.XAxis
                        drag.minimumX: 0
                        drag.maximumX: 100
                    }
                }
            }
            """);
        var session = new PlaySession(doc);
        var knob = doc.FindByName("knob")!.Id;
        Assert.True(session.Press(20, 20));
        session.Move(60, 80);
        Assert.Equal(50.0, session.Layout.Number(knob, "x"));
        Assert.Equal(10.0, session.Layout.Number(knob, "y"));
        session.Move(300, 20);
        session.Release(300, 20);
        Assert.Equal(100.0, session.Layout.Number(knob, "x"));
    }

    [Fact]
    public void RadioButtonsAreExclusiveAndTabsSetTheIndex()
    {
        var doc = QmlReader.Load("""
            import QtQuick.Controls
            Item {
                width: 400; height: 400
                Column {
                    RadioButton { id: a; width: 100; height: 40; checked: true }
                    RadioButton { id: b; width: 100; height: 40 }
                }
                TabBar {
                    id: bar
                    y: 200; width: 200; height: 40
                    TabButton { text: "One" }
                    TabButton { id: two; text: "Two" }
                }
            }
            """);
        var session = new PlaySession(doc);
        Assert.True(session.Click(10, 60));
        Assert.False(session.Layout.Bool(doc.FindByName("a")!.Id, "checked"));
        Assert.True(session.Layout.Bool(doc.FindByName("b")!.Id, "checked"));
        var tab = session.Layout.SceneRect(doc.FindByName("two")!.Id);
        session.Click(tab.X + 5, tab.Y + 5);
        Assert.Equal(1.0, session.Layout.Number(doc.FindByName("bar")!.Id, "currentIndex"));
    }

    [Fact]
    public void TypingEditsTheFocusedFieldAndEnterAccepts()
    {
        var doc = QmlReader.Load("""
            import QtQuick.Controls
            Item {
                id: root
                width: 400; height: 400
                property string sent: ""
                TextField { id: field; width: 200; height: 40; onAccepted: root.sent = text }
            }
            """);
        var session = new PlaySession(doc);
        session.Click(10, 10);
        foreach (var c in "hix")
            session.KeyDown(char.ToUpperInvariant(c), c.ToString());
        session.KeyDown(PlaySession.QtKeys.Backspace, null);
        session.KeyDown(PlaySession.QtKeys.Return, null);
        Assert.Equal("hi", session.Layout.Text(doc.FindByName("field")!.Id, "text"));
        Assert.Equal("hi", session.Layout.Text(doc.RootId, "sent"));
    }

    [Fact]
    public void KeyHandlersRunOnTheFocusedItem()
    {
        var doc = QmlReader.Load("""
            Rectangle {
                id: root
                width: 400; height: 400
                focus: true
                property int steps: 0
                property int other: 0
                Keys.onLeftPressed: steps = steps - 1
                Keys.onRightPressed: { steps = steps + 1; event.accepted = true }
                Keys.onPressed: other = event.key
            }
            """);
        var session = new PlaySession(doc);
        Assert.True(session.KeyDown(PlaySession.QtKeys.Right, null));
        Assert.Equal(1.0, session.Layout.Number(doc.RootId, "steps"));
        Assert.Equal(0.0, session.Layout.Number(doc.RootId, "other"));
        session.KeyDown(PlaySession.QtKeys.Left, null);
        Assert.Equal(0.0, session.Layout.Number(doc.RootId, "steps"));
        Assert.Equal(PlaySession.QtKeys.Left, session.Layout.Number(doc.RootId, "other"));
    }
}
