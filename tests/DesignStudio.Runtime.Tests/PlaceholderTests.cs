using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Projects;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public sealed class PlaceholderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ds-dummy-{Guid.NewGuid():N}");

    public PlaceholderTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static string Example => Path.Combine(AppContext.BaseDirectory, "examples", "placeholder", "contacts.qml");

    private static SceneDocument Open(string path) => QmlReader.Load(File.ReadAllText(path), Modules.FileTypes(path, TypeRegistry.Builtin));

    [Fact]
    public void DummyDataFillsViewsBindingsAndTheRootsParent()
    {
        var doc = Open(Example);
        var data = doc.Types.Placeholders;
        Assert.Equal(["people"], data.Models.Select(m => m.Name));
        Assert.Equal(4, data.Models[0].Elements.Count);
        Assert.Contains(("owner", "\"Team\""), Assert.Single(data.Objects).Properties);
        Assert.Equal(new Vec2(360, 420), data.ParentSize);

        var layout = new SceneLayout(doc, null, new ScriptRuntime());
        // The root fills the stand-in parent, and its children read it.
        Assert.Equal(new Rect(0, 0, 360, 420), layout.Geometry(doc.RootId));
        Assert.Equal(360, layout.Geometry(doc.FindByName("header")!.Id).Width);
        Assert.Equal(Rgba.Parse("#4f46e5"), layout.Color(doc.FindByName("header")!.Id, "color"));
        Assert.Equal("Team · 4 contacts", layout.Text(doc.FindByName("title")!.Id, "text"));
        var cells = layout.ViewCells(doc.FindByName("list")!.Id);
        Assert.Equal(4, cells.Count);
        Assert.Equal("Bella Novak", cells[1].Delegate.Text(cells[1].Delegate.Document.AllItems().Skip(1).First().Id, "text"));
        Assert.DoesNotContain(Diagnostics.Check(doc), d => d.Message.Contains("people") || d.Message.Contains("profile"));
    }

    [Fact]
    public void PlayModeCanChangeAPlaceholderModel()
    {
        var dummy = Path.Combine(_dir, "dummydata");
        Directory.CreateDirectory(dummy);
        File.WriteAllText(Path.Combine(dummy, "items.qml"), "import QtQuick\n\nListModel {\n    ListElement { label: \"One\" }\n}\n");
        var path = Path.Combine(_dir, "Screen.qml");
        File.WriteAllText(path, """
            import QtQuick

            Rectangle {
                id: root
                width: 200
                height: 200
                property int shown: items.count
                MouseArea {
                    anchors.fill: parent
                    onClicked: items.append({ label: "Two" })
                }
            }
            """);
        var doc = Open(path);
        var session = new PlaySession(doc);
        Assert.Equal(1.0, session.Layout.Get(doc.RootId, "shown"));
        session.Click(100, 100);
        Assert.Empty(session.Runtime.Output);
        Assert.Equal(2.0, session.Layout.Get(doc.RootId, "shown"));

        // The file's own folder wins over the project's.
        var own = Path.Combine(_dir, "content", "dummydata");
        Directory.CreateDirectory(own);
        File.WriteAllText(Path.Combine(_dir, "Demo.qmlproject"), "import QmlProject\n\nProject {}\n");
        File.WriteAllText(Path.Combine(own, "items.qml"), "import QtQuick\n\nQtObject {\n    property int count: 7\n}\n");
        var data = PlaceholderData.For(Path.Combine(_dir, "content", "Screen.qml"));
        Assert.Empty(data.Models);
        Assert.Equal("items", Assert.Single(data.Objects).Name);
    }
}
