using Avalonia.Headless.XUnit;
using DesignStudio.Scene;
using DesignStudio.Studio.ViewModels;

namespace DesignStudio.Studio.Tests;

public class ClipboardTests
{
    [AvaloniaFact]
    public void CopyPasteDuplicateCutSelectAllAndNudge()
    {
        var editor = new EditorViewModel();
        editor.AddItem("Rectangle");
        var first = editor.Selection.Single();
        editor.CopyCommand.Execute(null);
        editor.PasteCommand.Execute(null);
        var pasted = editor.Selection.Single();
        Assert.NotEqual(first, pasted);
        Assert.Equal("rectangle1", editor.Document[pasted].Name);
        Assert.Equal(editor.Document[first].Parent, editor.Document[pasted].Parent);

        editor.DuplicateCommand.Execute(null);
        Assert.Equal("rectangle2", editor.Document[editor.Selection.Single()].Name);
        editor.UndoCommand.Execute(null);
        Assert.Null(editor.Document.FindByName("rectangle2"));

        editor.Select([pasted]);
        editor.Nudge(5, -2);
        Assert.Equal(new PropValue.Number(5 + (editor.Document[first].Props.GetValueOrDefault("x") is PropValue.Number n ? n.Value : 0)),
            editor.Document.BaseValue(pasted, "x"));

        editor.CutCommand.Execute(null);
        Assert.Null(editor.Document.FindByName("rectangle1"));
        editor.SelectAllCommand.Execute(null);
        Assert.Contains(first, editor.Selection);
        Assert.DoesNotContain(editor.Document.RootId, editor.Selection);

        Assert.False(editor.PasteText("this is not QML", "Paste"));
    }
}
