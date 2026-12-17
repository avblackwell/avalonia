using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class FileTabTests
{
    private sealed class Answers(bool? answer) : IFileDialogs
    {
        public int Asked { get; private set; }
        public Task<string?> OpenAsync() => Task.FromResult<string?>(null);
        public Task<string?> SaveAsync(string suggestedName) => Task.FromResult<string?>(null);
        public Task<DesignStudio.Scene.Projects.ProjectSpec?> NewProjectAsync(DesignStudio.Scene.Projects.ProjectPreset preset = default) => Task.FromResult<DesignStudio.Scene.Projects.ProjectSpec?>(null);
        public Task<(DesignStudio.Scene.Projects.FileTemplate Template, string Name)?> NewFileAsync() => Task.FromResult<(DesignStudio.Scene.Projects.FileTemplate, string)?>(null);
        public Task<IReadOnlyList<string>> PickFilesAsync() => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<string?> EditEasingAsync(string easing, string title) => Task.FromResult<string?>(null);
        public Task<bool?> AskSaveAsync(string name)
        {
            Asked++;
            return Task.FromResult(answer);
        }
    }

    [AvaloniaFact]
    public void OpenFilesAreTabsThatKeepTheirOwnState()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"ds-tabs-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var a = Path.Combine(dir, "A.qml");
            var b = Path.Combine(dir, "B.qml");
            File.WriteAllText(a, "import QtQuick\n\nRectangle {\n    id: rootA\n    width: 200\n    height: 100\n    Rectangle { id: boxA; width: 10; height: 10 }\n}\n");
            File.WriteAllText(b, "import QtQuick\n\nRectangle {\n    id: rootB\n    width: 300\n    height: 100\n}\n");
            var dialogs = new Answers(null);
            var editor = new EditorViewModel();
            var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
            window.Show();
            // The window answers dialogs itself; these tests answer Cancel.
            editor.Dialogs = dialogs;

            // The untitled sample nobody changed gives way to the first file opened.
            editor.OpenPath(a);
            Assert.Single(editor.Tabs);
            var boxA = editor.Document.FindByName("boxA")!.Id;
            editor.Select([boxA]);
            editor.DeleteCommand.Execute(null);
            Assert.True(editor.ActiveTab!.IsDirty);

            // A second file opens beside it, with its own history.
            editor.OpenPath(b);
            Assert.Equal(["A.qml", "B.qml"], editor.Tabs.Select(t => t.Name));
            Assert.Equal("rootB", editor.Document[editor.Document.RootId].Name);
            Assert.False(editor.UndoCommand.CanExecute(null));
            Dispatcher.UIThread.RunJobs();
            Save(window, "studio-tabs.png");

            // Back on A: its change and undo are still there; opening A again only brings its tab forward.
            editor.SwitchTabCommand.Execute(editor.Tabs[0]);
            Assert.Null(editor.Document.FindByName("boxA"));
            Assert.True(editor.UndoCommand.CanExecute(null));
            editor.OpenPath(b);
            Assert.Equal(2, editor.Tabs.Count);
            Assert.Equal("B.qml", editor.ActiveTab!.Name);

            // Closing A with changes asks first; Cancel keeps it.
            editor.CloseTabCommand.Execute(editor.Tabs[0]);
            Assert.Equal(1, dialogs.Asked);
            Assert.Equal(2, editor.Tabs.Count);
            // Closing the clean front tab shows the other.
            editor.CloseTabCommand.Execute(editor.ActiveTab);
            Assert.Equal("A.qml", Assert.Single(editor.Tabs).Name);
            Assert.True(editor.ActiveTab.IsActive);
            Assert.Null(editor.Document.FindByName("boxA"));
            window.Close();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void Save(MainWindow window, string name)
    {
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
#pragma warning disable CS0618
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, name));
#pragma warning restore CS0618
    }
}
