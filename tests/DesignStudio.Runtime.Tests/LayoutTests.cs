using DesignStudio.Runtime;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public class LayoutTests
{
    private static SceneLayout Layout(string qml, out SceneDocument doc, ScriptRuntime? runtime = null)
    {
        doc = QmlReader.Load(qml);
        return new SceneLayout(doc, doc.DefaultState, runtime ?? new ScriptRuntime());
    }

    private static Rect Rect(SceneLayout layout, SceneDocument doc, string name) => layout.Geometry(doc.FindByName(name)!.Id);

    [Fact]
    public void BindingsReadOtherItemsAndTheRoot()
    {
        var layout = Layout("""
            Rectangle {
                id: root
                width: 400; height: 300
                property bool online: true
                property string userName: "Ada"
                Rectangle { id: dot; width: 12; height: width; radius: width / 2; color: online ? "lime" : "red" }
                Text { id: title; text: qsTr("Welcome back, %1").arg(root.userName) }
                Rectangle { id: half; width: parent.width / 2; height: dot.height * 2; color: Qt.lighter("#2d9cdb", 1.6) }
            }
            """, out var doc);
        var dot = doc.FindByName("dot")!.Id;
        Assert.Equal(6.0, layout.Number(dot, "radius"));
        Assert.Equal(Rgba.Rgb(0x00ff00), layout.Color(dot, "color"));
        Assert.Equal("Welcome back, Ada", layout.Text(doc.FindByName("title")!.Id, "text"));
        Assert.Equal(new Rect(0, 0, 200, 24), Rect(layout, doc, "half"));
        Assert.NotNull(layout.Color(doc.FindByName("half")!.Id, "color"));
    }

    [Fact]
    public void AnchorsPlaceItems()
    {
        var layout = Layout("""
            Rectangle {
                id: root
                width: 640; height: 420
                Rectangle { id: header; height: 56; anchors.left: parent.left; anchors.right: parent.right; anchors.top: parent.top }
                Rectangle { id: logo; width: 32; height: 32; anchors.left: parent.left; anchors.leftMargin: 16; anchors.verticalCenter: header.verticalCenter }
                Rectangle { id: body; anchors.top: header.bottom; anchors.bottom: parent.bottom; anchors.left: parent.left; anchors.right: parent.right; anchors.margins: 20 }
                Rectangle { id: badge; width: 10; height: 10; anchors.centerIn: parent }
                Rectangle { id: corner; width: 10; height: 10; anchors.right: parent.right; anchors.bottom: parent.bottom }
            }
            """, out var doc);
        Assert.Equal(new Rect(0, 0, 640, 56), Rect(layout, doc, "header"));
        Assert.Equal(new Rect(16, 12, 32, 32), Rect(layout, doc, "logo"));
        Assert.Equal(new Rect(20, 76, 600, 324), Rect(layout, doc, "body"));
        Assert.Equal(new Rect(315, 205, 10, 10), Rect(layout, doc, "badge"));
        Assert.Equal(new Rect(630, 410, 10, 10), Rect(layout, doc, "corner"));
    }

    [Fact]
    public void PositionersAndLayoutsPlaceTheirChildren()
    {
        var layout = Layout("""
            Item {
                width: 300; height: 100
                Column {
                    id: column
                    spacing: 4
                    Rectangle { id: a; width: 50; height: 10 }
                    Rectangle { id: b; width: 80; height: 20 }
                }
                RowLayout {
                    id: row
                    width: 300; height: 40
                    spacing: 10
                    Rectangle { id: fixed; Layout.preferredWidth: 100; height: 20 }
                    Rectangle { id: fill; Layout.fillWidth: true; Layout.fillHeight: true }
                }
            }
            """, out var doc);
        Assert.Equal(new Rect(0, 14, 80, 20), Rect(layout, doc, "b"));
        Assert.Equal(new Rect(0, 0, 80, 34), Rect(layout, doc, "column"));
        Assert.Equal(new Rect(0, 10, 100, 20), Rect(layout, doc, "fixed"));
        Assert.Equal(new Rect(110, 0, 190, 40), Rect(layout, doc, "fill"));
    }

    [Fact]
    public void StatesChangeWhatTheLayoutShows()
    {
        var layout = Layout("""
            Rectangle {
                id: root
                width: 100; height: 100
                state: "big"
                states: [ State { name: "big"; PropertyChanges { target: root; width: 300 } } ]
            }
            """, out var doc);
        Assert.Equal(300, layout.Geometry(doc.RootId).Width);
        Assert.Equal(100, new SceneLayout(doc, null, new ScriptRuntime()).Geometry(doc.RootId).Width);
    }

    [Fact]
    public void BindingLoopsAndErrorsDoNotThrow()
    {
        var layout = Layout("""
            Rectangle {
                id: root
                width: height; height: width
                color: nothing.color
            }
            """, out var doc);
        Assert.Equal(0, layout.Geometry(doc.RootId).Width);
        Assert.Null(layout.Color(doc.RootId, "color"));
        Assert.NotEmpty(layout.Problems);
    }

    [Fact]
    public void ConsoleOutputIsCollected()
    {
        var runtime = new ScriptRuntime();
        var layout = Layout("Item { id: root; property int count: 2 }", out var doc, runtime);
        runtime.Run(layout, doc.RootId, "console.log('count', count * 2)");
        Assert.Equal(new ConsoleMessage("log", "count 4"), runtime.Output.Single());
    }

    [Fact]
    public void TheDashboardExampleLaysOut()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "examples", "dashboard", "dashboard.qml"));
        var doc = QmlReader.Load(text);
        var layout = new SceneLayout(doc, null, new ScriptRuntime());
        foreach (var item in doc.AllItems())
            layout.Geometry(item.Id);
        Assert.Equal(new Rect(0, 0, 640, 56), layout.Geometry(doc.FindByName("header")!.Id));
        Assert.Empty(layout.Problems);
    }
}
