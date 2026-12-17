using System.Text;

namespace DesignStudio.Scene.Projects;

/// <summary>One file Generate Build Files writes. <paramref name="Path"/> is relative to the project folder, with
/// <c>/</c> separators; entry points (<paramref name="KeepExisting"/>) are the developer's once written.</summary>
public sealed record GeneratedFile(string Path, string Text, bool KeepExisting);

/// <summary>What writing the hand-off files did: the files written, and the entry points left as they were.</summary>
public sealed record HandoffResult(IReadOnlyList<string> Written, IReadOnlyList<string> Kept)
{
    public string Summary()
    {
        var text = $"Generated {Written.Count} build file{(Written.Count == 1 ? "" : "s")}: {string.Join(", ", Written)}.";
        return Kept.Count > 0 ? $"{text} Kept your {string.Join(", ", Kept)}." : text;
    }
}

/// <summary>
/// Developer hand-off: CMake build files and C++ and Python entry points for a project, so developers can open it
/// in Qt Creator, build it, or run it with PySide6. The layout follows what Qt Design Studio generates: a root
/// <c>CMakeLists.txt</c>, one QML module for <c>content</c> and one per module in <c>imports</c>, and
/// <c>App/main.cpp</c>. Port of <c>handoff.rs</c>.
/// </summary>
public static class Handoff
{
    private static readonly string[] QmlExtensions = ["qml", "js", "mjs"];
    private static readonly string[] ResourceExtensions =
        ["png", "jpg", "jpeg", "svg", "webp", "gif", "bmp", "ttf", "otf", "json", "mesh", "ktx", "hdr", "wav", "mp3", "mp4", "frag", "vert", "qsb", "conf"];

