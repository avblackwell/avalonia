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
