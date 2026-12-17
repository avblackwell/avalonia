using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

/// <summary>What the Annotation Editor applied: an item's annotation, or the file's.</summary>
public sealed record AnnotationResult(Annotation? Item, FileAnnotation? File);

/// <summary>
/// The Annotation Editor: an item's annotation (a name and comments) or the file's (comments and a review status).
/// Applying is one undo step. Port of <c>annotation_editor.rs</c>.
/// </summary>
public sealed partial class AnnotationEditorViewModel : ObservableObject
{
    private readonly Func<long> _now;

    public AnnotationEditorViewModel(string itemName, Annotation? annotation, Func<long>? now = null)
    {
        _now = now ?? (() => DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        IsFile = false;
        Title = $"Annotation of {itemName}";
        Name = annotation?.Name ?? "";
        foreach (var comment in annotation?.Comments ?? [])
            Comments.Add(new CommentViewModel(this, comment));
    }

    public AnnotationEditorViewModel(FileAnnotation? annotation, Func<long>? now = null)
    {
        _now = now ?? (() => DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        IsFile = true;
        Title = "File Annotation";
        Status = annotation?.Status is { } s ? StatusChoices[(int)s + 1] : StatusChoices[0];
        foreach (var comment in annotation?.Comments ?? [])
            Comments.Add(new CommentViewModel(this, comment));
    }

    public string Title { get; }
    public bool IsFile { get; }
    public bool IsItem => !IsFile;

    /// <summary>The item's name in the annotation, Qt Design Studio's custom id.</summary>
    [ObservableProperty]
    public partial string Name { get; set; } = "";

    public static IReadOnlyList<string> StatusChoices { get; } =
        ["No status", .. Enum.GetValues<ReviewStatus>().Select(s => s.Label())];

    [ObservableProperty]
    public partial string Status { get; set; } = "No status";

    public ObservableCollection<CommentViewModel> Comments { get; } = [];

    public AnnotationResult? Result { get; private set; }

    public event EventHandler? Done;

    [RelayCommand]
    private void AddComment() => Comments.Add(new CommentViewModel(this, new Comment("", Environment.UserName, "", _now())));

    internal void Remove(CommentViewModel comment) => Comments.Remove(comment);

    /// <summary>The comments, with the time of each one that changed.</summary>
    private List<Comment> Typed() => Comments
        .Select(c => c.Comment)
        .Where(c => c.Title.Trim().Length > 0 || c.Text.Trim().Length > 0)
        .ToList();

    [RelayCommand]
    private void Apply()
    {
        var comments = Typed();
        Result = IsFile
            ? new AnnotationResult(null, new FileAnnotation(comments, StatusChoices.ToList().IndexOf(Status) is var i and > 0 ? (ReviewStatus)(i - 1) : null))
            : new AnnotationResult(new Annotation(Name.Trim(), comments), null);
        Done?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        Done?.Invoke(this, EventArgs.Empty);
    }

    internal long Now() => _now();
}

public sealed partial class CommentViewModel : ObservableObject
{
    private readonly AnnotationEditorViewModel _editor;
    private readonly Comment _read;

    public CommentViewModel(AnnotationEditorViewModel editor, Comment comment)
    {
        _editor = editor;
        _read = comment;
        Title = comment.Title;
        Author = comment.Author;
        Text = comment.Text;
    }

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial string Author { get; set; }

    [ObservableProperty]
    public partial string Text { get; set; }

    /// <summary>When the comment was last edited, as the dialog shows it.</summary>
    public string When => _read.Timestamp > 0 ? DateTimeOffset.FromUnixTimeSeconds(_read.Timestamp).ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "";

    /// <summary>The comment as typed; one that changed is stamped with the time.</summary>
    public Comment Comment
    {
        get
        {
            var typed = new Comment(Title.Trim(), Author.Trim(), Text.TrimEnd(), _read.Timestamp);
            return typed == _read ? _read : typed with { Timestamp = _editor.Now() };
        }
    }

    [RelayCommand]
    private void Remove() => _editor.Remove(this);
}
