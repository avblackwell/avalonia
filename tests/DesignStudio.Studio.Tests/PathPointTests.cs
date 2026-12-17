using Avalonia;
using Avalonia.Controls;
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

public class PathPointTests
{
    private const string Design = """
        import QtQuick

        Rectangle {
            id: root
            width: 400
            height: 300
            PathView {
                id: wheel
                x: 20
                y: 20
                width: 300
                height: 200
                model: 4
                delegate: Rectangle { width: 20; height: 20; color: "tomato" }
                path: Path {
                    startX: 20
                    startY: 100
                    PathQuad { x: 280; y: 100; controlX: 150; controlY: 0 }
                }
            }
        }
        """;

    [Fact]
    public void HandlesAreThePathsPointsAndControls()
    {
        var path = new ViewPath(0, 0, [new PathSegment.Line(10, 0), new PathSegment.Cubic(20, 20, 12, 0, 20, 8)]);
        Assert.Equal([(new Vec2(0, 0), false), (new Vec2(10, 0), false), (new Vec2(20, 20), false), (new Vec2(12, 0), true), (new Vec2(20, 8), true)],
            path.Handles());
        var moved = path.WithHandle(4, new Vec2(30, 9));
        Assert.Equal(new PathSegment.Cubic(20, 20, 12, 0, 30, 9), moved.Segments[1]);
        Assert.Equal(new Vec2(5, 5), path.WithHandle(0, new Vec2(5, 5)).Handles()[0].At);
        Assert.Equal(2, path.Ties().Count());
    }

    [AvaloniaFact]
    public void DraggingAPathPointReshapesThePathAsOneUndoStep()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        editor.Zoom = 1;
        editor.ApplyCode(Design);
        Dispatcher.UIThread.RunJobs();
        var wheel = editor.Document.FindByName("wheel")!.Id;
        editor.Select([wheel]);
        Dispatcher.UIThread.RunJobs();
        var canvas = window.GetVisualDescendants().OfType<DesignCanvas>().Single();
        var origin = canvas.TranslatePoint(new Point(0, 0), window)!.Value;
        Assert.NotNull(editor.SelectedViewPath);
        Save(window, "studio-path-points.png");

        // The quad's control at (150, 0) in the view, which sits at (20, 20).
        var control = origin + new Point(170, 20);
        window.MouseDown(control, MouseButton.Left);
        window.MouseMove(control + new Point(5, 20));
        window.MouseMove(control + new Point(10, 40));
        window.MouseUp(control + new Point(10, 40), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Edit path", editor.History.UndoLabel);
        var path = ViewPath.Of(editor.Document[wheel])!;
        Assert.Equal(new PathSegment.Quad(280, 100, 160, 40), path.Segments.Single());
        Assert.Equal(wheel, Assert.Single(editor.Selection));
        Assert.Contains("PathQuad { x: 280; y: 100; controlX: 160; controlY: 40 }", editor.CodeText);

        editor.UndoCommand.Execute(null);
        Assert.Equal(new PathSegment.Quad(280, 100, 150, 0), ViewPath.Of(editor.Document[wheel])!.Segments.Single());
        window.Close();
    }

    private static void Save(Window window, string name)
    {
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
#pragma warning disable CS0618
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, name));
#pragma warning restore CS0618
    }
}
