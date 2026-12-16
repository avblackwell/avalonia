using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DesignStudio.Scene;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class TimelineEditorTests
{
    private static (MainWindow Window, EditorViewModel Editor) Open()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, editor);
    }

    private static double X(EditorViewModel editor, ItemId id)
    {
        Dispatcher.UIThread.RunJobs();
        return editor.LayoutProvider!()!.Geometry(id).X;
    }

    [AvaloniaFact]
    public void KeyframesAddedInTheTimelineViewAnimateTheCanvas()
    {
        var (_, editor) = Open();
        Assert.Empty(editor.TimelineNames);
        editor.AddTimelineCommand.Execute(null);
        Assert.Equal(["timeline"], editor.TimelineNames);
        Assert.Equal("timeline", editor.CurrentTimeline);
        Assert.Contains("import QtQuick.Timeline 1.0", editor.Document.Header);
        Assert.Contains("Timeline {", editor.CodeText);

        var card = editor.Document.FindByName("card")!.Id;
        var startX = editor.Document.BaseValue(card, "x") is PropValue.Number n ? n.Value : 0;
        editor.Select([card]);
        Assert.Contains("x", editor.KeyableProperties);
        editor.PropertyToKey = "x";
        editor.CurrentFrame = 0;
        editor.AddKeyframeCommand.Execute(null);
        var track = Assert.Single(editor.Tracks);
        Assert.Equal("card.x", track.Label);

        // With Record on, typing a value keys it at the current frame and leaves the design's value alone.
        editor.Recording = true;
        editor.CurrentFrame = 500;
        editor.PropertyGroups.SelectMany(g => g.Rows).Single(r => r.Name == "x").Commit("200");
        Assert.Equal(2, editor.Tracks.Single().Keys.Count);
        Assert.Equal(new PropValue.Number(startX), editor.Document.BaseValue(card, "x"));
        Assert.Equal(200, X(editor, card));
        editor.CurrentFrame = 250;
        Assert.Equal((startX + 200) / 2, X(editor, card));

        // A drag records too, as one step.
        editor.CurrentFrame = 1000;
        editor.BeginGesture("Move");
        editor.UpdateGesture([(card, "x", 300)]);
        editor.UpdateGesture([(card, "x", 320)]);
        editor.EndGesture(true);
        Assert.Equal([0.0, 500, 1000], editor.Tracks.Single().Keys.Select(k => k.Frame));
        Assert.Equal(320, X(editor, card));

        // Easing and removal of the selected keyframe.
        editor.SelectKeyframeCommand.Execute(editor.Tracks.Single().Keys[1]);
        Assert.Equal(500, editor.CurrentFrame);
        editor.SelectedEasing = "InOutQuad";
        Assert.Equal("InOutQuad", editor.SelectedKeyframe?.Easing);
        Assert.Contains("easing.type: Easing.InOutQuad", editor.CodeText);
        editor.RemoveKeyframeCommand.Execute(null);
        Assert.Equal(2, editor.Tracks.Single().Keys.Count);

        editor.UndoCommand.Execute(null);
        editor.UndoCommand.Execute(null);
        editor.UndoCommand.Execute(null);
        Assert.Equal(2, editor.Tracks.Single().Keys.Count);
        editor.CurrentFrame = 500;
        Assert.Equal(200, X(editor, card));
    }

    [AvaloniaFact]
    public void TheFrameRangeIsEditable()
    {
        var (_, editor) = Open();
        editor.AddTimelineCommand.Execute(null);
        editor.EndFrameText = "250";
        Assert.Equal(250, editor.EndFrame);
        Assert.Contains("endFrame: 250", editor.CodeText);
        editor.EndFrameText = "-5";
        Assert.Equal(250, editor.EndFrame);
        editor.RemoveTimelineCommand.Execute(null);
        Assert.Empty(editor.TimelineNames);
        Assert.False(editor.HasTimeline);
    }
}

public class TimelineScreenshotTests
{
    [AvaloniaFact]
    public void TheIntroExampleShowsInTheTimelineView()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "examples", "timeline", "intro.qml");
        Assert.Equal(File.ReadAllText(path), DesignStudio.Scene.Qml.QmlWriter.Write(DesignStudio.Scene.Qml.QmlReader.Load(File.ReadAllText(path))));
        var editor = new EditorViewModel();
        editor.OpenPath(path);
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(5, editor.Tracks.Count);
        // Show the Timeline view in place of States.
        var dock = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Dock.Avalonia.Controls.DockControl>().First();
        var timeline = Find(dock.Layout!, "Timeline")!;
        ((Dock.Model.Core.IDock)timeline.Owner!).ActiveDockable = timeline;
        editor.Select([editor.Document.FindByName("logo")!.Id]);
        editor.SelectKeyframeCommand.Execute(editor.Tracks[0].Keys[1]);
        editor.CurrentFrame = 450;
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-timeline.png"));
#pragma warning restore CS0618
    }

    [AvaloniaFact]
    public void TheTransitionsViewEditsTransitions()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        editor.AddStateCommand.Execute(null);
        var card = editor.Document.FindByName("card")!.Id;
        editor.Select([card]);
        editor.PropertyGroups.SelectMany(g => g.Rows).Single(r => r.Name == "width").Commit("300");
        editor.PropertyGroups.SelectMany(g => g.Rows).Single(r => r.Name == "color").Commit("#2d9cdb");
        editor.AddTransitionCommand.Execute(null);
        editor.Transitions.Single().Bars[1].DelayText = "150";
        editor.Transitions.Single().Bars[1].Easing = "OutCubic";
        var dock = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<Dock.Avalonia.Controls.DockControl>().First();
        var view = Find(dock.Layout!, "Transitions")!;
        ((Dock.Model.Core.IDock)view.Owner!).ActiveDockable = view;
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-transitions.png"));
#pragma warning restore CS0618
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
}
