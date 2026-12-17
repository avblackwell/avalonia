using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DesignStudio.Scene;
using DesignStudio.Scene.Projects;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public sealed class ProjectTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ds-studio-{Guid.NewGuid():N}");

    public ProjectTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [AvaloniaFact]
    public void NewProjectOpensItsScreenAndComponentsAndAssetsFollowTheFolder()
    {
        var editor = new EditorViewModel();
        editor.CreateProject(new ProjectSpec("Demo", _dir, 1080, 1920, ProjectPreset.Swipe));
        Assert.Equal("Created Demo", editor.Status);
        Assert.EndsWith("Screen01.ui.qml", editor.FilePath);
        Assert.NotNull(editor.Document.FindByName("swipeView"));
        // App.qml, which shows the screen, is the folder's only other component.
        Assert.Equal(["App"], editor.Components.Single(g => g.Name == Components.Group).Components.Select(c => c.TypeName));

        // A custom button made with New File is a component of the screen's folder.
        var content = Path.GetDirectoryName(editor.FilePath)!;
        editor.CreateFile(FileTemplate.CustomButton, "BigButton", content);
        Assert.EndsWith("BigButton.qml", editor.FilePath);
        editor.OpenPath(Path.Combine(_dir, "Demo", "Demo.qmlproject"));
        Assert.EndsWith("Screen01.ui.qml", editor.FilePath);
        var mine = editor.Components.Single(g => g.Name == Components.Group);
        Assert.Equal(["App", "BigButton"], mine.Components.Select(c => c.TypeName).Order());
        editor.AddItem("BigButton");
        var button = editor.Document[editor.Selection.Single()];
        Assert.Equal("BigButton", button.TypeName);
        // No import is added for a component of the same folder.
        Assert.DoesNotContain("import \n", editor.Document.Header + "\n");

        // Assets: a picture added to the project becomes an Image at its size.
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 64, 0, 0, 0, 32, 8, 6, 0, 0, 0 };
        File.WriteAllBytes(Path.Combine(content, "images", "logo.png"), png);
        editor.RefreshAssets();
        var logo = editor.Assets.Single(a => a.Name == "logo.png");
        editor.AssetFilter = "nothing like it";
        Assert.Empty(editor.Assets);
        editor.AssetFilter = "";
        editor.AddAsset(logo);
        var image = editor.Document[editor.Selection.Single()];
        Assert.Equal(new PropValue.Url("images/logo.png"), image.Props["source"]);
        Assert.Equal(new PropValue.Number(64), image.Props["width"]);

        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-project.png"));
#pragma warning restore CS0618
        window.Close();
    }

    [AvaloniaFact]
    public void WelcomeListsRecentProjectsAndOpensThem()
    {
        var recentFile = Path.Combine(_dir, "settings", "recent.json");
        var editor = new EditorViewModel();
        editor.UseRecentFile(recentFile);
        editor.ShowWelcome = true;
        editor.CreateProject(new ProjectSpec("Alpha", _dir, 800, 600, ProjectPreset.Launcher));
        Assert.False(editor.ShowWelcome);
        var project = Path.Combine(_dir, "Alpha", "Alpha.qmlproject");
        Assert.Equal([project], editor.Recent.Select(r => r.Path));
        Assert.Equal("Alpha", editor.Recent[0].Name);

        // The list is kept for the next start.
        var next = new EditorViewModel();
        next.UseRecentFile(recentFile);
        Assert.Equal([project], next.Recent.Select(r => r.Path));
        next.ShowWelcome = true;
        var window = new MainWindow { DataContext = next, Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-welcome.png"));
#pragma warning restore CS0618
        next.OpenRecent(next.Recent[0]);
        Assert.EndsWith("Screen01.ui.qml", next.FilePath);
        Assert.False(next.ShowWelcome);
        next.OpenExample(next.Examples[1]);
        Assert.Null(next.FilePath);
        window.Close();
    }

    [AvaloniaFact]
    public void TheIssuesViewFollowsEdits()
    {
        var editor = new EditorViewModel();
        Assert.Empty(editor.Issues);
        Assert.Equal("", editor.IssuesText);
        editor.ApplyCode("import QtQuick\n\nRectangle {\n    id: root\n    width: nothing\n    Canvas { }\n}\n");
        Assert.Equal(["root.width: nothing is not defined.", "Canvas in root is not a type the editor knows, so it is kept as code and the 2D view does not draw it."],
            editor.Issues.Select(i => i.Message));
        Assert.Equal("1 error, 1 warning", editor.IssuesText);
        editor.UndoCommand.Execute(null);
        Assert.Empty(editor.Issues);
    }
}
