using System.Text;

namespace DesignStudio.Scene.Qml;

/// <summary>
/// Qt Design Studio's trailing Designer block, where editor-only data lives:
/// <code>
/// /*##^##
/// Designer {
///     D{i:0;autoSize:true;height:480;width:640}D{i:2;locked:true}
/// }
/// ##^##*/
/// </code>
/// Each <c>D{i:N;...}</c> entry belongs to the Nth item in depth-first order, the root being 0.
/// The editor reads and writes <c>locked</c> and <c>invisible</c>, and keeps every other key and
/// entry as it was. Ported from the Rust editor's <c>qml/designer.rs</c>.
/// </summary>
internal static class Designer
{
    private const string Open = "/*##^##";
    private const string Close = "##^##*/";
    private static readonly string[] Managed = ["locked", "invisible", "customId", "annotation", "globalAnnotation", "globalAnnotationStatus"];

    /// <summary>The block's entries in <paramref name="footer"/>: item index to its key and raw value pairs.</summary>
    public static SortedDictionary<int, List<(string Key, string Value)>>? Read(string footer)
    {
        var start = footer.IndexOf(Open, StringComparison.Ordinal);
        var end = start < 0 ? -1 : footer.IndexOf(Close, start, StringComparison.Ordinal);
        if (start < 0 || end < 0)
            return null;
        var body = footer[(start + Open.Length)..end];
        var entries = new SortedDictionary<int, List<(string, string)>>();
        var pos = 0;
        while ((pos = body.IndexOf("D{", pos, StringComparison.Ordinal)) >= 0)
        {
            var close = EntryEnd(body, pos + 2);
            if (close < 0)
                break;
            var pairs = SplitOutsideQuotes(body[(pos + 2)..close], ';')
                .Select(p => p.Trim())
                .Where(p => p.Length > 0)
                .Select(p => p.IndexOf(':') is var colon and > 0 ? (p[..colon].Trim(), p[(colon + 1)..].Trim()) : (p, ""))
                .ToList();
            if (pairs.FirstOrDefault(p => p.Item1 == "i").Item2 is { } index && int.TryParse(index, out var i))
                entries[i] = pairs.Where(p => p.Item1 != "i").ToList();
            pos = close + 1;
        }
        return entries;
    }

    /// <summary>Applies the block's flags to the items, by depth-first index.</summary>
    public static void Apply(SceneDocument doc, string footer)
    {
        if (Read(footer) is not { } entries)
            return;
        var items = doc.AllItems().ToList();
        foreach (var (index, pairs) in entries)
        {
            if (index >= items.Count)
                continue;
            bool Flag(string key) => pairs.Any(p => p.Key == key && p.Value == "true");
            string? Get(string key) => pairs.Where(p => p.Key == key).Select(p => Annotations.Unquote(p.Value)).FirstOrDefault();
            var item = items[index];
            item.Editor = new EditorFlags(Locked: Flag("locked"), Hidden: Flag("invisible"));
            var annotation = new Annotation(Get("customId") ?? "", Get("annotation") is { } a ? Annotations.CommentsFromString(a) : []);
            item.Annotation = annotation.IsEmpty ? null : annotation;
            if (index == 0)
            {
                var file = new FileAnnotation(Get("globalAnnotation") is { } g ? Annotations.CommentsFromString(g) : [],
                    int.TryParse(Get("globalAnnotationStatus")?.Trim(), out var code) && Enum.IsDefined((ReviewStatus)code) ? (ReviewStatus)code : null);
                item.FileAnnotation = file.IsEmpty ? null : file;
            }
        }
    }

    /// <summary>The footer with the block updated to the items' current flags. Unchanged flags leave it as it was.</summary>
    public static string Write(SceneDocument doc, string footer)
    {
        var existing = Read(footer);
        var entries = new SortedDictionary<int, List<(string Key, string Value)>>();
        if (existing is not null)
            foreach (var (i, pairs) in existing)
                entries[i] = pairs.Where(p => !Managed.Contains(p.Key)).ToList();
        var index = 0;
        foreach (var item in doc.AllItems())
        {
            var flags = new List<(string, string)>();
            if (item.Editor.Locked)
                flags.Add(("locked", "true"));
            if (item.Editor.Hidden)
                flags.Add(("invisible", "true"));
            if (item.Annotation is { } annotation)
            {
                if (annotation.Name.Trim().Length > 0)
                    flags.Add(("customId", Annotations.Quote(annotation.Name.Trim())));
                if (annotation.Comments.Count > 0)
                    flags.Add(("annotation", Annotations.Quote(Annotations.CommentsToString(annotation.Comments))));
            }
            if (index == 0 && item.FileAnnotation is { } file)
            {
                if (file.Comments.Count > 0)
                    flags.Add(("globalAnnotation", Annotations.Quote(Annotations.CommentsToString(file.Comments))));
                if (file.Status is { } status)
                    flags.Add(("globalAnnotationStatus", Annotations.Quote(((int)status).ToString())));
            }
            if (flags.Count > 0)
            {
                if (!entries.TryGetValue(index, out var pairs))
                    entries[index] = pairs = [];
                pairs.AddRange(flags);
            }
            index++;
        }
        foreach (var empty in entries.Where(e => e.Value.Count == 0).Select(e => e.Key).ToList())
            if (existing is null || !existing.ContainsKey(empty) || existing[empty].Count > 0)
                entries.Remove(empty);

        if (existing is not null && Same(existing, entries))
            return footer;
        var block = entries.Count == 0 ? "" : Format(entries);
        if (existing is null)
            return block.Length == 0 ? footer : $"{footer.TrimEnd('\n')}\n\n{block}\n";
        var start = footer.IndexOf(Open, StringComparison.Ordinal);
        var end = footer.IndexOf(Close, start, StringComparison.Ordinal) + Close.Length;
        return footer[..start] + block + footer[end..];
    }

    private static bool Same(SortedDictionary<int, List<(string Key, string Value)>> a, SortedDictionary<int, List<(string Key, string Value)>> b) =>
        a.Count == b.Count && a.All(e => b.TryGetValue(e.Key, out var other)
            && e.Value.OrderBy(p => p.Key).SequenceEqual(other.OrderBy(p => p.Key)));

    private static string Format(SortedDictionary<int, List<(string Key, string Value)>> entries)
    {
        var sb = new StringBuilder($"{Open}\nDesigner {{\n    ");
        foreach (var (i, pairs) in entries)
        {
            sb.Append("D{i:").Append(i);
            foreach (var (key, value) in pairs.OrderBy(p => p.Key, StringComparer.Ordinal))
                sb.Append(';').Append(key).Append(':').Append(value);
            sb.Append('}');
        }
        return sb.Append($"\n}}\n{Close}").ToString();
    }

    private static int EntryEnd(string text, int from)
    {
        var (quoted, escaped) = (false, false);
        for (var i = from; i < text.Length; i++)
        {
            var c = text[i];
            if (escaped)
                escaped = false;
            else if (c == '\\' && quoted)
                escaped = true;
            else if (c == '"')
                quoted = !quoted;
            else if (c == '}' && !quoted)
                return i;
        }
        return -1;
    }

    private static List<string> SplitOutsideQuotes(string text, char sep)
    {
        var parts = new List<string>();
        var (start, quoted, escaped) = (0, false, false);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (escaped)
                escaped = false;
            else if (c == '\\' && quoted)
                escaped = true;
            else if (c == '"')
                quoted = !quoted;
            else if (c == sep && !quoted)
            {
                parts.Add(text[start..i]);
                start = i + 1;
            }
        }
        parts.Add(text[start..]);
        return parts;
    }
}
