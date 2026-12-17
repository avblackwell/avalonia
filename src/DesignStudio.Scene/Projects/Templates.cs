namespace DesignStudio.Scene.Projects;

/// <summary>A starting point for a new project.</summary>
public enum ProjectPreset
{
    Empty,
    Scroll,
    Stack,
    Swipe,
    Launcher,
}

/// <summary>What New Project asks for.</summary>
/// <param name="Location">The folder the project folder goes in.</param>
/// <param name="Style">The Qt Quick Controls style written to <c>qtquickcontrols2.conf</c>.</param>
public sealed record ProjectSpec(string Name, string Location, int Width, int Height, ProjectPreset Preset,
    string Style = "Basic", string QtVersion = "6.8");

/// <summary>What New Project and New File create: project presets with Qt Design Studio's folder layout, and
/// file templates.</summary>
public static class Templates
{
    /// <summary>The Qt versions New Project targets, newest first.</summary>
    public static readonly IReadOnlyList<string> QtVersions = ["6.8", "6.7", "6.6", "6.5", "6.4"];

    /// <summary>The Qt Quick Controls styles a project can use.</summary>
    public static readonly IReadOnlyList<string> Styles = ["Basic", "Fusion", "Material", "Universal", "Imagine"];

    /// <summary>The screen every project starts on, relative to the project folder.</summary>
    public const string MainUiFile = "content/Screen01.ui.qml";

    public static string Name(this ProjectPreset preset) => preset switch
    {
        ProjectPreset.Empty => "Empty",
        ProjectPreset.Scroll => "Scroll (mobile)",
        ProjectPreset.Stack => "Stack (mobile)",
        ProjectPreset.Swipe => "Swipe (mobile)",
        _ => "Launcher (desktop)",
    };

    public static string Description(this ProjectPreset preset) => preset switch
    {
        ProjectPreset.Empty => "One screen with a button and a label.",
        ProjectPreset.Scroll => "A column of cards that scrolls vertically.",
        ProjectPreset.Stack => "Pages pushed onto a stack, with a header bar.",
        ProjectPreset.Swipe => "Pages side by side with a page indicator.",
        _ => "A desktop launcher with a sidebar and tiles.",
    };

    /// <summary>The screen size a preset starts with.</summary>
    public static (int Width, int Height) Size(this ProjectPreset preset) =>
        preset is ProjectPreset.Empty or ProjectPreset.Launcher ? (1920, 1080) : (1080, 1920);

