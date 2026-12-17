using DesignStudio.Scene.Projects;

namespace DesignStudio.Scene.Tests;

/// <summary>Generate Build Files. Port of <c>handoff.rs</c>'s tests.</summary>
public sealed class HandoffTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ds-handoff-{Guid.NewGuid():N}");

    public HandoffTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Project()
    {
        Templates.CreateProject(new ProjectSpec("Demo", _dir, 640, 480, ProjectPreset.Empty));
        File.WriteAllText(Path.Combine(_dir, "Demo", "content", "images", "logo.png"), "png");
        return Path.Combine(_dir, "Demo", "Demo.qmlproject");
    }

    [Fact]
    public void AProjectGetsCMakeAndEntryPoints()
    {
        var projectFile = Project();
        Assert.Equal(projectFile, Handoff.FindProject(Path.Combine(_dir, "Demo", "content", "Screen01.ui.qml")));
        Assert.Null(Handoff.FindProject(Path.Combine(_dir, "elsewhere.qml")));

        var files = Handoff.Generate(projectFile);
        Assert.Equal(["CMakeLists.txt", "content/CMakeLists.txt", "imports/Demo/CMakeLists.txt", "App/import_qml_plugins.h",
            "App/main.cpp", "Python/main.py", "Python/pyproject.toml"], files.Select(f => f.Path));
        string Text(string path) => files.Single(f => f.Path == path).Text;
        var root = Text("CMakeLists.txt");
        Assert.Contains("project(DemoApp LANGUAGES CXX)", root);
        Assert.Contains("add_subdirectory(content)\nadd_subdirectory(imports/Demo)\n", root);
        Assert.Contains("    contentplugin\n    Demoplugin\n", root);
        var content = Text("content/CMakeLists.txt");
        Assert.Contains("    RESOURCES\n        \"images/logo.png\"\n", content);
        Assert.Contains("        \"App.qml\"\n        \"Screen01.ui.qml\"\n", content);
        var module = Text("imports/Demo/CMakeLists.txt");
        Assert.Contains("set_source_files_properties(\"Constants.qml\" PROPERTIES QT_QML_SINGLETON_TYPE TRUE)", module);
        Assert.Contains("URI \"Demo\"", module);
        Assert.Contains("Q_IMPORT_QML_PLUGIN(contentPlugin)\nQ_IMPORT_QML_PLUGIN(DemoPlugin)\n", Text("App/import_qml_plugins.h"));
        Assert.Contains("qrc:/qt/qml/content/App.qml", Text("App/main.cpp"));
        Assert.Contains("PROJECT / \"content/App.qml\"", Text("Python/main.py"));

        // The generated content module is read back as the module "content".
        Assert.Equal("content", Modules.CMakeModuleUri(content));
        Assert.Contains("Screen01.ui.qml", Modules.CMakeQmlFiles(content));
    }

    [Fact]
    public void WritingAgainKeepsTheEntryPoints()
    {
        var projectFile = Project();
        var first = Handoff.Write(projectFile);
        Assert.Equal(7, first.Written.Count);
        Assert.Empty(first.Kept);

        var main = Path.Combine(_dir, "Demo", "App", "main.cpp");
        File.WriteAllText(main, "// mine\n");
        File.WriteAllText(Path.Combine(_dir, "Demo", "content", "Screen02.qml"), "import QtQuick\nItem {}\n");
        var second = Handoff.Write(projectFile);
        Assert.Equal(["App/main.cpp", "Python/main.py", "Python/pyproject.toml"], second.Kept);
        Assert.Equal("// mine\n", File.ReadAllText(main));
        Assert.Contains("\"Screen02.qml\"", File.ReadAllText(Path.Combine(_dir, "Demo", "content", "CMakeLists.txt")));
        Assert.Contains("Kept your App/main.cpp", second.Summary());
    }

    [Fact]
    public void AProjectWithoutContentIsRefused()
    {
        var file = Path.Combine(_dir, "Empty.qmlproject");
        File.WriteAllText(file, "import QmlProject\nProject {\n    mainFile: \"content/App.qml\"\n}\n");
        Assert.Contains("no QML files", Assert.Throws<InvalidOperationException>(() => Handoff.Generate(file)).Message);
        var odd = Path.Combine(_dir, "Odd.qmlproject");
        File.WriteAllText(odd, "Project {\n    mainFile: \"App.qml\"\n}\n");
        Assert.Contains("not in the content folder", Assert.Throws<InvalidOperationException>(() => Handoff.Generate(odd)).Message);
    }
}
