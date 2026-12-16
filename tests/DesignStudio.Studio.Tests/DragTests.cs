using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DesignStudio.Scene;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class DragTests
{
    private static (MainWindow Window, EditorViewModel Editor) Open()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, editor);
    }

    private static void Drag(MainWindow window, Thumb thumb, double dx)
    {
        var center = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), window)!.Value;
        window.MouseDown(center, MouseButton.Left);
        for (var i = 1; i <= 4; i++)
        {
            window.MouseMove(center + new Vector(dx * i / 4, 0), RawInputModifiers.LeftMouseButton);
            Dispatcher.UIThread.RunJobs();
        }
        window.MouseUp(center + new Vector(dx, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Dock.Model.Core.IDockable? Find(Dock.Model.Core.IDockable dockable, string id)
    {
        if (dockable.Id == id)
            return dockable;
        if (dockable is Dock.Model.Core.IDock dock && dock.VisibleDockables is { } children)
            foreach (var child in children)
                if (Find(child, id) is { } found)
                    return found;
        return null;
    }

    [AvaloniaFact]
    public void DraggingAKeyframeMovesItToAnotherFrame()
    {
        var (window, editor) = Open();
        var dock = window.GetVisualDescendants().OfType<Dock.Avalonia.Controls.DockControl>().First();
        var timeline = Find(dock.Layout!, "Timeline")!;
        ((Dock.Model.Core.IDock)timeline.Owner!).ActiveDockable = timeline;
        editor.AddTimelineCommand.Execute(null);
        editor.Select([editor.Document.FindByName("card")!.Id]);
        editor.PropertyToKey = "x";
        editor.CurrentFrame = 0;
        editor.AddKeyframeCommand.Execute(null);
        editor.CurrentFrame = 500;
        editor.AddKeyframeCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        var key = editor.Tracks.Single().Keys[1];
        var thumb = window.GetVisualDescendants().OfType<Thumb>().Single(t => t.DataContext == key);
        // The track is 600 px for 1000 frames: 120 px is 200 frames.
        Drag(window, thumb, 120);
        Assert.Equal([0.0, 700], editor.Tracks.Single().Keys.Select(k => k.Frame));
        Assert.Equal(700, editor.SelectedKeyframe?.Frame);
        Assert.Contains("frame: 700", editor.CodeText);
        editor.UndoCommand.Execute(null);
        Assert.Equal([0.0, 500], editor.Tracks.Single().Keys.Select(k => k.Frame));
    }

    [AvaloniaFact]
    public void DraggingATransitionBarSetsItsDelayAndItsEndItsDuration()
    {
        var (_, editor) = Open();
        editor.AddStateCommand.Execute(null);
        var card = editor.Document.FindByName("card")!.Id;
        editor.Select([card]);
        editor.PropertyGroups.SelectMany(g => g.Rows).Single(r => r.Name == "width").Commit("300");
        editor.AddTransitionCommand.Execute(null);
        var bar = editor.Transitions.Single().Bars.Single();
        var duration = bar.Duration;
        // 1 px is 5 ms; steps of 10 ms.
        bar.DragBy(20.5, end: false);
        bar.EndDrag();
        bar = editor.Transitions.Single().Bars.Single();
        Assert.Equal(100, bar.Delay);
        Assert.Equal(duration, bar.Duration);
        bar.DragBy(-10, end: true);
        bar.EndDrag();
        bar = editor.Transitions.Single().Bars.Single();
        Assert.Equal(duration - 50, bar.Duration);
        // A drag that changes nothing makes no edit.
        var code = editor.CodeText;
        bar.DragBy(0.4, end: false);
        bar.EndDrag();
        Assert.Equal(code, editor.CodeText);
    }
}
