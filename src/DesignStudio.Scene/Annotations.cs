namespace DesignStudio.Scene;

/// <summary>One comment of an annotation; <see cref="Timestamp"/> is seconds since the Unix epoch when it was last
/// edited.</summary>
public sealed record Comment(string Title, string Author, string Text, long Timestamp);

/// <summary>An item's annotation: a free-form name (Qt Design Studio's custom id) and review comments.</summary>
public sealed record Annotation(string Name, IReadOnlyList<Comment> Comments)
{
    public bool IsEmpty => Name.Trim().Length == 0 && Comments.Count == 0;

    public bool Equals(Annotation? other) => other is not null && Name == other.Name && Comments.SequenceEqual(other.Comments);

    public override int GetHashCode() => HashCode.Combine(Name, Comments.Count);
}

/// <summary>Where the design in a file stands in review; the numbers are Qt Design Studio's codes.</summary>
public enum ReviewStatus { InProgress = 0, InReview = 1, Done = 2 }

/// <summary>The annotation of the whole file: comments and a review status.</summary>
public sealed record FileAnnotation(IReadOnlyList<Comment> Comments, ReviewStatus? Status)
{
    public bool IsEmpty => Comments.Count == 0 && Status is null;

    public bool Equals(FileAnnotation? other) => other is not null && Status == other.Status && Comments.SequenceEqual(other.Comments);

    public override int GetHashCode() => HashCode.Combine(Status, Comments.Count);
}

/// <summary>
/// Annotations, stored in the file's Designer block the way Qt Design Studio stores them: an item's name is its
/// <c>customId</c> and its comments its <c>annotation</c>; the file's are the root's <c>globalAnnotation</c> and
/// <c>globalAnnotationStatus</c>. Comments are one string: the count, then each comment's title, author, text and
/// timestamp, joined by <c> //;;// </c>. Port of <c>scene::annotation</c>.
/// </summary>
public static class Annotations
{
    private const string Separator = " //;;// ";

    public static string Label(this ReviewStatus status) => status switch
    {
        ReviewStatus.InProgress => "In Progress",
        ReviewStatus.InReview => "In Review",
        _ => "Done",
    };

    public static string CommentsToString(IReadOnlyList<Comment> comments) =>
        string.Join(Separator, new[] { comments.Count.ToString() }
            .Concat(comments.SelectMany(c => new[] { c.Title, c.Author, c.Text, c.Timestamp.ToString() })));

    /// <summary>The comments in an annotation string; none when it is malformed.</summary>
    public static List<Comment> CommentsFromString(string text)
    {
        var parts = text.Split(Separator);
        if (!int.TryParse(parts[0].Trim(), out var count) || count == 0 || parts.Length != 1 + count * 4)
            return [];
        return parts.Skip(1).Chunk(4)
            .Select(c => new Comment(c[0], c[1], c[2], long.TryParse(c[3].Trim(), out var t) ? t : 0)).ToList();
    }

    /// <summary>A Designer block value: quoted, escaped, and with no <c>*/</c> to end the block early.</summary>
    internal static string Quote(string text)
    {
        var output = new System.Text.StringBuilder("\"");
        foreach (var c in text)
            output.Append(c switch
            {
                '\\' => "\\\\",
                '"' => "\\\"",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                _ => c.ToString(),
            });
        return output.Append('"').ToString().Replace("*/", "*\\/");
    }

    internal static string Unquote(string raw)
    {
        raw = raw.Trim();
        if (raw.Length < 2 || raw[0] != '"' || raw[^1] != '"')
            return raw;
        var inner = raw[1..^1].Replace("*\\/", "*/");
        var output = new System.Text.StringBuilder();
        for (var i = 0; i < inner.Length; i++)
        {
            if (inner[i] != '\\' || i + 1 >= inner.Length)
            {
                output.Append(inner[i]);
                continue;
            }
            output.Append(inner[++i] switch { 'n' => '\n', 'r' => '\r', 't' => '\t', var c => c });
        }
        return output.ToString();
    }
}
