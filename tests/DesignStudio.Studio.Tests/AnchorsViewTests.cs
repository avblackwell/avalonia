using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class AnchorsViewTests
{
    [AvaloniaFact]
    public void TheAnchorsSectionAnchorsSidesAndResets()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        var card = editor.Document.FindByName("card")!.Id;
        editor.Select([card]);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(editor.AnchorEditor);
        Assert.True(editor.AnchorEditor!.CanAnchor);

        editor.AnchorEditor.Sides.Single(s => s.Side == AnchorSide.Left).IsAnchored = true;
        Assert.Equal("Anchor left", editor.History.UndoLabel);
        Assert.Contains("anchors.left: parent.left", editor.CodeText);
        Assert.Contains("anchors.leftMargin: 24", editor.CodeText);

        // To the header's bottom, from the target list.
        editor.AnchorEditor!.Target = "header";
        editor.AnchorEditor.Sides.Single(s => s.Side == AnchorSide.Top).IsAnchored = true;
        Assert.Contains("anchors.top: header.bottom", editor.CodeText);
        var top = editor.AnchorEditor!.Sides.Single(s => s.Side == AnchorSide.Top);
        Assert.Equal("header", top.TargetName);
        top.MarginText = "30";
        Assert.Equal(new PropValue.Number(30), editor.Document.BaseValue(card, "anchors.topMargin"));
        Assert.Equal("header", editor.AnchorEditor!.Target);

        Dispatcher.UIThread.RunJobs();
        var properties = window.GetVisualDescendants().OfType<Expander>().First(e => e.Header as string == "Anchors");
        properties.BringIntoView();
        Dispatcher.UIThread.RunJobs();
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        window.CaptureRenderedFrame()!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-anchors.png"));
#pragma warning restore CS0618

        editor.AnchorEditor!.ResetCommand.Execute(null);
        Assert.DoesNotContain("anchors.", editor.CodeText.Split("id: card")[1].Split("Text {")[0]);
        Assert.Equal(new PropValue.Number(24), editor.Document.BaseValue(card, "x"));

        editor.Select([editor.Document.RootId]);
        Assert.Null(editor.AnchorEditor);
        window.Close();
    }
}
