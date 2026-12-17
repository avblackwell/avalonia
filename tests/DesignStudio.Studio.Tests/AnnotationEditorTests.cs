using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DesignStudio.Scene;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class AnnotationEditorTests
{
    private static IEnumerable<NavigatorNode> All(IEnumerable<NavigatorNode> nodes) => nodes.SelectMany(n => All(n.Children).Prepend(n));

    [AvaloniaFact]
    public void AnnotationsAreEditedAsOneUndoStepAndSavedInTheDesignerBlock()
    {
        var editor = new EditorViewModel();
        var card = editor.Document.FindByName("card")!.Id;
        var dialog = new AnnotationEditorViewModel("card", null, now: () => 1_700_000_000);
        Assert.True(dialog.IsItem);
        dialog.Name = "Orders card";
        dialog.AddCommentCommand.Execute(null);
        dialog.Comments[0].Title = "Spacing";
        dialog.Comments[0].Author = "Ada";
        dialog.Comments[0].Text = "Line it up with the header text.\nUse 16 px.";
        dialog.AddCommentCommand.Execute(null);
        dialog.AddCommentCommand.Execute(null);
        dialog.Comments[2].RemoveCommand.Execute(null);

        var window = new AnnotationEditorWindow { DataContext = dialog };
        window.Show();
        Dispatcher.UIThread.RunJobs();
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        window.CaptureRenderedFrame()!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-annotation.png"));
#pragma warning restore CS0618
        dialog.ApplyCommand.Execute(null);
        var applied = dialog.Result!.Item!;
        // The empty second comment is dropped.
        Assert.Equal(new Comment("Spacing", "Ada", "Line it up with the header text.\nUse 16 px.", 1_700_000_000), applied.Comments.Single());

        editor.ApplyAnnotation(card, applied);
        Assert.Equal("Edit annotation", editor.History.UndoLabel);
        Assert.Contains("customId:\"Orders card\"", editor.CodeText);
        Assert.Contains(All(editor.Tree), n => n.Id == card && n.HasAnnotation && n.Annotation!.Contains("1 comment"));

        var file = new AnnotationEditorViewModel(editor.Document[editor.Document.RootId].FileAnnotation);
        Assert.True(file.IsFile);
        file.Status = ReviewStatus.InReview.Label();
        file.ApplyCommand.Execute(null);
        editor.ApplyFileAnnotation(file.Result!.File);
        Assert.Contains("globalAnnotationStatus:\"1\"", editor.CodeText);

        // An unchanged comment keeps its time.
        var again = new AnnotationEditorViewModel("card", editor.Document[card].Annotation, now: () => 5);
        Assert.Equal(1_700_000_000, again.Comments[0].Comment.Timestamp);
        again.Comments[0].Text = "Use 12 px.";
        Assert.Equal(5, again.Comments[0].Comment.Timestamp);

        editor.UndoCommand.Execute(null);
        editor.UndoCommand.Execute(null);
        Assert.Null(editor.Document[card].Annotation);
        Assert.DoesNotContain("customId", editor.CodeText);
    }
}
