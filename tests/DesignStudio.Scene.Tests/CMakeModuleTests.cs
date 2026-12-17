using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Projects;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Tests;

/// <summary>A CMake project's modules have no qmldir until they are built: their <c>qt_add_qml_module</c> names
/// them. Port of gpui's <c>cmake_modules_are_found_by_their_uri</c> and <c>own_module_sibling_modules...</c>.</summary>
public sealed class CMakeModuleTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ds-cmake-{Guid.NewGuid():N}");

    public CMakeModuleTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private void Write(string path, string text)
    {
        var full = Path.Combine(_dir, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    [Fact]
    public void TheCallsUriAndFilesAreRead()
    {
        Assert.Equal("my.module", Modules.CMakeModuleUri("qt_add_qml_module(x URI my.module VERSION 1.0)"));
        Assert.Equal("content", Modules.CMakeModuleUri("qt6_add_qml_module(app_content\n    URI \"content\"\n    QML_FILES\n        App.qml\n)\n"));
        Assert.Null(Modules.CMakeModuleUri("qt_add_qml_module(x URI ${NAME})"));
        Assert.Null(Modules.CMakeModuleUri("add_executable(app main.cpp)"));
        Assert.Equal(["a/B.qml", "C.ui.qml"], Modules.CMakeQmlFiles("qt_add_qml_module(c URI C QML_FILES a/B.qml C.ui.qml RESOURCES x.png)"));
    }

    [Fact]
    public void ModulesAreFoundByTheirUri()
    {
        Write("App.qmlproject", "import QmlProject\nProject {}\n");
        Write("content/CMakeLists.txt", "qt6_add_qml_module(app_content\n    URI \"content\"\n    QML_FILES\n        App.qml\n)\n");
        Write("content/App.qml", "import QtQuick\n\nRectangle {\n    width: 300\n    height: 200\n}\n");
        Write("content/CardForm.ui.qml", "import QtQuick\n\nItem {\n}\n");
        const string text = "import QtQuick\nimport content\n\nApp {\n}\n";
        Write("Main.qml", text);

        var types = Modules.FileTypes(Path.Combine(_dir, "Main.qml"), TypeRegistry.Builtin);
        Assert.NotNull(types.Get("CardForm"));
        var doc = QmlReader.Load(text, types);
        Assert.Equal("App", doc[doc.RootId].TypeName);
        Assert.Equal(text, QmlWriter.Write(doc));
    }

    [Fact]
    public void SiblingModulesOfACMakeProjectAreFound()
    {
        Write("CMakeLists.txt", "cmake_minimum_required(VERSION 3.16)\nproject(app LANGUAGES CXX)\n");
        Write("App/qmldir", "module App\nMain 1.0 Main.qml\nDisplay 1.0 content/Display.qml\n");
        Write("App/content/Display.qml", "import QtQuick\n\nRectangle {\n    width: 50\n    height: 20\n}\n");
        Write("Controls/CMakeLists.txt", "qt_add_qml_module(controls\n    URI Controls\n    QML_FILES\n        parts/Knob.qml\n    RESOURCES\n        knob.png\n)\n");
        Write("Controls/parts/Knob.qml", "import QtQuick\n\nItem {\n    width: 30\n    height: 30\n}\n");
        const string text = "import QtQuick\nimport Controls\n\nItem {\n    width: 200\n    height: 100\n    Display {\n        id: display\n    }\n    Knob {\n        id: knob\n    }\n}\n";
        Write("App/Main.qml", text);

        Assert.Equal(Path.GetFullPath(_dir), Components.ProjectRoot(Path.Combine(_dir, "App")));
        var types = Modules.FileTypes(Path.Combine(_dir, "App", "Main.qml"), TypeRegistry.Builtin);
        Assert.NotNull(types.Get("Display"));
        Assert.NotNull(types.Get("Knob"));
        var doc = QmlReader.Load(text, types);
        var layout = new SceneLayout(doc);
        Assert.Equal(30, layout.Geometry(doc.FindByName("knob")!.Id).Width);
        Assert.Empty(Diagnostics.Check(doc));
        Assert.Equal(text, QmlWriter.Write(doc));
    }
}
