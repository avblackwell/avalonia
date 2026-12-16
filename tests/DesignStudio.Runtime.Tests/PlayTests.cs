using DesignStudio.Runtime;
using DesignStudio.Scene;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public class PlayTests
{
    private const string Counter = """
        Rectangle {
            id: root
            width: 200; height: 200
            property int count: 0
            color: count > 1 ? "red" : "white"
            function bump(by) { count = count + by; console.log("count", count) }
            Component.onCompleted: console.log("ready")
            states: [ State { name: "done"; when: root.count >= 3; PropertyChanges { target: label; text: "Done" } } ]
            Text { id: label; text: "Count: " + root.count }
            MouseArea {
                id: area
                width: 100; height: 100
                onClicked: root.bump(1)
            }
            CheckBox { id: check; x: 0; y: 150 }
            Rectangle {
                id: box
                x: 120; y: 0; width: 50; height: 50
                MouseArea { anchors.fill: parent; onClicked: { box.width = 80; root.state = "done" } }
            }
        }
        """;

    private static PlaySession Start(out SceneDocument doc)
    {
        doc = QmlReader.Load(Counter);
        return new PlaySession(doc);
    }

    [Fact]
    public void ClicksRunHandlersThatChangeWhatShows()
    {
        var session = Start(out var doc);
        var label = doc.FindByName("label")!.Id;
        Assert.Equal("Count: 0", session.Layout.Text(label, "text"));
        Assert.True(session.Click(10, 10));
        Assert.Equal("Count: 1", session.Layout.Text(label, "text"));
        session.Click(10, 10);
        Assert.Equal(Rgba.Rgb(0xff0000), session.Layout.Color(doc.RootId, "color"));
        Assert.Equal(["ready", "count 1", "count 2"], session.Runtime.Output.Select(o => o.Text));
        // The file is never changed.
        Assert.Equal(new PropValue.Binding("\"Count: \" + root.count"), doc.BaseValue(label, "text"));
    }

    [Fact]
    public void StatesFollowWhenAndCode()
    {
        var session = Start(out var doc);
        for (var i = 0; i < 3; i++)
            session.Click(10, 10);
        Assert.Equal("Done", session.Layout.Text(doc.FindByName("label")!.Id, "text"));

        session = Start(out doc);
        session.Click(130, 10);
        Assert.Equal(doc.FindState("done")!.Id, session.CurrentState);
        Assert.Equal(80, session.Layout.Geometry(doc.FindByName("box")!.Id).Width);
    }

    [Fact]
    public void CheckBoxesToggle()
    {
        var session = Start(out var doc);
        var check = doc.FindByName("check")!.Id;
        Assert.False(session.Layout.Bool(check, "checked"));
        session.Click(10, 160);
        Assert.True(session.Layout.Bool(check, "checked"));
    }

    [Fact]
    public void ErrorsGoToTheOutput()
    {
        var doc = QmlReader.Load("Rectangle { width: 10; height: 10; MouseArea { anchors.fill: parent; onClicked: nothing.happens() } }");
        var session = new PlaySession(doc);
        session.Click(5, 5);
        Assert.Equal("error", session.Runtime.Output.Single().Level);
    }
}

public class TransitionTests
{
    private const string Door = """
        Rectangle {
            id: root
            width: 400; height: 100
            states: [
                State { name: "open"; PropertyChanges { target: door; x: 200; color: "#0000ff" } }
            ]
            transitions: Transition {
                from: ""; to: "open"; reversible: true
                SequentialAnimation {
                    PauseAnimation { duration: 100 }
                    ParallelAnimation {
                        NumberAnimation { target: door; property: "x"; duration: 200; easing.type: Easing.Linear }
                        ColorAnimation { duration: 400 }
                    }
                }
            }
            Rectangle {
                id: door
                width: 50; height: 50
                color: "#ff0000"
                MouseArea { anchors.fill: parent; onClicked: root.state = root.state === "open" ? "" : "open" }
            }
        }
        """;

