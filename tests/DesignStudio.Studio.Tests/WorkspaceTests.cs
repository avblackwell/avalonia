using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DesignStudio.Studio.Services;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class WorkspaceTests
{
    [Fact]
    public void WorkspacesAreKeptInTheirFile()
    {
        var file = Path.Combine(Path.GetTempPath(), $"workspaces-{Guid.NewGuid():N}.json");
        try
        {
            var workspaces = new Workspaces(file);
            Assert.Equal(Workspaces.Presets, workspaces.List.Select(w => w.Name));
            Assert.Equal("Design", workspaces.Current.Name);
            var animation = WorkspaceLayout.Preset("Animation");
            var mine = workspaces.Create("Mine", animation);
            Assert.False(workspaces.Rename(0, "Other"));
            Assert.False(workspaces.Rename(mine, "design"));
            Assert.True(workspaces.Rename(mine, "Wide timeline"));
            Assert.Equal("Design 2", workspaces.UniqueName("Design"));

            var again = new Workspaces(file);
            Assert.Equal("Wide timeline", again.Current.Name);
            Assert.Equal(["Timeline", "Curves", "Transitions", "States", "Connections", "Issues", "Translations", "DesignTokens", "Debugger", "Performance"], again.Current.Layout.Groups["StatesDock"].Views);
            Assert.False(again.Delete(0));
            Assert.True(again.Delete(again.CurrentIndex));
            Assert.Equal(4, new Workspaces(file).List.Count);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void EveryPresetHoldsEachViewOnce()
    {
        foreach (var name in Workspaces.Presets)
        {
            var layout = WorkspaceLayout.Preset(name);
            var views = layout.Groups.Values.SelectMany(g => g.Views).ToList();
            Assert.Equal(WorkspaceLayout.AllViews.Order(), views.Order());
        }
    }

    [AvaloniaFact]
    public void SwitchingWorkspacesMovesTheViews()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var host = (IWorkspaceHost)window;
        Assert.Equal("Design", editor.CurrentWorkspace);
        Assert.Equal(WorkspaceLayout.Preset("Design").Groups["StatesDock"].Views, host.CaptureLayout().Groups["StatesDock"].Views);

        editor.SwitchWorkspaceCommand.Execute("Animation");
        Dispatcher.UIThread.RunJobs();
        var layout = host.CaptureLayout();
        Assert.Equal("Timeline", layout.Groups["StatesDock"].Active);
        Assert.Empty(layout.Groups["LibraryDock"].Views);
        Save(window, "workspace-animation.png");

        editor.SwitchWorkspaceCommand.Execute("Basic");
        Dispatcher.UIThread.RunJobs();
        layout = host.CaptureLayout();
        Assert.Empty(layout.Groups["StatesDock"].Views);
        Assert.Contains("Timeline", layout.Groups["ViewsDock"].Views);
        Save(window, "workspace-basic.png");

        editor.SaveWorkspaceAsCommand.Execute("Mine");
        Assert.Equal("Mine", editor.CurrentWorkspace);
        Assert.True(editor.DeleteWorkspaceCommand.CanExecute(null));
        editor.SwitchWorkspaceCommand.Execute("Design");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(WorkspaceLayout.Preset("Design").Groups["StatesDock"].Views, host.CaptureLayout().Groups["StatesDock"].Views);
        Assert.False(editor.DeleteWorkspaceCommand.CanExecute(null));
        // The canvas still draws after the views moved twice.
        Save(window, "workspace-design.png");
    }

    [Fact]
    public void TheLayoutLockIsKeptInTheFile()
    {
        var file = Path.Combine(Path.GetTempPath(), $"workspaces-{Guid.NewGuid():N}.json");
        try
        {
            var workspaces = new Workspaces(file);
            Assert.False(workspaces.Locked);
            workspaces.SetLocked(true);
            Assert.True(new Workspaces(file).Locked);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [AvaloniaFact]
    public void LockingTheLayoutStopsViewsMovingAndResizing()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var root = window.FindControl<Dock.Avalonia.Controls.DockControl>("Docking")!.Layout!;
        var navigator = Find(root, "Navigator")!;
        var timeline = Find(root, "Timeline")!;
        var splitters = All(root).OfType<Dock.Model.Controls.IProportionalDockSplitter>().ToList();
        Assert.NotEmpty(splitters);
        Assert.True(navigator.CanDrag);
        var timelineCloses = timeline.CanClose;

        editor.LayoutLocked = true;
        Assert.True(editor.WorkspaceStore.Locked);
        Assert.False(navigator.CanDrag);
        Assert.False(navigator.CanFloat);
        Assert.False(timeline.CanClose);
        Assert.All(splitters, s => Assert.False(s.CanResize));
        // Switching workspaces keeps the lock.
        editor.SwitchWorkspaceCommand.Execute("Animation");
        Dispatcher.UIThread.RunJobs();
        Assert.False(Find(root, "Timeline")!.CanDrag);
        Save(window, "workspace-locked.png");

        editor.LayoutLocked = false;
        Assert.True(navigator.CanDrag);
        Assert.Equal(timelineCloses, timeline.CanClose);
        Assert.All(splitters, s => Assert.True(s.CanResize));
    }

    private static IEnumerable<Dock.Model.Core.IDockable> All(Dock.Model.Core.IDockable dockable)
    {
        yield return dockable;
        if (dockable is Dock.Model.Core.IDock { VisibleDockables: { } children })
            foreach (var child in children.SelectMany(All))
                yield return child;
    }

    private static Dock.Model.Core.IDockable? Find(Dock.Model.Core.IDockable root, string id) =>
        All(root).FirstOrDefault(d => d.Id == id);

    private static void Save(MainWindow window, string name)
    {
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, name));
#pragma warning restore CS0618
    }
}