    /// <summary>Whether <paramref name="name"/> can name a project or file: a letter, then letters, digits or <c>_</c>.</summary>
    public static bool ValidName(string name) =>
        name.Length > 0 && char.IsAsciiLetter(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>The files of a new project, relative to its folder.</summary>
    public static IReadOnlyList<(string Path, string Text)> ProjectFiles(ProjectSpec spec)
    {
        var (name, w, h) = (spec.Name, spec.Width, spec.Height);
        return
        [
            ($"{name}.qmlproject", $$"""
                import QmlProject

                Project {
                    mainFile: "content/App.qml"
                    mainUiFile: "{{MainUiFile}}"

                    QmlFiles {
                        directory: "content"
                    }

                    QmlFiles {
                        directory: "imports"
                    }

                    ImageFiles {
                        directory: "content"
                    }

                    FontFiles {
                        directory: "fonts"
                    }

                    importPaths: [ "imports", "." ]
                    fileSelectors: [ "WindowSize" ]
                    qt6Project: true
                    qdsVersion: "4.7"
                    quickVersion: "{{spec.QtVersion}}"

                    Files {
                        filter: "qtquickcontrols2.conf"
                    }

                    Environment {
                        QT_QUICK_CONTROLS_CONF: "qtquickcontrols2.conf"
                    }
                }

                """),
            ("qtquickcontrols2.conf", $"[Controls]\nStyle={spec.Style}\n"),
            ("content/App.qml", $$"""
                import QtQuick
                import {{name}}

                Window {
                    width: Constants.width
                    height: Constants.height
                    visible: true
                    title: "{{name}}"

                    Screen01 {
                        id: mainScreen
                    }
                }

                """),
            (MainUiFile, Screen(spec.Preset, w, h)),
            ($"imports/{name}/Constants.qml", $$"""
                pragma Singleton
                import QtQuick

                QtObject {
                    readonly property int width: {{w}}
                    readonly property int height: {{h}}

                    readonly property color backgroundColor: "#eaeaea"
                    readonly property font font: Qt.font({
                        family: Qt.application.font.family,
                        pixelSize: Qt.application.font.pixelSize
                    })
                    readonly property font largeFont: Qt.font({
                        family: Qt.application.font.family,
                        pixelSize: Qt.application.font.pixelSize * 1.6
                    })
                }

                """),
            ($"imports/{name}/qmldir", $"module {name}\nsingleton Constants 1.0 Constants.qml\n"),
            ("content/images/.keep", ""),
            ("fonts/.keep", ""),
        ];
    }

    /// <summary>The first screen of a preset. Sizes are written out, so it shows at its size in the editor.</summary>
    public static string Screen(ProjectPreset preset, int w, int h)
    {
        var body = preset switch
        {
            ProjectPreset.Empty => $$"""
                    Button {
                        id: button
                        x: {{w / 2 - 100}}
                        y: {{h / 2 + 20}}
                        width: 200
                        height: 60
                        text: qsTr("Press me")
                    }

                    Text {
                        id: label
                        x: {{w / 2 - 200}}
                        y: {{h / 2 - 80}}
                        width: 400
                        height: 40
                        text: qsTr("Hello {}")
                        font.pixelSize: 32
                        horizontalAlignment: Text.AlignHCenter
                    }

                """,
            ProjectPreset.Scroll => $$"""
                    ScrollView {
                        id: scrollView
                        x: 0
                        y: 0
                        width: {{w}}
                        height: {{h}}

                        Column {
                            id: column
                            x: 48
                            y: 48
                            spacing: 32
                {{string.Concat(Enumerable.Range(1, 6).Select(i => $$"""

                            Rectangle {
                                id: card{{i}}
                                width: {{w - 96}}
                                height: 360
                                radius: 24
                                color: "#ffffff"
                            }

                """))}}        }
                    }

                """,
            ProjectPreset.Stack => $$"""
                    ToolBar {
                        id: header
                        x: 0
                        y: 0
                        width: {{w}}
                        height: 140

                        Label {
                            id: headerLabel
                            x: 48
                            y: 40
                            text: qsTr("Home")
                            font.pixelSize: 48
                        }
                    }

                    StackView {
                        id: stackView
                        x: 0
                        y: 140
                        width: {{w}}
                        height: {{h - 140}}
                    }

                """,
            ProjectPreset.Swipe => $$"""
                    SwipeView {
                        id: swipeView
                        x: 0
                        y: 0
                        width: {{w}}
                        height: {{h - 120}}

                        Page {
                            id: page1
                        }

                        Page {
                            id: page2
                        }

                        Page {
                            id: page3
                        }
                    }

                    PageIndicator {
                        id: indicator
                        x: {{w / 2 - 40}}
                        y: {{h - 80}}
                        count: 3
                    }

                """,
            _ => $$"""
                    Rectangle {
                        id: sidebar
                        x: 0
                        y: 0
                        width: 320
                        height: {{h}}
                        color: "#2b2f36"
                    }

                """ + string.Concat(Enumerable.Range(0, 6).Select(i => $$"""

                    Rectangle {
                        id: tile{{i + 1}}
                        x: {{400 + i % 3 * 460}}
                        y: {{120 + i / 3 * 340}}
                        width: 420
                        height: 300
                        radius: 16
                        color: "#ffffff"
                    }

                """)),
        };
        return $$"""
            import QtQuick
            import QtQuick.Controls

            Rectangle {
                id: rectangle
                width: {{w}}
                height: {{h}}
                color: "#eaeaea"


            """ + body + "}\n";
    }

    /// <summary>Writes a new project and returns the path of its first screen. Refuses a folder that already
    /// exists, so nothing is overwritten.</summary>
    /// <exception cref="InvalidOperationException">The name, size or folder is not usable.</exception>
    public static string CreateProject(ProjectSpec spec)
    {
        if (!ValidName(spec.Name))
            throw new InvalidOperationException($"\"{spec.Name}\" is not a valid project name: start with a letter and use letters, digits or _");
        if (spec.Width <= 0 || spec.Height <= 0)
            throw new InvalidOperationException("The screen size must be larger than 0");
        var folder = Path.Combine(spec.Location, spec.Name);
        if (Path.Exists(folder))
            throw new InvalidOperationException($"{folder} already exists");
        foreach (var (relative, text) in ProjectFiles(spec))
        {
            var path = Path.Combine(folder, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
        return Path.GetFullPath(Path.Combine(folder, MainUiFile));
    }

    /// <summary>The file a <c>.qmlproject</c> opens on: its <c>mainUiFile</c>, else its <c>mainFile</c>.</summary>
    public static string? ProjectMainFile(string project)
    {
        string text;
        try
        {
            text = File.ReadAllText(project);
        }
        catch (IOException)
        {
            return null;
        }
        string? Value(string key) => text.Split('\n').Select(l => l.Trim())
            .Where(l => l.StartsWith(key, StringComparison.Ordinal) && l[key.Length..].TrimStart().StartsWith(':'))
            .Select(l => l[(l.IndexOf(':') + 1)..].Trim().Trim('"')).FirstOrDefault();
        return (Value("mainUiFile") ?? Value("mainFile")) is { } relative
            ? Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(project))!, relative))
            : null;
    }

    /// <summary>Where New File puts files: the project's <c>content</c> folder when it has one, else the folder of
    /// <paramref name="current"/>.</summary>
    public static string? NewFileFolder(string? current)
    {
        if (current is null)
            return null;
        var dir = Path.GetDirectoryName(Path.GetFullPath(current))!;
        if (Components.ProjectRoot(dir) is { } root && Directory.Exists(Path.Combine(root, "content")))
            return Path.Combine(root, "content");
        return dir;
    }
}
