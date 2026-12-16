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
}
