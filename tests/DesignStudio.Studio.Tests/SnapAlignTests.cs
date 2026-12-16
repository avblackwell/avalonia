using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Studio.Controls;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class SnapAlignTests
{
    private static (MainWindow Window, EditorViewModel Editor, DesignCanvas Canvas, Point Origin) Open()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        editor.Zoom = 1;
        Dispatcher.UIThread.RunJobs();
        var canvas = window.GetVisualDescendants().OfType<DesignCanvas>().Single();
        return (window, editor, canvas, canvas.TranslatePoint(new Point(0, 0), window)!.Value);
    }

    private static double X(EditorViewModel editor, string name) =>
        editor.Document.BaseValue(editor.Document.FindByName(name)!.Id, "x") is PropValue.Number n ? n.Value : double.NaN;

    [AvaloniaFact]
    public void MovingSnapsToTheParentsPaddingUnlessCtrlIsHeld()
    {
        var (window, editor, _, origin) = Open();
        var card = editor.Document.FindByName("card")!.Id;
        var refresh = editor.Document.FindByName("refresh")!.Id;
        editor.Select([card, refresh]);
        Assert.True(editor.CanArrange);
        Dispatcher.UIThread.RunJobs();

        // Both start at x 24: 12 to the left puts them 2 px from the padding line at 10.
        var start = origin + new Point(150, 180);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(-6, 0));
        window.MouseMove(start + new Point(-12, 0));
        Dispatcher.UIThread.RunJobs();
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        window.CaptureRenderedFrame()!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-snap.png"));
#pragma warning restore CS0618
        window.MouseUp(start + new Point(-12, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(10, X(editor, "card"));
        Assert.Equal(10, X(editor, "refresh"));
        Assert.Equal("Move", editor.History.UndoLabel);
        editor.UndoCommand.Execute(null);
        Assert.Equal(24, X(editor, "card"));

        // Ctrl skips snapping.
        start = origin + new Point(150, 180);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(-12, 0), RawInputModifiers.Control);
        window.MouseUp(start + new Point(-12, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(12, X(editor, "card"));
        editor.UndoCommand.Execute(null);

        // So does turning Snap off.
        editor.Snapping = false;
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(-12, 0));
        window.MouseUp(start + new Point(-12, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(12, X(editor, "card"));
        window.Close();
    }

    [AvaloniaFact]
    public void SnappingWithAnchorsAnchorsTheMovedItem()
    {
        var (window, editor, _, origin) = Open();
        var card = editor.Document.FindByName("card")!.Id;
        editor.Select([card]);
        editor.SnapAnchors = true;
        Dispatcher.UIThread.RunJobs();
        var start = origin + new Point(150, 180);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(-6, 0));
        window.MouseMove(start + new Point(-12, 0));
        window.MouseUp(start + new Point(-12, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new PropValue.Binding("parent.left"), editor.Document.BaseValue(card, "anchors.left"));
        Assert.Equal(new PropValue.Number(10), editor.Document.BaseValue(card, "anchors.leftMargin"));
        // The anchor places it, so x goes; it stays where it was dropped.
        Assert.Null(editor.Document.BaseValue(card, "x"));
        Assert.Equal(10, ((Func<SceneLayout>)(() => window.GetVisualDescendants().OfType<DesignCanvas>().Single().Layout!))().Geometry(card).X);
        Assert.Contains("anchors.left: parent.left", editor.CodeText);
        // One undo takes back the move and the anchor.
        Assert.Equal("Move", editor.History.UndoLabel);
        editor.UndoCommand.Execute(null);
        Assert.Null(editor.Document.BaseValue(card, "anchors.left"));
        Assert.Equal(24, X(editor, "card"));
        window.Close();
    }

    [AvaloniaFact]
    public void AlignAndDistributeAreOneUndoStepEach()
    {
        var (window, editor, _, _) = Open();
        var card = editor.Document.FindByName("card")!.Id;
        var refresh = editor.Document.FindByName("refresh")!.Id;
        editor.Select([card, refresh]);

        editor.AlignCommand.Execute(AlignEdge.Right);
        Assert.Equal("Align right edges", editor.History.UndoLabel);
        var layout = editor.LayoutProvider!()!;
        Assert.Equal(layout.SceneRect(card).Right, layout.SceneRect(refresh).Right, 1);

        editor.AlignTarget = AlignTo.Root;
        editor.AlignCommand.Execute(AlignEdge.HorizontalCenter);
        layout = editor.LayoutProvider!()!;
        var root = layout.SceneRect(editor.Document.RootId);
        Assert.Equal(root.Width / 2, layout.SceneRect(card).X + layout.SceneRect(card).Width / 2, 1);

        editor.DistributeGap = "8";
        editor.DistributeSpacingCommand.Execute("Vertical");
        layout = editor.LayoutProvider!()!;
        Assert.Equal(layout.SceneRect(card).Bottom + 8, layout.SceneRect(refresh).Y, 1);

        editor.UndoCommand.Execute(null);
        editor.UndoCommand.Execute(null);
        editor.UndoCommand.Execute(null);
        Assert.Equal(24, X(editor, "card"));
        Assert.Equal(24, X(editor, "refresh"));
        window.Close();
    }

    [AvaloniaFact]
    public void TheRotationHandleTurnsTheItemAndAltSnapsTo45Degrees()
    {
        var (window, editor, _, origin) = Open();
        var card = editor.Document.FindByName("card")!.Id;
        editor.Select([card]);
        Dispatcher.UIThread.RunJobs();
        // The card is at (24, 80), 180 by 120: its knob is 22 px above the top edge's middle, and its center at (114, 140).
        var knob = origin + new Point(114, 80 - 22);
        window.MouseDown(knob, MouseButton.Left);
        window.MouseMove(origin + new Point(200, 130), RawInputModifiers.Alt);
        window.MouseUp(origin + new Point(200, 130), MouseButton.Left, RawInputModifiers.Alt);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Rotate", editor.History.UndoLabel);
        Assert.Equal(new PropValue.Number(90), editor.Document.BaseValue(card, "rotation"));
        // Without Alt, a tenth of a degree.
        window.MouseDown(knob, MouseButton.Left);
        window.MouseMove(origin + new Point(124, 58));
        window.MouseUp(origin + new Point(124, 58), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.Document.BaseValue(card, "rotation") is PropValue.Number { Value: > 90 and < 120 });
        window.Close();
    }
}
