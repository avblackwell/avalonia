using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DesignStudio.Scene;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class ActionBuilderTests
{
    [AvaloniaFact]
    public void TheActionBuilderWritesAHandler()
    {
        var editor = new EditorViewModel();
        var refresh = editor.Document.FindByName("refresh")!.Id;
        editor.Select([refresh]);
        editor.AddHandlerCommand.Execute("onClicked");
        var handler = editor.Handlers.Single();
        // The new handler's console.log opens in the builder.
        Assert.True(handler.IsVisual);
        Assert.Equal(4, handler.Action!.Kind);
        Assert.Contains("title", handler.Choices.ItemNames);

        handler.Action.Kind = 3;
        handler.Action.Target = "title";
        Assert.Contains("text", handler.Action.Properties);
        handler.Action.Property = "text";
        handler.Action.Value = "\"Refreshed\"";
        Assert.Equal("title.text = \"Refreshed\"", handler.Code);

        handler.AddConditionCommand.Execute(null);
        var condition = handler.Conditions.Single();
        condition.Left = "root.userName";
        condition.CompareIndex = 1;
        condition.Right = "\"\"";
        handler.ToggleElseCommand.Execute(null);
        handler.Otherwise!.Message = "no user";
        Assert.Equal("if (root.userName !== \"\") {\n    title.text = \"Refreshed\"\n} else {\n    console.log(\"no user\")\n}", handler.Code);
        handler.CommitCommand.Execute(null);
        Assert.Contains("title.text = \"Refreshed\"", editor.CodeText);

        // Read back, it opens in the builder again.
        var again = editor.Handlers.Single();
        Assert.True(again.IsVisual);
        Assert.Equal("root.userName", again.Conditions.Single().Left);
        Assert.Equal("no user", again.Otherwise!.Message);

        // Code it cannot show stays code, and says why when asked for the builder.
        again.IsVisual = false;
        again.Code = "for (let i = 0; i < 3; i++) console.log(i)";
        again.IsVisual = true;
        Assert.False(again.IsVisual);
        Assert.NotNull(again.BuilderError);
    }

    [AvaloniaFact]
    public void TheBuilderShowsInTheConnectionsView()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var dock = window.GetVisualDescendants().OfType<Dock.Avalonia.Controls.DockControl>().First();
        var connections = Find(dock.Layout!, "Connections")!;
        ((Dock.Model.Core.IDock)connections.Owner!).ActiveDockable = connections;
        editor.Select([editor.Document.FindByName("refresh")!.Id]);
        editor.AddHandlerCommand.Execute("onClicked");
        var handler = editor.Handlers.Single();
        handler.Action!.Kind = 2;
        handler.Action.Target = "root";
        handler.AddConditionCommand.Execute(null);
        handler.CommitCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.NotEmpty(window.GetVisualDescendants().OfType<HandlerEditor>());
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        window.CaptureRenderedFrame()!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-actions.png"));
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
