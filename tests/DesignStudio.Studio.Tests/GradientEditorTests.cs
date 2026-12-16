using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DesignStudio.Scene;
using DesignStudio.Studio.Controls;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class GradientEditorTests
{
    [AvaloniaFact]
    public void GradientSectionAddsStopsDragsAndPicksColorsAsSingleUndoSteps()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        editor.AddItem("Rectangle");
        var id = editor.Selection.Single();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(editor.GradientEditor);
        Assert.False(editor.GradientEditor!.HasGradient);
        editor.GradientEditor.AddGradientCommand.Execute(null);
        Assert.Equal("Add gradient", editor.History.UndoLabel);
        Assert.Equal(2, GradientSpec.Of(editor.Document[id])!.Stops.Count);

        editor.GradientEditor!.ApplyPresetCommand.Execute("Dusk");
        Assert.Equal(3, GradientSpec.Of(editor.Document[id])!.Stops.Count);

        // A click on the bar adds a stop there, with the color the gradient has there, and selects it.
        editor.GradientEditor!.AddStopAt(0.25);
        var gradient = GradientSpec.Of(editor.Document[id])!;
        Assert.Equal([0, 0.25, 0.5, 1], gradient.Stops.Select(s => s.Position));
        Assert.Equal(0.25, editor.GradientEditor!.Selected!.Value.Position);

        // Dragging the stop past another and picking its color are one undo step each.
        editor.GradientEditor.DragStop(editor.GradientEditor.SelectedStop, 0.6);
        editor.GradientEditor.DragStop(editor.GradientEditor.SelectedStop, 0.7);
        editor.GradientEditor.Finish();
        Assert.Equal("Move gradient stop", editor.History.UndoLabel);
        Assert.Equal([0, 0.5, 0.7, 1], GradientSpec.Of(editor.Document[id])!.Stops.Select(s => s.Position));
        Assert.Equal(0.7, editor.GradientEditor!.Selected!.Value.Position);

        editor.GradientEditor.SelectedColor = Color.Parse("#ff2d9cdb");
        editor.GradientEditor.SelectedColor = Color.Parse("#ff27ae60");
        editor.GradientEditor.Finish();
        Assert.Equal("Set gradient stop color", editor.History.UndoLabel);
        Assert.Equal(Rgba.Parse("#27ae60"), GradientSpec.Of(editor.Document[id])!.Stops[2].Color);

        editor.GradientEditor!.Horizontal = true;
        Assert.True(GradientSpec.Of(editor.Document[id])!.Horizontal);
        Dispatcher.UIThread.RunJobs();

        var bar = window.GetVisualDescendants().OfType<GradientBar>().Single();
        Assert.True(bar.Bounds.Width > 50);
        bar.FindAncestorOfType<ScrollViewer>()!.ScrollToEnd();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, bar.StopAt(new Point(bar.XAt(0.7), bar.Bounds.Height - 6)));

#pragma warning disable CS0618 // The default PNG encoding is what we want.
        window.CaptureRenderedFrame()!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-gradient.png"));
#pragma warning restore CS0618

        editor.UndoCommand.Execute(null);
        editor.UndoCommand.Execute(null);
        Assert.NotEqual(Rgba.Parse("#27ae60"), GradientSpec.Of(editor.Document[id])!.Stops[2].Color);
        editor.GradientEditor!.DeleteStopCommand.Execute(null);
        Assert.Equal(3, GradientSpec.Of(editor.Document[id])!.Stops.Count);
        editor.GradientEditor!.RemoveGradientCommand.Execute(null);
        Assert.Null(GradientSpec.Of(editor.Document[id]));
        window.Close();
    }
}