    /// <summary>The <c>.qmlproject</c> file of the project <paramref name="file"/> belongs to: the first one in its
    /// folder or a folder above it.</summary>
    public static string? FindProject(string file)
    {
        for (var dir = new DirectoryInfo(Path.GetDirectoryName(Path.GetFullPath(file))!); dir is not null; dir = dir.Parent)
        {
            try
            {
                if (dir.Exists && dir.EnumerateFiles("*.qmlproject").Select(f => f.FullName).Order(StringComparer.Ordinal).FirstOrDefault() is { } found)
                    return found;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
        return null;
    }

    /// <summary>The <c>mainFile</c> of a <c>.qmlproject</c>, relative to the project folder.</summary>
    public static string MainFile(string projectFile)
    {
        foreach (var line in (Components.Read(projectFile) ?? "").Split('\n').Select(l => l.Trim()))
        {
            if (!line.StartsWith("mainFile", StringComparison.Ordinal))
                continue;
            var rest = line["mainFile".Length..].TrimStart();
            if (rest.StartsWith(':'))
                return rest[1..].Trim().Trim('"');
        }
        return "content/App.qml";
    }

    /// <summary>Files under <paramref name="dir"/> with one of <paramref name="extensions"/>, relative to it, sorted,
    /// with <c>/</c> separators. Hidden files and folders are skipped.</summary>
    private static List<string> FilesIn(string dir, string[] extensions)
    {
        var output = new List<string>();
        void Walk(string folder)
        {
            IEnumerable<string> entries;
            try
            {
                entries = Directory.EnumerateFileSystemEntries(folder).ToList();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return;
            }
            foreach (var path in entries)
            {
                if (Path.GetFileName(path).StartsWith('.'))
                    continue;
                if (Directory.Exists(path))
                    Walk(path);
                else if (extensions.Contains(Path.GetExtension(path).TrimStart('.').ToLowerInvariant()))
                    output.Add(Path.GetRelativePath(dir, path).Replace('\\', '/'));
            }
        }
        if (Directory.Exists(dir))
            Walk(dir);
        output.Sort(StringComparer.Ordinal);
        return output;
    }

    private static string CMakeList(IEnumerable<string> items) => string.Concat(items.Select(i => $"        \"{i}\"\n"));

    /// <summary>A CMake target name for a module URI: <c>Demo.Helpers</c> gives <c>Demo_Helpers</c>.</summary>
    private static string TargetName(string uri) => new(uri.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_').ToArray());

    private sealed record ImportModule(string Folder, string Uri, List<string> Singletons);

    private static List<ImportModule> ImportModules(string project)
    {
        var imports = Path.Combine(project, "imports");
        var output = new List<ImportModule>();
        if (!Directory.Exists(imports))
            return output;
        foreach (var qmldir in Directory.EnumerateFiles(imports, "qmldir", SearchOption.AllDirectories))
        {
            if (Components.Read(qmldir) is not { } text)
                continue;
            var folder = Path.GetRelativePath(imports, Path.GetDirectoryName(qmldir)!).Replace('\\', '/');
            var uri = Modules.QmldirModule(text) ?? folder.Replace('/', '.');
            var singletons = Modules.QmldirSingletons(text).Select(s => s.File).ToList();
            output.Add(new ImportModule(folder, uri, singletons));
        }
        return output.OrderBy(m => m.Folder, StringComparer.Ordinal).ToList();
    }

    private const string MainCpp = """
        // The app's entry point. Generated once by the editor; yours to change.
        #include <QGuiApplication>
        #include <QQmlApplicationEngine>
        #include <QQuickStyle>

        #include "import_qml_plugins.h"

        int main(int argc, char *argv[])
        {
            QGuiApplication app(argc, argv);
            QQuickStyle::setStyle("Basic");

            QQmlApplicationEngine engine;
            const QUrl url(u"qrc:/qt/qml/content/{main}"_qs);
            QObject::connect(
                &engine, &QQmlApplicationEngine::objectCreationFailed, &app,
                []() { QCoreApplication::exit(-1); }, Qt::QueuedConnection);
            engine.addImportPath(QCoreApplication::applicationDirPath() + "/qml");
            engine.addImportPath(":/");
            engine.load(url);

            if (engine.rootObjects().isEmpty())
                return -1;

            return app.exec();
        }

        """;

    private const string MainPy = """
        # Runs the project with PySide6: pip install PySide6, then python Python/main.py
        # Generated once by the editor; yours to change.
        import sys
        from pathlib import Path

        from PySide6.QtCore import QUrl
        from PySide6.QtGui import QGuiApplication
        from PySide6.QtQml import QQmlApplicationEngine
        from PySide6.QtQuickControls2 import QQuickStyle

        PROJECT = Path(__file__).resolve().parent.parent


        def main() -> int:
            app = QGuiApplication(sys.argv)
            QQuickStyle.setStyle("Basic")
            engine = QQmlApplicationEngine()
            engine.addImportPath(str(PROJECT / "imports"))
            engine.addImportPath(str(PROJECT))
            engine.load(QUrl.fromLocalFile(str(PROJECT / "{main}")))
            if not engine.rootObjects():
                return -1
            return app.exec()


        if __name__ == "__main__":
            sys.exit(main())

        """;

    /// <summary>The files that hand the project <paramref name="projectFile"/> over to developers. Throws
    /// <see cref="InvalidOperationException"/> with a message for the user when it can't be done.</summary>
    public static List<GeneratedFile> Generate(string projectFile)
    {
        var project = Path.GetDirectoryName(Path.GetFullPath(projectFile))!;
        var name = Path.GetFileNameWithoutExtension(projectFile);
        if (!Templates.ValidName(name))
            throw new InvalidOperationException($"{name} cannot name a CMake project: use letters, digits and _.");
        var main = MainFile(projectFile);
        if (!main.StartsWith("content/", StringComparison.Ordinal))
            throw new InvalidOperationException($"The main file {main} is not in the content folder.");
        var content = Path.Combine(project, "content");
        var qml = FilesIn(content, QmlExtensions);
        if (qml.Count == 0)
            throw new InvalidOperationException("The content folder has no QML files.");
        var resources = FilesIn(content, ResourceExtensions);
        var modules = ImportModules(project);
        var output = new List<GeneratedFile>();

        var plugins = new[] { "contentplugin" }.Concat(modules.Select(m => $"{TargetName(m.Uri)}plugin"));
        var subdirs = string.Concat(new[] { "content" }.Concat(modules.Select(m => $"imports/{m.Folder}")).Select(d => $"add_subdirectory({d})\n"));
        var root = new StringBuilder();
        root.Append("# Generated by the editor's Generate Build Files. Regenerate after adding files.\n");
        root.Append("cmake_minimum_required(VERSION 3.21.1)\n\n");
        root.Append($"project({name}App LANGUAGES CXX)\n\n");
        root.Append("set(CMAKE_AUTOMOC ON)\nset(CMAKE_INCLUDE_CURRENT_DIR ON)\n\n");
        root.Append("find_package(Qt6 6.5 REQUIRED COMPONENTS Core Gui Qml Quick QuickControls2)\nqt_standard_project_setup(REQUIRES 6.5)\n\n");
        root.Append("qt_add_executable(${CMAKE_PROJECT_NAME}\n    App/main.cpp\n)\n\n");
        root.Append(subdirs).Append('\n');
        root.Append("target_link_libraries(${CMAKE_PROJECT_NAME} PRIVATE\n    Qt6::Core\n    Qt6::Gui\n    Qt6::Qml\n    Qt6::Quick\n    Qt6::QuickControls2\n");
        root.Append(string.Concat(plugins.Select(p => $"    {p}\n"))).Append(")\n\n");
        root.Append("set_target_properties(${CMAKE_PROJECT_NAME} PROPERTIES\n    WIN32_EXECUTABLE TRUE\n    MACOSX_BUNDLE TRUE\n)\n\n");
        root.Append("include(GNUInstallDirs)\ninstall(TARGETS ${CMAKE_PROJECT_NAME}\n    BUNDLE DESTINATION .\n    LIBRARY DESTINATION ${CMAKE_INSTALL_LIBDIR}\n    RUNTIME DESTINATION ${CMAKE_INSTALL_BINDIR}\n)\n");
        output.Add(new GeneratedFile("CMakeLists.txt", root.ToString(), false));

        static string Resources(List<string> files) => files.Count == 0 ? "" : $"    RESOURCES\n{CMakeList(files)}";
        output.Add(new GeneratedFile("content/CMakeLists.txt",
            "# Generated by the editor's Generate Build Files.\nqt_add_library(content STATIC)\n"
            + $"qt_add_qml_module(content\n    URI \"content\"\n    VERSION 1.0\n{Resources(resources)}    QML_FILES\n{CMakeList(qml)})\n", false));

        foreach (var module in modules)
        {
            var dir = Path.Combine(project, "imports", module.Folder);
            var target = TargetName(module.Uri);
            var singletons = string.Concat(module.Singletons.Select(f => $"set_source_files_properties(\"{f}\" PROPERTIES QT_QML_SINGLETON_TYPE TRUE)\n"));
            output.Add(new GeneratedFile($"imports/{module.Folder}/CMakeLists.txt",
                $"# Generated by the editor's Generate Build Files.\n{singletons}qt_add_library({target} STATIC)\n"
                + $"qt_add_qml_module({target}\n    URI \"{module.Uri}\"\n    VERSION 1.0\n{Resources(FilesIn(dir, ResourceExtensions))}    QML_FILES\n{CMakeList(FilesIn(dir, QmlExtensions))})\n", false));
        }

        var imports = string.Concat(new[] { "contentPlugin" }.Concat(modules.Select(m => $"{TargetName(m.Uri)}Plugin")).Select(p => $"Q_IMPORT_QML_PLUGIN({p})\n"));
        output.Add(new GeneratedFile("App/import_qml_plugins.h",
            "// Generated by the editor's Generate Build Files. The project's QML modules are\n// static libraries, linked into the app.\n#pragma once\n\n#include <QtQml/qqmlextensionplugin.h>\n\n" + imports, false));
        output.Add(new GeneratedFile("App/main.cpp", MainCpp.Replace("{main}", main["content/".Length..]), true));
        output.Add(new GeneratedFile("Python/main.py", MainPy.Replace("{main}", main), true));
        output.Add(new GeneratedFile("Python/pyproject.toml",
            $"[project]\nname = \"{name.ToLowerInvariant()}\"\nversion = \"0.1.0\"\nrequires-python = \">=3.9\"\ndependencies = [\"PySide6>=6.5\"]\n\n[tool.pyside6-project]\nfiles = [\"main.py\"]\n", true));
        return output;
    }

    /// <summary>Writes the hand-off files for <paramref name="projectFile"/>, replacing earlier build files but not
    /// entry points the developer may have changed.</summary>
    public static HandoffResult Write(string projectFile)
    {
        var project = Path.GetDirectoryName(Path.GetFullPath(projectFile))!;
        var written = new List<string>();
        var kept = new List<string>();
        foreach (var file in Generate(projectFile))
        {
            var path = Path.Combine(project, file.Path);
            if (file.KeepExisting && File.Exists(path))
            {
                kept.Add(file.Path);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, file.Text.Replace("\r\n", "\n"));
            written.Add(file.Path);
        }
        return new HandoffResult(written, kept);
    }
}
