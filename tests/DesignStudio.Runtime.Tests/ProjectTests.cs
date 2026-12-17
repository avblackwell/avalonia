using DesignStudio.Runtime;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Projects;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public sealed class ProjectTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ds-modules-{Guid.NewGuid():N}");

    public ProjectTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void SingletonsAndModuleComponentsReachTheFilesThatImportThem()
    {
        Templates.CreateProject(new ProjectSpec("Demo", _dir, 800, 600, ProjectPreset.Empty));
        var project = Path.Combine(_dir, "Demo");
        var module = Path.Combine(project, "imports", "Demo");
        File.WriteAllText(Path.Combine(module, "Header.qml"), """
            import QtQuick

            Rectangle {
                width: Constants.width
                height: 64
                color: Constants.backgroundColor
            }
            """);
        File.AppendAllText(Path.Combine(module, "qmldir"), "Header 1.0 Header.qml\n");

        var modules = Modules.ProjectModules(Path.Combine(project, "content"));
        var demo = Assert.Single(modules);
        Assert.Equal("Demo", demo.Name);
        Assert.Equal(["Header"], demo.Components.Select(c => c.Type));
        Assert.Equal(["Constants"], demo.Singletons.Select(c => c.Type));

        var app = Path.Combine(project, "content", "App.qml");
        var types = Modules.FileTypes(app, TypeRegistry.Builtin);
        Assert.Equal("Demo", types.Get("Header")!.Module);
        Assert.NotNull(types.Get("Screen01"));
        var constants = Assert.Single(types.Singletons);
        Assert.Contains(("width", "800"), constants.Properties);

        // App.qml sizes its window from Constants and shows Screen01.
        var doc = QmlReader.Load(File.ReadAllText(app), types);
        var layout = new SceneLayout(doc, null, new ScriptRuntime());
        Assert.Equal(new Rect(0, 0, 800, 600), layout.Geometry(doc.RootId));
        var screen = doc.FindByName("mainScreen")!;
        Assert.Equal("Screen01", screen.TypeName);
        Assert.NotNull(layout.Instance(screen.Id));

        // A file that imports the module can use its components, which read the singleton too.
        var withHeader = QmlReader.Load("import QtQuick\nimport Demo\n\nItem {\n    width: 400\n    height: 300\n    Header { id: header }\n}\n", types);
        var outer = new SceneLayout(withHeader, null, new ScriptRuntime());
        var inner = outer.Instance(withHeader.FindByName("header")!.Id)!;
        Assert.Equal(Rgba.Parse("#eaeaea"), inner.Color(inner.Document.RootId, "color"));
        Assert.Equal(800, outer.Geometry(withHeader.FindByName("header")!.Id).Width);
    }
}

public class ViewTests
{
    [Fact]
    public void ViewsShowADelegatePerModelRow()
    {
        var doc = QmlReader.Load("""
            import QtQuick

            Rectangle {
                id: root
                width: 640
                height: 360
                ListModel {
                    id: fruitModel
                    ListElement { name: "Apple"; cost: 2.45 }
                    ListElement { name: "Orange"; cost: 3.25 }
                }
                Component {
                    id: fruitDelegate
                    Rectangle { width: parent.width; height: 40; Text { id: label; text: index + ": " + name + " " + model.cost } }
                }
                ListView { id: list; width: 200; height: 300; spacing: 4; model: fruitModel; delegate: fruitDelegate }
                Row {
                    id: row
                    spacing: 10
                    Repeater { id: repeater; model: [10, 20, 30]; delegate: Rectangle { width: modelData; height: 10 } }
                    Rectangle { id: after; width: 5; height: 5 }
                }
                GridView { id: grid; width: 250; height: 300; cellWidth: 100; cellHeight: 50; model: 3; delegate: Item { width: 80; height: 40 } }
            }
            """);
        var layout = new SceneLayout(doc, null, new ScriptRuntime());
        var cells = layout.ViewCells(doc.FindByName("list")!.Id);
        Assert.Equal(2, cells.Count);
        Assert.Equal(new Rect(0, 44, 200, 40), cells[1].Cell);
        var second = cells[1].Delegate;
        Assert.Equal("1: Orange 3.25", second.Text(second.Document.FindByName("label")!.Id, "text"));

        var repeated = layout.ViewCells(doc.FindByName("repeater")!.Id);
        Assert.Equal([new Rect(0, 0, 10, 10), new Rect(20, 0, 20, 10), new Rect(50, 0, 30, 10)], repeated.Select(c => c.Cell));
        // The Repeater takes the room its delegates need in the Row.
        Assert.Equal(90, layout.Geometry(doc.FindByName("after")!.Id).X);

        var grid = layout.ViewCells(doc.FindByName("grid")!.Id);
        Assert.Equal([new Rect(0, 0, 80, 40), new Rect(100, 0, 80, 40), new Rect(0, 50, 80, 40)], grid.Select(c => c.Cell));
    }
}
