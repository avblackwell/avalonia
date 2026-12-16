using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DesignStudio.Scene;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class ListModelEditorTests
{
    private static string Example(string name) =>
        Path.Combine(AppContext.BaseDirectory, "examples", "controls", name);

    [AvaloniaFact]
    public void EditingAViewsModelIsOneUndoStep()
    {
        var editor = new EditorViewModel();
        editor.OpenPath(Example("views.qml"));
        var list = editor.Document.FindByName("listView")!.Id;
        editor.Select([list]);
        Assert.True(editor.CanEditListModel);
        var target = editor.SelectedListModel!;
        Assert.Equal("fruitModel", target.Name);
        var before = target.Elements.Count;

        var dialog = new ListModelEditorViewModel(target);
        var roles = dialog.Roles.Select(r => r.Text).ToList();
        Assert.Contains("name", roles);
        // A new row after the first, a new column, and the column moved to the front.
        dialog.SelectedRow = 0;
        dialog.AddRowCommand.Execute(null);
        dialog.Rows[1].Cells[roles.IndexOf("name")].Text = "Kiwi";
        dialog.SelectedColumn = roles.Count - 1;
        dialog.AddColumnCommand.Execute(null);
        dialog.Roles[^1].Text = "ripe";
        dialog.Rows[1].Cells[^1].Text = "true";
        dialog.MoveColumnCommand.Execute("Left");
        Assert.Equal("ripe", dialog.Roles[^2].Text);

        // A role that cannot be one is reported, not applied.
        dialog.Roles[0].Text = "Bad Role";
        dialog.ApplyCommand.Execute(null);
        Assert.NotNull(dialog.Error);
        Assert.Null(dialog.Result);
        dialog.Roles[0].Text = roles[0];
        dialog.Error = null;

        var window = new ListModelEditorWindow { DataContext = dialog };
        window.Show();
        Dispatcher.UIThread.RunJobs();
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        window.CaptureRenderedFrame()!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-list-model.png"));
#pragma warning restore CS0618
        dialog.ApplyCommand.Execute(null);
        Assert.NotNull(dialog.Result);

        editor.ApplyListModel(target, dialog.Result!);
        Assert.Equal("Edit List Model", editor.History.UndoLabel);
        var after = editor.SelectedListModel!;
        Assert.Equal(before + 1, after.Elements.Count);
        Assert.Contains(("ripe", "true"), after.Elements[1].Roles);
        Assert.Contains("ripe: true", editor.CodeText);
        editor.UndoCommand.Execute(null);
        Assert.Equal(before, editor.SelectedListModel!.Elements.Count);

        // A view with a count gets an inline model.
        var grid = editor.Document.FindByName("gridView")!.Id;
        editor.Select([grid]);
        var counted = editor.SelectedListModel!;
        Assert.Null(counted.Member);
        editor.ApplyListModel(counted, [new ListElement([("label", "\"A\"")]), new ListElement([("label", "\"B\"")])]);
        Assert.Contains("model: ListModel {", editor.CodeText);
        Assert.Equal(2, editor.SelectedListModel!.Elements.Count);
    }
}
