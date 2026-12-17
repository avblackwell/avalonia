namespace DesignStudio.Scene.Projects;

/// <summary>A file New File can create.</summary>
public enum FileTemplate
{
    QtQuickFile,
    UiForm,
    CustomButton,
    CustomCheckBox,
    CustomSwitch,
    CustomSlider,
    CustomSpinBox,
    CustomDial,
    ListModel,
    JavaScript,
    DataSingleton,
}

public static class FileTemplates
{
    public static string Name(this FileTemplate template) => template switch
    {
        FileTemplate.QtQuickFile => "Qt Quick File",
        FileTemplate.UiForm => "Qt Quick UI Form",
        FileTemplate.CustomButton => "Custom Button",
        FileTemplate.CustomCheckBox => "Custom Check Box",
        FileTemplate.CustomSwitch => "Custom Switch",
        FileTemplate.CustomSlider => "Custom Slider",
        FileTemplate.CustomSpinBox => "Custom Spin Box",
        FileTemplate.CustomDial => "Custom Dial",
        FileTemplate.ListModel => "List Model",
        FileTemplate.JavaScript => "JavaScript File",
        _ => "Data Singleton",
    };

    public static string Description(this FileTemplate template) => template switch
    {
        FileTemplate.QtQuickFile => "A component with an Item as its root.",
        FileTemplate.UiForm => "A .ui.qml form: design only, no logic.",
        FileTemplate.CustomButton => "A button made of a rectangle, a label and a pressed state.",
        FileTemplate.CustomCheckBox => "A check box with a checked property, a label and an unchecked state.",
        FileTemplate.CustomSwitch => "A switch with a checked property and an off state.",
        FileTemplate.CustomSlider => "A slider with a value from 0 to 1, a draggable handle and a pressed state.",
        FileTemplate.CustomSpinBox => "A spin box with value, from and to, and − and + buttons.",
        FileTemplate.CustomDial => "A dial with a value from 0 to 1 that turns as you drag.",
        FileTemplate.ListModel => "A ListModel with a few elements.",
        FileTemplate.JavaScript => "A JavaScript library for logic and data.",
        _ => "A QML singleton of sample values, listed in qmldir: bind to Name.value.",
    };

    public static string FileName(this FileTemplate template, string name) => template switch
    {
        FileTemplate.UiForm => $"{name}.ui.qml",
        FileTemplate.JavaScript => $"{name}.js",
        _ => $"{name}.qml",
    };

    public static string DefaultName(this FileTemplate template) => template switch
    {
        FileTemplate.QtQuickFile => "MyComponent",
        FileTemplate.UiForm => "Screen02",
        FileTemplate.ListModel => "MyListModel",
        FileTemplate.JavaScript => "logic",
        FileTemplate.DataSingleton => "SimulatedData",
        _ => template.ToString(),
    };

    /// <summary>Whether the editor opens the file once created.</summary>
    public static bool Opens(this FileTemplate template) =>
        template is not (FileTemplate.JavaScript or FileTemplate.DataSingleton or FileTemplate.ListModel);

    public static string Contents(this FileTemplate template, string name) => template switch
    {
        FileTemplate.QtQuickFile => "import QtQuick\n\nItem {\n    id: root\n    width: 200\n    height: 200\n}\n",
        FileTemplate.UiForm => "import QtQuick\nimport QtQuick.Controls\n\nRectangle {\n    id: root\n    width: 1080\n    height: 1920\n    color: \"#eaeaea\"\n}\n",
        FileTemplate.CustomButton => """
            import QtQuick

            Rectangle {
                id: control
                width: 160
                height: 48
                color: "#00000000"
                radius: 4
                border.width: 1
                border.color: "#047eff"

                Text {
                    id: label
                    x: 0
                    y: 0
                    width: 160
                    height: 48
                    color: "#047eff"
                    text: qsTr("Button")
                    font.pixelSize: 16
                    horizontalAlignment: Text.AlignHCenter
                    verticalAlignment: Text.AlignVCenter
                }

                MouseArea {
                    id: mouseArea
                    x: 0
                    y: 0
                    width: 160
                    height: 48
                }

                states: [
                    State {
                        name: "pressed"
                        when: mouseArea.pressed
                        PropertyChanges {
                            target: control
                            color: "#047eff"
                        }
                        PropertyChanges {
                            target: label
                            color: "#ffffff"
                        }
                    }
                ]
            }

            """,
        FileTemplate.CustomCheckBox or FileTemplate.CustomSwitch or FileTemplate.CustomSlider
            or FileTemplate.CustomSpinBox or FileTemplate.CustomDial => Resource($"{template}.qml"),
        FileTemplate.DataSingleton => "pragma Singleton\nimport QtQuick\n\nQtObject {\n    property real value: 42\n    property string label: \"Sample\"\n    property bool active: true\n}\n",
        FileTemplate.ListModel => "import QtQuick\n\nListModel {\n    ListElement {\n        name: \"Red\"\n        colorCode: \"red\"\n    }\n    ListElement {\n        name: \"Green\"\n        colorCode: \"green\"\n    }\n    ListElement {\n        name: \"Blue\"\n        colorCode: \"blue\"\n    }\n}\n",
        _ => $"// {name}.js\n.pragma library\n\nfunction clamp(value, low, high) {{\n    return Math.max(low, Math.min(high, value))\n}}\n",
    };

    private static string Resource(string file)
    {
        using var stream = typeof(FileTemplates).Assembly.GetManifestResourceStream($"ControlTemplates/{file}")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Writes a new file from <paramref name="template"/> in <paramref name="folder"/> and returns its path.
    /// Refuses to overwrite a file.</summary>
    /// <exception cref="InvalidOperationException">The name is not usable or the file exists.</exception>
    public static string CreateFile(FileTemplate template, string name, string folder)
    {
        if (!Templates.ValidName(name))
            throw new InvalidOperationException($"\"{name}\" is not a valid file name: start with a letter and use letters, digits or _");
        var path = Path.Combine(folder, template.FileName(name));
        if (Path.Exists(path))
            throw new InvalidOperationException($"{path} already exists");
        Directory.CreateDirectory(folder);
        File.WriteAllText(path, template.Contents(name));
        // A singleton is only one once its folder's qmldir says so.
        if (template == FileTemplate.DataSingleton)
        {
            var qmldir = Path.Combine(folder, "qmldir");
            var text = File.Exists(qmldir) ? File.ReadAllText(qmldir) : "";
            if (text.Length > 0 && !text.EndsWith('\n'))
                text += "\n";
            File.WriteAllText(qmldir, text + $"singleton {name} 1.0 {template.FileName(name)}\n");
        }
        return path;
    }
}
