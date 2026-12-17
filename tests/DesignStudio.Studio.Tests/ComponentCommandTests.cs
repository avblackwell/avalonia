using Avalonia.Headless.XUnit;
using DesignStudio.Studio.ViewModels;

namespace DesignStudio.Studio.Tests;

public sealed class ComponentCommandTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ds-components-{Guid.NewGuid():N}");

    public ComponentCommandTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Screen = """
        import QtQuick

        Rectangle {
            id: root
            width: 400
            height: 300

            Rectangle {
                id: card
                x: 20
                y: 30
                width: 120
                height: 80
                color: "#3366cc"

                Text {
                    id: label
                    text: "Hello"
                }
            }
        }
        """;

    [AvaloniaFact]
    public void MoveGoIntoGoBackAndExtractComponent()
    {
        var path = Path.Combine(_dir, "Screen01.qml");
        File.WriteAllText(path, Screen);
        var editor = new EditorViewModel();
        editor.OpenPath(path);
        editor.Select([editor.Document.FindByName("card")!.Id]);

        editor.MoveToComponentCommand.Execute(null);
        var file = Path.Combine(_dir, "Card.qml");
        Assert.True(File.Exists(file), editor.Status);
        Assert.Contains("Text {", File.ReadAllText(file));
        var instance = editor.Document.FindByName("card")!;
        Assert.Equal("Card", instance.TypeName);
        Assert.Equal([instance.Id], editor.Selection);
        Assert.Contains(editor.Components.SelectMany(g => g.Components), c => c.TypeName == "Card");

        // Go into the component and back; the screen is saved on the way.
        editor.GoIntoComponentCommand.Execute(null);
        Assert.Equal(file, editor.FilePath);
        Assert.True(editor.CanGoBack);
        Assert.NotNull(editor.Document.FindByName("label"));
        editor.GoBackCommand.Execute(null);
        Assert.Equal(path, editor.FilePath);
        Assert.False(editor.CanGoBack);
        Assert.Contains("Card {", File.ReadAllText(path));

        // Extract Component puts the contents back, and undo returns the instance.
        editor.Select([editor.Document.FindByName("card")!.Id]);
        editor.ExtractComponentCommand.Execute(null);
        var inlined = editor.Document.FindByName("card")!;
        Assert.Equal("Rectangle", inlined.TypeName);
        Assert.NotNull(editor.Document.FindByName("label"));
        editor.UndoCommand.Execute(null);
        Assert.Equal("Card", editor.Document.FindByName("card")!.TypeName);
        Assert.Null(editor.Document.FindByName("label"));
    }

    [AvaloniaFact]
    public void AnUnsavedFileCannotMoveItemsToComponents()
    {
        var editor = new EditorViewModel();
        editor.AddItem("Rectangle");
        editor.MoveToComponentCommand.Execute(null);
        Assert.Contains("Save the file first", editor.Status);
    }
}
