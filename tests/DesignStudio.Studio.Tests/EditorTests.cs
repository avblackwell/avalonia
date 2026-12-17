using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using DesignStudio.Scene;
using DesignStudio.Studio.Controls;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class EditorTests
{
    private static string Example => Path.Combine(AppContext.BaseDirectory, "examples", "dashboard", "dashboard.qml");

    /// <summary>Where screenshots go: $SCREENSHOT_DIR, else the test output folder.</summary>
    private static string ScreenshotPath(string name) =>
        Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, name);

    private static (MainWindow Window, EditorViewModel Editor) Open(string? path = null)
    {
        var editor = new EditorViewModel();
        if (path is not null)
            editor.OpenPath(path);
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, editor);
    }

    [AvaloniaFact]
    public void TheEditorOpensTheDashboardAndDrawsIt()
    {
        var (window, editor) = Open(Example);
        Assert.Equal("Opened dashboard.qml", editor.Status);
        Assert.Equal("root", editor.Tree.Single().Name);
        editor.Select([editor.Document.FindByName("header")!.Id]);
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(ScreenshotPath("studio-dashboard.png"));
#pragma warning restore CS0618
    }

    [AvaloniaFact]
    public void AddingAnItemIsOneUndoStepAndImportsItsModule()
    {
        var (_, editor) = Open();
        var before = editor.Document.Count;
        editor.AddItem("RowLayout");
        Assert.Equal(before + 1, editor.Document.Count);
        Assert.Contains("import QtQuick.Layouts", editor.Document.Header);
        Assert.Equal("rowLayout", editor.SelectionText.Split(' ')[0]);
        editor.UndoCommand.Execute(null);
        Assert.Equal(before, editor.Document.Count);
        Assert.DoesNotContain("QtQuick.Layouts", editor.Document.Header);
    }

    [AvaloniaFact]
    public void TypingAPropertyValueSetsItOrBindsIt()
    {
        var (_, editor) = Open();
        var card = editor.Document.FindByName("card")!.Id;
        editor.Select([card]);
        var width = editor.PropertyGroups.SelectMany(g => g.Rows).Single(r => r.Name == "width");
        width.Commit("240");
        Assert.Equal(new PropValue.Number(240), editor.Document.BaseValue(card, "width"));
        width = editor.PropertyGroups.SelectMany(g => g.Rows).Single(r => r.Name == "width");
        width.Commit("parent.width / 2");
        Assert.Equal(new PropValue.Binding("parent.width / 2"), editor.Document.BaseValue(card, "width"));
        Assert.Contains("width: parent.width / 2", editor.CodeText);
    }

    [AvaloniaFact]
    public void EditingInAStateStoresAnOverride()
    {
        var (_, editor) = Open();
        editor.AddStateCommand.Execute(null);
        var state = editor.CurrentState!.Value;
        var card = editor.Document.FindByName("card")!.Id;
        editor.Select([card]);
        editor.PropertyGroups.SelectMany(g => g.Rows).Single(r => r.Name == "color").Commit("#ff0000");
        Assert.Equal(new PropValue.Color(Rgba.Rgb(0xff0000)), editor.Document.Value(card, "color", state));
        Assert.Equal(new PropValue.Color(Rgba.Rgb(0xffffff)), editor.Document.Value(card, "color"));
        Assert.Contains("PropertyChanges", editor.CodeText);
    }

    [AvaloniaFact]
    public void CodeEditsApplyOnceTheyParse()
    {
        var (_, editor) = Open();
        editor.ApplyCode(editor.CodeText.Replace("width: 180", "width: (180"));
        Assert.NotNull(editor.CodeError);
        Assert.Equal(new PropValue.Number(180), editor.Document.BaseValue(editor.Document.FindByName("card")!.Id, "width"));
        editor.ApplyCode(editor.CodeText.Replace("width: 180", "width: 300"));
        Assert.Null(editor.CodeError);
        Assert.Equal(new PropValue.Number(300), editor.Document.BaseValue(editor.Document.FindByName("card")!.Id, "width"));
        editor.UndoCommand.Execute(null);
        Assert.Equal(new PropValue.Number(180), editor.Document.BaseValue(editor.Document.FindByName("card")!.Id, "width"));
    }

    [AvaloniaFact]
    public void DraggingOnTheCanvasMovesTheItem()
    {
        var (window, editor) = Open();
        editor.Zoom = 1;
        Dispatcher.UIThread.RunJobs();
        var canvas = window.GetVisualDescendants().OfType<DesignCanvas>().Single();
        var card = editor.Document.FindByName("card")!.Id;
        var origin = canvas.TranslatePoint(new Avalonia.Point(0, 0), window)!.Value;
        // The card's label sits at (40, 96); press beside it, inside the card.
        var start = origin + new Avalonia.Point(150, 180);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Avalonia.Point(30, 20));
        window.MouseUp(start + new Avalonia.Point(30, 20), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([card], editor.Selection);
        Assert.Equal(new PropValue.Number(54), editor.Document.BaseValue(card, "x"));
        Assert.Equal(new PropValue.Number(100), editor.Document.BaseValue(card, "y"));
        editor.UndoCommand.Execute(null);
        Assert.Equal(new PropValue.Number(24), editor.Document.BaseValue(card, "x"));
    }

    [AvaloniaFact]
    public void AddingALogicHelperImportsItsModule()
    {
        var (_, editor) = Open();
        editor.AddItem("AndOperator");
        Assert.Contains("import QtQuick.Studio.LogicHelper", editor.Document.Header);
        Assert.Contains("AndOperator {", editor.CodeText);
        var helper = editor.Selection.Single();
        Assert.DoesNotContain(editor.Document[helper].Props.Keys, k => k is "x" or "y" or "width" or "height");
        Assert.Contains("onOutputChanged", editor.AvailableSignals);
    }

    [AvaloniaFact]
    public void SavingWritesQmlAndClearsDirty()
    {
        var (_, editor) = Open();
        editor.AddItem("Rectangle");
        Assert.StartsWith("● ", editor.Title);
        var path = Path.Combine(Path.GetTempPath(), $"studio-{Guid.NewGuid():N}.qml");
        editor.WriteTo(path);
        Assert.DoesNotContain("●", editor.Title);
        Assert.Contains("id: rectangle", File.ReadAllText(path));
        File.Delete(path);
    }
}

