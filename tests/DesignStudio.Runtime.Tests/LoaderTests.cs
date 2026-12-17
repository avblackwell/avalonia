using DesignStudio.Runtime;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Projects;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public sealed class LoaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ds-loader-{Guid.NewGuid():N}");

    public LoaderTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void ALoaderShowsAComponentAndCodeSwapsIt()
    {
        var doc = QmlReader.Load("""
            Item {
                id: root
                width: 400; height: 300
                property int clicks: 0
                Component { id: red; Rectangle { color: "red"; MouseArea { anchors.fill: parent; onClicked: root.clicks += 1 } } }
                Component { id: blue; Rectangle { color: "blue" } }
                Loader { id: loader; width: 200; height: 100; sourceComponent: red }
                MouseArea { x: 300; width: 100; height: 100; onClicked: loader.sourceComponent = blue }
            }
            """);
        var session = new PlaySession(doc);
        var loader = doc.FindByName("loader")!.Id;
        var shown = session.Layout.Loaded(loader)!;
        Assert.Equal(Rgba.Parse("red"), shown.Color(shown.Document.RootId, "color"));
        Assert.Equal(new Rect(0, 0, 200, 100), shown.Geometry(shown.Document.RootId));
        // A click inside reaches the loaded item, whose code names the outer file's ids.
        Assert.True(session.Click(50, 50));
        Assert.Empty(session.Runtime.Output);
        Assert.Equal(1.0, session.Layout.Number(doc.RootId, "clicks"));
        session.Click(350, 50);
        shown = session.Layout.Loaded(loader)!;
        Assert.Equal(Rgba.Parse("blue"), shown.Color(shown.Document.RootId, "color"));
    }

    [Fact]
    public void AnInactiveLoaderShowsNothing()
    {
        var doc = QmlReader.Load("""
            Item {
                Component { id: card; Rectangle {} }
                Loader { id: loader; width: 10; height: 10; active: false; sourceComponent: card }
            }
            """);
        var layout = new SceneLayout(doc, null, new ScriptRuntime());
        Assert.Null(layout.Loaded(doc.FindByName("loader")!.Id));
    }

    [Fact]
    public void AStackViewPushesAndPopsPages()
    {
        var doc = QmlReader.Load("""
            import QtQuick.Controls
            Item {
                id: root
                width: 400; height: 300
                property string seen: ""
                Component { id: home; Rectangle { color: "white"; MouseArea { anchors.fill: parent; onClicked: stack.push(details) } } }
                Component { id: details; Rectangle { color: "black"; MouseArea { anchors.fill: parent; onClicked: stack.pop() } } }
                StackView { id: stack; width: 400; height: 300; initialItem: home }
                Text { id: depth; text: stack.depth }
            }
            """);
        var session = new PlaySession(doc);
        var stack = doc.FindByName("stack")!.Id;
        Rgba? Top() => session.Layout.Loaded(stack) is { } page ? page.Color(page.Document.RootId, "color") : null;
        Assert.Equal(Rgba.Parse("white"), Top());
        session.Click(100, 100);
        Assert.Empty(session.Runtime.Output);
        Assert.Equal(Rgba.Parse("black"), Top());
        Assert.Equal("2", session.Layout.Text(doc.FindByName("depth")!.Id, "text"));
        session.Click(100, 100);
        Assert.Equal(Rgba.Parse("white"), Top());
        Assert.Equal("1", session.Layout.Text(doc.FindByName("depth")!.Id, "text"));
    }

    [Fact]
    public void ALoaderLoadsAProjectFileBySource()
    {
        Templates.CreateProject(new ProjectSpec("Demo", _dir, 800, 600, ProjectPreset.Empty));
        var content = Path.Combine(_dir, "Demo", "content");
        File.WriteAllText(Path.Combine(content, "Card.qml"), "import QtQuick\n\nRectangle {\n    color: \"green\"\n}\n");
        var file = Path.Combine(content, "Main.qml");
        File.WriteAllText(file, "import QtQuick\n\nItem {\n    width: 300\n    height: 200\n    Loader { id: loader; width: 100; height: 50; source: \"Card.qml\" }\n}\n");
        var types = Modules.FileTypes(file, TypeRegistry.Builtin);
        var doc = QmlReader.Load(File.ReadAllText(file), types);
        var layout = new SceneLayout(doc, null, new ScriptRuntime());
        var shown = layout.Loaded(doc.FindByName("loader")!.Id);
        Assert.NotNull(shown);
        Assert.Equal(Rgba.Parse("green"), shown.Color(shown.Document.RootId, "color"));
        Assert.Equal(100, shown.Geometry(shown.Document.RootId).Width);
    }
}
