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