    [Fact]
    public void TransitionsAreReadWithTheirTiming()
    {
        var doc = QmlReader.Load(Door);
        var t = TransitionSpec.Read(doc.Root).Single();
        Assert.Equal(("", "open", true), (t.From, t.To, t.Reversible));
        var move = t.Animations[0];
        Assert.Equal(["door"], move.Targets);
        Assert.Equal(["x"], move.Properties);
        Assert.Equal((100.0, 200.0, "Easing.Linear"), (move.Delay, move.Duration, move.Easing));
        Assert.True(t.Animations[1].Covers("door", "color"));
        Assert.Equal(500, t.Length);
        Assert.Equal((true, true), t.Applies("open", ""));
    }

    [Fact]
    public void StateChangesAnimateWithTheClock()
    {
        var doc = QmlReader.Load(Door);
        var session = new PlaySession(doc);
        var door = doc.FindByName("door")!.Id;
        session.Click(10, 10);
        Assert.True(session.IsAnimating);
        Assert.Equal(0, session.Layout.Geometry(door).X);
        session.Advance(200); // 100 ms into the 200 ms move
        Assert.Equal(100, session.Layout.Geometry(door).X, 3);
        var color = session.Layout.Color(door, "color")!.Value;
        Assert.InRange(color.B, 0.2, 0.3); // a quarter of the way through the 400 ms fade
        session.Advance(400);
        Assert.False(session.IsAnimating);
        Assert.Equal(200, session.Layout.Geometry(door).X);
        // Going back plays it reversed.
        session.Click(210, 10);
        session.Advance(250);
        Assert.InRange(session.Layout.Geometry(door).X, 1, 199);
        session.Advance(1000);
        Assert.Equal(0, session.Layout.Geometry(door).X);
    }

    [Fact]
    public void EasingCurvesFollowQt()
    {
        Assert.Equal(0.125, Easing.Value("InOutQuad", 0.25)!.Value, 9);
        Assert.True(Easing.Value("Easing.OutBack", 0.7) > 1);
        Assert.Null(Easing.Value("Wobble", 0.5));
        Assert.Equal(41, Easing.NamedTypes().Count());
    }
    [Fact]
    public void TimersFireOnTheClock()
    {
        var doc = QmlReader.Load("""
            Rectangle {
                id: root
                width: 100; height: 100
                property int ticks: 0
                Timer { interval: 100; repeat: true; running: true; onTriggered: root.ticks = root.ticks + 1 }
                Text { id: label; text: "Ticks " + root.ticks }
            }
            """);
        var session = new PlaySession(doc);
        Assert.True(session.NeedsClock);
        session.Advance(50);
        Assert.Equal("Ticks 0", session.Layout.Text(doc.FindByName("label")!.Id, "text"));
        session.Advance(260);
        Assert.Equal("Ticks 3", session.Layout.Text(doc.FindByName("label")!.Id, "text"));
    }

    [Fact]
    public void HoverSetsContainsMouseAndRunsHandlers()
    {
        var doc = QmlReader.Load("""
            Rectangle {
                id: root
                width: 200; height: 200
                Rectangle { id: box; width: 50; height: 50; color: area.containsMouse ? "red" : "blue"
                    MouseArea { id: area; anchors.fill: parent; hoverEnabled: true
                        onEntered: console.log("in"); onExited: console.log("out") }
                }
            }
            """);
        var session = new PlaySession(doc);
        var box = doc.FindByName("box")!.Id;
        Assert.Equal(Rgba.Rgb(0x0000ff), session.Layout.Color(box, "color"));
        session.Hover(10, 10);
        Assert.Equal(Rgba.Rgb(0xff0000), session.Layout.Color(box, "color"));
        session.Hover(150, 150);
        Assert.Equal(Rgba.Rgb(0x0000ff), session.Layout.Color(box, "color"));
        Assert.Equal(["in", "out"], session.Runtime.Output.Select(o => o.Text));
    }
}