public class PlayModeTests
{
    [AvaloniaFact]
    public void PlayRoutesClicksToTheDesignAndLeavesTheFileAlone()
    {
        var editor = new EditorViewModel();
        editor.ApplyCode(editor.CodeText.Replace("text: qsTr(\"Refresh\")", "text: qsTr(\"Refresh\")\n        onClicked: { root.userName = \"Grace\"; console.log(\"refreshed\") }"));
        Assert.Null(editor.CodeError);
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        editor.TogglePlayCommand.Execute(null);
        Assert.True(editor.IsPlaying);
        var canvas = window.GetVisualDescendants().OfType<DesignCanvas>().Single();
        var origin = canvas.TranslatePoint(new Point(0, 0), window)!.Value;
        var revision = editor.Document.Revision;
        window.MouseDown(origin + new Point(40, 235), MouseButton.Left);
        window.MouseUp(origin + new Point(40, 235), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("refreshed", editor.Output);
        var title = editor.Document.FindByName("title")!.Id;
        Assert.Equal("Welcome back, Grace", editor.Session!.Layout.Text(title, "text"));
        Assert.Equal(revision, editor.Document.Revision);
        Assert.Empty(editor.Selection);
        editor.TogglePlayCommand.Execute(null);
        Assert.False(editor.IsPlaying);
    }
}

public class TransitionsViewTests
{
    [AvaloniaFact]
    public void TheTransitionsViewListsEachAnimationAsABar()
    {
        var editor = new EditorViewModel();
        editor.ApplyCode(editor.CodeText.Replace("    property string userName: \"Ada\"",
            "    property string userName: \"Ada\"\n    transitions: Transition { to: \"wide\"; NumberAnimation { target: card; property: \"width\"; duration: 300 } }"));
        Assert.Null(editor.CodeError);
        var row = editor.Transitions.Single();
        Assert.Equal("any → wide", row.Title);
        Assert.Equal(60, row.Bars.Single().Width);
    }
}

public class ConnectionsViewTests
{
    [AvaloniaFact]
    public void HandlersBindingsAndCustomPropertiesCanBeEdited()
    {
        var editor = new EditorViewModel();
        var refresh = editor.Document.FindByName("refresh")!.Id;
        editor.Select([refresh]);
        Assert.Contains("onClicked", editor.AvailableSignals);
        editor.AddHandlerCommand.Execute("onClicked");
        var handler = editor.Handlers.Single();
        handler.Code = "root.userName = \"Grace\"";
        handler.CommitCommand.Execute(null);
        Assert.Contains("onClicked: root.userName = \"Grace\"", editor.CodeText);

        editor.Select([editor.Document.RootId]);
        editor.AddCustomPropertyCommand.Execute(null);
        var custom = editor.CustomProperties.Single(c => c.Name == "property1");
        custom.Name = "speed";
        custom.Value = "1.5";
        custom.CommitCommand.Execute(null);
        Assert.Contains("property real speed: 1.5", editor.CodeText);

        editor.Select([editor.Document.FindByName("title")!.Id]);
        var binding = editor.Bindings.Single(b => b.Property == "text");
        binding.Expression = "root.userName";
        binding.CommitCommand.Execute(null);
        Assert.Contains("text: root.userName", editor.CodeText);

        editor.UndoCommand.Execute(null);
        Assert.Contains("arg(root.userName)", editor.CodeText);
    }
}

public class TransitionEditingTests
{
    [AvaloniaFact]
    public void TransitionsAreAddedAndEditedAsOneStepEach()
    {
        var editor = new EditorViewModel();
        editor.AddStateCommand.Execute(null);
        var card = editor.Document.FindByName("card")!.Id;
        editor.Select([card]);
        editor.PropertyGroups.SelectMany(g => g.Rows).Single(r => r.Name == "width").Commit("300");
        editor.AddTransitionCommand.Execute(null);
        var row = editor.Transitions.Single();
        Assert.True(row.Editable);
        Assert.Equal("any → any", row.Title);
        var bar = row.Bars.Single();
        Assert.Equal("card · width", bar.Label);
        Assert.Contains("PropertyAnimation {", editor.CodeText);

        var state = editor.Document.States[0].Name;
        editor.Transitions.Single().To = state;
        editor.Transitions.Single().Bars.Single().DurationText = "400";
        editor.Transitions.Single().Bars.Single().DelayText = "100";
        editor.Transitions.Single().Bars.Single().Easing = "OutBack";
        editor.Transitions.Single().Reversible = true;
        var spec = TransitionSpec.Read(editor.Document.Root).Single();
        Assert.Equal(("*", state, true), (spec.From, spec.To, spec.Reversible));
        var anim = spec.Animations.Single();
        Assert.Equal((100.0, 400.0, "OutBack"), (anim.Delay, anim.Duration, anim.Easing));
        Assert.Equal(100 * TransitionBarViewModel.Scale, editor.Transitions.Single().Bars.Single().Offset.Left);

        editor.UndoCommand.Execute(null);
        Assert.False(TransitionSpec.Read(editor.Document.Root).Single().Reversible);
        editor.DeleteTransitionCommand.Execute(editor.Transitions.Single());
        Assert.Empty(editor.Transitions);
        Assert.DoesNotContain("transitions", editor.CodeText);
    }
}

public class SignalConnectionTests
{
    [AvaloniaFact]
    public void ConnectionsAreAddedEditedAndRemoved()
    {
        var editor = new EditorViewModel();
        var refresh = editor.Document.FindByName("refresh")!.Id;
        editor.Select([refresh]);
        Assert.Empty(editor.SignalConnectionRows);
        editor.AddSignalConnectionCommand.Execute(null);
        var row = Assert.Single(editor.SignalConnectionRows);
        Assert.Equal("refresh", row.Target);
        Assert.Equal("onClicked", row.Handlers.Single().Signal);
        Assert.Contains("Connections {", editor.CodeText);
        Assert.Contains("function onClicked() {", editor.CodeText);

        var handler = editor.SignalConnectionRows.Single().Handlers.Single();
        handler.Code = "root.userName = \"Grace\"";
        handler.CommitCommand.Execute(null);
        Assert.Contains("        root.userName = \"Grace\"", editor.CodeText);
        editor.SignalConnectionRows.Single().AddHandlerCommand.Execute("onPressed");
        Assert.Equal(["onClicked", "onPressed"], editor.SignalConnectionRows.Single().Handlers.Select(h => h.Signal));

        // It runs in Play mode.
        editor.TogglePlayCommand.Execute(null);
        var session = editor.Session!;
        var r = session.Layout.SceneRect(refresh);
        session.Click(r.X + 5, r.Y + 5);
        Assert.Equal("Grace", session.Layout.Text(session.Document.RootId, "userName"));
        editor.TogglePlayCommand.Execute(null);

        editor.SignalConnectionRows.Single().RemoveCommand.Execute(null);
        Assert.Empty(editor.SignalConnectionRows);
        Assert.DoesNotContain("Connections {", editor.CodeText);
        editor.UndoCommand.Execute(null);
        Assert.Single(editor.SignalConnectionRows);
    }
}
