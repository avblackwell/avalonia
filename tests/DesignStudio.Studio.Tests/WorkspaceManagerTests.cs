using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public sealed class WorkspaceManagerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ds-workspaces-{Guid.NewGuid():N}");

    public WorkspaceManagerTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [AvaloniaFact]
    public void TheManagerRenamesDuplicatesExportsAndImportsWorkspaces()
    {
        var editor = new EditorViewModel();
        editor.UseWorkspaceFile(Path.Combine(_dir, "workspaces.json"));
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var manager = new WorkspaceManagerViewModel(editor);
        Assert.Equal(["Design", "Animation", "Code", "Basic"], manager.Rows.Select(r => r.Name));
        Assert.Equal("built-in · current", manager.Selected!.Detail);
        Assert.False(manager.CanEdit);
        Assert.False(manager.RenameCommand.CanExecute(null));

        manager.DuplicateCommand.Execute(null);
        Assert.Equal("Design copy", manager.Selected!.Name);
        Assert.True(manager.CanEdit);
        manager.Name = "Review";
        manager.RenameCommand.Execute(null);
        Assert.Equal("Renamed to Review", manager.Message);
        manager.NewCommand.Execute(null);
        Assert.Equal("Workspace", manager.Selected!.Name);
        manager.Name = "review";
        manager.RenameCommand.Execute(null);
        Assert.Equal("That name is empty or already used.", manager.Message);
        // The View menu lists them.
        Assert.Equal(["Design", "Animation", "Code", "Basic", "Review", "Workspace"], editor.WorkspaceChoices.Select(c => c.Name));

        manager.Selected = manager.Rows.Single(r => r.Name == "Review");
        manager.SwitchCommand.Execute(null);
        Assert.Equal("Review", editor.CurrentWorkspace);
        var file = Path.Combine(_dir, "Review.json");
        manager.ExportTo(file);
        Assert.StartsWith("Exported to", manager.Message);

        // Another editor imports it, renamed when the name is taken.
        var other = new EditorViewModel();
        other.UseWorkspaceFile(Path.Combine(_dir, "other.json"));
        var importer = new WorkspaceManagerViewModel(other);
        importer.ImportFrom(file);
        importer.ImportFrom(file);
        Assert.Equal(["Review", "Review 2"], importer.Rows.Skip(4).Select(r => r.Name));
        File.WriteAllText(Path.Combine(_dir, "bad.json"), "{ \"nope\": 1 }");
        importer.ImportFrom(Path.Combine(_dir, "bad.json"));
        Assert.StartsWith("Could not import: bad.json is not a workspace", importer.Message);

        // Deleting the current one goes back to the one before it.
        manager.Selected = manager.Rows.Single(r => r.Name == "Review");
        manager.DeleteCommand.Execute(null);
        Assert.Equal("Deleted Review", manager.Message);
        Assert.Equal("Basic", editor.CurrentWorkspace);
        manager.Selected = manager.Rows[0];
        Assert.False(manager.DeleteCommand.CanExecute(null));

        var dialog = new WorkspaceManagerWindow { DataContext = manager };
        dialog.Show(window);
        Dispatcher.UIThread.RunJobs();
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        dialog.CaptureRenderedFrame()!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-workspace-manager.png"));
#pragma warning restore CS0618
        dialog.Close();
        window.Close();
    }
}
