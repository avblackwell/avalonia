using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DesignStudio.Player;
using DesignStudio.Runtime;
using DesignStudio.Scene;
using DesignStudio.Scene.Projects;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Studio.Tests;

public class ControlTests
{
    private static string Gallery => Path.Combine(AppContext.BaseDirectory, "examples", "controls", "gallery.qml");

    [AvaloniaFact]
    public void TheGalleryDrawsInEveryStyle()
    {
        var doc = QmlReader.Load(File.ReadAllText(Gallery));
        // Every control is a type the editor knows.
        Assert.All(doc.AllItems(), item => Assert.Empty(item.Preserved));
        Assert.Equal(File.ReadAllText(Gallery), QmlWriter.Write(doc));
        foreach (var style in Enum.GetValues<ControlStyle>())
        {
            var view = new SceneView { Document = doc, ControlStyle = style };
            var window = new Window { Content = view, Width = 760, Height = 560 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
#pragma warning disable CS0618 // The default PNG encoding is what we want.
            frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, $"controls-{style.ToString().ToLowerInvariant()}.png"));
#pragma warning restore CS0618
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ControlsTakeQtsBasicSizes()
    {
        var doc = QmlReader.Load(File.ReadAllText(Gallery));
        var layout = new Scene.Eval.SceneLayout(doc, null, new ScriptRuntime(), new AvaloniaMetrics(new ImageCache()));
        Assert.Equal(100, layout.Geometry(doc.FindByName("button")!.Id).Width);
        Assert.Equal(new Scene.Vec2(140, 40), Size(layout, doc, "spinBox"));
        Assert.Equal(new Scene.Vec2(60, 60), Size(layout, doc, "busy"));
        // Tabs share their bar.
        Assert.Equal(new Scene.Rect(400.0 / 3, 0, 400.0 / 3, 40), layout.Geometry(doc.FindByName("tab2")!.Id));
    }

    private static Scene.Vec2 Size(Scene.Eval.SceneLayout layout, SceneDocument doc, string name)
    {
        var r = layout.Geometry(doc.FindByName(name)!.Id);
        return new Scene.Vec2(r.Width, r.Height);
    }
}

public class ShapeTests
{
    [AvaloniaFact]
    public void StudioComponentsShapesDraw()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "examples", "controls", "shapes.qml");
        var doc = QmlReader.Load(File.ReadAllText(path));
        Assert.All(doc.AllItems(), item => Assert.Empty(item.Preserved));
        Assert.Equal(File.ReadAllText(path), QmlWriter.Write(doc));
        var window = new Window { Content = new SceneView { Document = doc }, Width = 700, Height = 380 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "shapes.png"));
#pragma warning restore CS0618
        window.Close();
    }
}

public class ViewRenderTests
{
    [AvaloniaFact]
    public void TheViewsExampleDraws()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "examples", "controls", "views.qml");
        var doc = QmlReader.Load(File.ReadAllText(path));
        Assert.Equal(File.ReadAllText(path), QmlWriter.Write(doc));
        var window = new Window { Content = new SceneView { Document = doc }, Width = 640, Height = 360 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "views.png"));
#pragma warning restore CS0618
        window.Close();
    }
}

public class PopupRenderTests
{
    private static void Save(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, name));
#pragma warning restore CS0618
    }

    [AvaloniaFact]
    public void ThePopupsExampleOpensADialogAndAMenu()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "examples", "controls", "popups.qml");
        var doc = QmlReader.Load(File.ReadAllText(path));
        Assert.Equal(File.ReadAllText(path), QmlWriter.Write(doc));
        Assert.DoesNotContain(Diagnostics.Check(doc), d => d.Severity == Severity.Error);
        var view = new SceneView { Document = doc };
        var window = new Window { Content = view, Width = 640, Height = 360 };
        window.Show();
        view.Session = view.StartSession(doc);
        var session = view.Session;
        var running = session.Document;

        session.Hover(40, 40);
        session.Click(40, 40);
        Assert.Equal([running.FindByName("confirm")!.Id], session.OpenPopups());
        Save(window, "popups-dialog.png");

        session.KeyDown(PlaySession.QtKeys.Escape, null);
        session.Click(150, 40);
        Assert.Equal([running.FindByName("menu")!.Id], session.OpenPopups());
        Save(window, "popups-menu.png");

        session.Click(150, 40);
        session.Click(270, 40);
        Assert.Equal([running.FindByName("drawer")!.Id], session.OpenPopups());
        Save(window, "popups-drawer.png");
        window.Close();
    }
}

public class PlayExampleRenderTests
{
    private static (Window Window, SceneView View, SceneDocument Doc) Open(string file, int width, int height)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "examples", "controls", file);
        var doc = QmlReader.Load(File.ReadAllText(path));
        Assert.Equal(File.ReadAllText(path), QmlWriter.Write(doc));
        Assert.DoesNotContain(Diagnostics.Check(doc), d => d.Severity == Severity.Error);
        var view = new SceneView { Document = doc };
        var window = new Window { Content = view, Width = width, Height = height };
        window.Show();
        view.Session = view.StartSession(doc);
        return (window, view, doc);
    }

    private static void Save(Window window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, name));
#pragma warning restore CS0618
    }

    [AvaloniaFact]
    public void TheStackExamplePushesAPage()
    {
        var (window, view, _) = Open("stack.qml", 360, 480);
        var session = view.Session!;
        Assert.Equal("Depth: 1", session.Layout.Text(session.Document[session.Document.RootId].Children.Last(), "text"));
        Assert.True(session.Click(60, 125));
        Assert.Empty(session.Runtime.Output);
        Assert.Equal("Depth: 2", session.Layout.Text(session.Document[session.Document.RootId].Children.Last(), "text"));
        Save(window, "play-stack.png");
        window.Close();
    }

    [AvaloniaFact]
    public void TheScrollingAndAnimationExamplesRun()
    {
        var (window, view, _) = Open("scrolling.qml", 520, 360);
        var session = view.Session!;
        Assert.True(session.Wheel(100, 100, 0, -360));
        session.Click(300, 40);
        session.Advance(200);
        Assert.Empty(session.Runtime.Output);
        Save(window, "play-scrolling.png");
        window.Close();

        (window, view, _) = Open("animations.qml", 520, 300);
        session = view.Session!;
        session.Advance(450);
        session.Click(380, 100);
        session.Advance(100);
        var card = session.Document.FindByName("card")!.Id;
        Assert.InRange(session.Layout.Number(card, "scale", 1), 1.05, 1.08);
        Assert.DoesNotContain(session.Runtime.Output, m => m.Level == "error");
        Save(window, "play-animations.png");
        window.Close();
    }
}

public class PlaceholderRenderTests
{
    [AvaloniaFact]
    public void TheEditorShowsDummyData()
    {
        var editor = new DesignStudio.Studio.ViewModels.EditorViewModel();
        editor.OpenPath(Path.Combine(AppContext.BaseDirectory, "examples", "placeholder", "contacts.qml"));
        Assert.Contains("people", editor.Document.Types.Placeholders.Models.Select(m => m.Name));
        var window = new DesignStudio.Studio.Views.MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-placeholder.png"));
#pragma warning restore CS0618
        window.Close();
    }
}
