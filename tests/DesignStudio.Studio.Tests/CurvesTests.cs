using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DesignStudio.Scene;
using DesignStudio.Studio.Controls;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class CurvesTests
{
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

    private static (MainWindow Window, EditorViewModel Editor, CurvesGraph Graph) OpenIntro()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "examples", "timeline", "intro.qml");
        var editor = new EditorViewModel();
        editor.OpenPath(path);
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var dock = window.GetVisualDescendants().OfType<Dock.Avalonia.Controls.DockControl>().First();
        var curves = Find(dock.Layout!, "Curves")!;
        ((Dock.Model.Core.IDock)curves.Owner!).ActiveDockable = curves;
        Dispatcher.UIThread.RunJobs();
        var graph = window.GetVisualDescendants().OfType<CurvesGraph>().Single();
        return (window, editor, graph);
    }

    [AvaloniaFact]
    public void TheCurvesViewListsNumberTracksAndEditsKeyframes()
    {
        var (window, editor, graph) = OpenIntro();
        Assert.NotEmpty(editor.CurveTracks);
        var track = editor.CurveTracks[0];
        var group = editor.CurvesTimeline!.Group(track.Target, track.Property)!;
        var key = group.Keyframes[1];

        // Click a keyframe to select it, drag it to another frame.
        var at = graph.ToScreen(key.Frame, EditorViewModel.CurveValue(group, key.Frame)!.Value);
        var hit = graph.HitTest(at);
        Assert.Equal((track.Target, track.Property, key.Frame, 0), hit);
        var to = graph.ToScreen(key.Frame + 100, EditorViewModel.CurveValue(group, key.Frame)!.Value);
        var origin = graph.TranslatePoint(new Point(0, 0), window)!.Value;
        window.MouseDown(origin + at, MouseButton.Left);
        window.MouseMove(origin + to, RawInputModifiers.LeftMouseButton);
        window.MouseUp(origin + to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        var moved = editor.CurvesTimeline!.Group(track.Target, track.Property)!;
        Assert.Contains(moved.Keyframes, k => Math.Abs(k.Frame - (key.Frame + 100)) <= 2);
        Assert.NotNull(editor.SelectedKeyframe);

        // The spline into it gets handles; Linear straightens it.
        editor.SplineIntoKeyframeCommand.Execute(null);
        var selected = editor.SelectedKeyframe!;
        Assert.Equal((0.42, 0.0, 0.58, 1.0), EditorViewModel.SplineInto(editor.CurvesTimeline!.Group(track.Target, track.Property)!, selected.Frame));
        editor.SetSplineInto(track.Target, track.Property, selected.Frame, 0.1, 0.9, 0.2, 1);
        Assert.Contains("easing.bezierCurve: [0.1, 0.9, 0.2, 1, 1, 1]", editor.CodeText);
        editor.LinearIntoKeyframeCommand.Execute(null);
        Assert.Equal("Linear", editor.SelectedKeyframe!.Easing);

        // A locked curve takes no edits; hidden curves are not drawn.
        track = editor.CurveTracks[0];
        track.IsLocked = true;
        var code = editor.CodeText;
        editor.MoveCurveKeyframe(track.Target, track.Property, editor.SelectedKeyframe!.Frame, 10, 10);
        Assert.Equal(code, editor.CodeText);
        track.IsShown = false;
        Assert.DoesNotContain(editor.ShownCurves(), c => c.Group.Target == track.Target && c.Group.Property == track.Property);
        track.IsLocked = false;
        track.IsShown = true;

        // A double-click on a curve adds a keyframe there, keeping the curve's value.
        group = editor.CurvesTimeline!.Group(track.Target, track.Property)!;
        var frame = (group.Keyframes[0].Frame + group.Keyframes[1].Frame) / 2;
        var value = EditorViewModel.CurveValue(group, Math.Round(frame))!.Value;
        editor.AddCurveKeyframe(track.Target, track.Property, frame);
        var added = editor.CurvesTimeline!.Group(track.Target, track.Property)!;
        Assert.Equal(group.Keyframes.Count + 1, added.Keyframes.Count);
        Assert.Equal(value, EditorViewModel.CurveValue(added, Math.Round(frame))!.Value, 1);

#pragma warning disable CS0618 // The default PNG encoding is what we want.
        window.CaptureRenderedFrame()!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-curves.png"));
#pragma warning restore CS0618
    }
}
