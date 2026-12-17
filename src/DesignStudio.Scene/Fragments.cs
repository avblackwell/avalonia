using System.Text;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene;

/// <summary>Items read from QML text, ready to insert: one subtree per top-level item, and the imports the text has
/// that the document lacks.</summary>
public sealed record Fragment(IReadOnlyList<Subtree> Subtrees, IReadOnlyList<string> Imports);

/// <summary>
/// Items copied out of one document and pasted into another, or the same, one. <see cref="ItemsQml"/> writes items as
/// QML text, the form they take on the clipboard, so they can also be pasted into a code editor or Qt Design Studio;
/// <see cref="Read"/> reads such text back, renamed so that no id clashes with one the document already uses.
/// Port of <c>qml/fragment.rs</c> and <c>clipboard.rs</c>.
/// </summary>
public static class Fragments
{
    /// <summary>The comment that marks a plain Item as a wrapper around several copied items.</summary>
    public const string SeveralItems = "// Qt Design Studio clipboard: several items";

    /// <summary>The selected items worth copying, in document order: not the root, and not an item whose ancestor is
    /// also selected, since it comes along with it.</summary>
    public static List<ItemId> Copyable(SceneDocument doc, IEnumerable<ItemId> selected)
    {
        var ids = selected.Where(id => id != doc.RootId && doc.Contains(id)).Distinct().ToList();
        var order = doc.Subtree(doc.RootId).Select(i => i.Id).ToList();
        return ids.Where(id => !ids.Any(other => other != id && doc.IsAncestorOrSelf(other, id)))
            .OrderBy(order.IndexOf).ToList();
    }

    /// <summary>Items as the text of a QML file with the document's imports: one item as itself, several inside a
    /// plain Item marked with <see cref="SeveralItems"/>.</summary>
    public static string ItemsQml(SceneDocument doc, IReadOnlyList<ItemId> ids)
    {
        if (ids.Count == 1)
            return doc.Header + Body(doc, ids[0]);
        var output = new StringBuilder(doc.Header);
        output.Append("Item {\n    ").Append(SeveralItems).Append('\n');
        foreach (var id in ids)
        {
            output.Append('\n');
            foreach (var line in Body(doc, id).TrimEnd('\n').Split('\n'))
                output.Append(line.Length > 0 ? "    " + line : "").Append('\n');
        }
        output.Append("}\n");
        return output.ToString();
    }

    /// <summary>One item and its children as an object, without imports.</summary>
    private static string Body(SceneDocument doc, ItemId id)
    {
        var items = doc.Subtree(id).Select(i => i.Clone()).ToList();
        items[0].Parent = null;
        var file = new SceneDocument(types: doc.Types);
        file.Apply(new Op.ReplaceContent(new DocumentContent(items, items[0].Id, [], null, "", "\n")));
        return QmlWriter.Write(file);
    }

    /// <summary>Reads <paramref name="text"/>, as <see cref="ItemsQml"/> writes it or any QML object, into subtrees
    /// that can go into <paramref name="doc"/>. Ids the document already uses are renamed with every reference to
    /// them in the text, and every item gets a fresh identity.</summary>
    /// <exception cref="QmlSyntaxException">The text is not QML.</exception>
    /// <exception cref="QmlLoadException">The text is QML that does not load.</exception>
    public static Fragment Read(SceneDocument doc, string text)
    {
        var declared = DeclaredIds(text);
        var renames = new Dictionary<string, string>();
        var taken = declared.ToHashSet();
        foreach (var name in declared.Where(n => doc.FindByName(n) is not null))
        {
            var stem = name.TrimEnd("0123456789".ToCharArray());
            if (stem.Length == 0)
                stem = "item";
            var fresh = stem;
            for (var n = 1; doc.FindByName(fresh) is not null || taken.Contains(fresh); n++)
                fresh = $"{stem}{n}";
            taken.Add(fresh);
            renames[name] = fresh;
        }
        text = RenameIdentifiers(text, renames);
        var parsed = QmlReader.Load(text, doc.Types);
        var several = text.Split('\n').Any(l => l.Trim() == SeveralItems);
        var tops = several ? parsed.Root.Children.ToList() : [parsed.RootId];
        // Names the document and the other pasted items use, so made-up names stay unique too.
        var used = doc.AllItems().Select(i => i.Name).ToHashSet();
        foreach (var item in parsed.AllItems().Where(i => !i.ImplicitName))
            used.Add(item.Name);
        var subtrees = new List<Subtree>();
        foreach (var top in tops)
        {
            var originals = parsed.Subtree(top).ToList();
            var map = originals.ToDictionary(i => i.Id, _ => ItemId.New());
            var items = new List<Item>();
            foreach (var original in originals)
            {
                var copy = original.WithId(map[original.Id], map);
                if (copy.ImplicitName && !used.Add(copy.Name))
                {
                    var stem = copy.Name.TrimEnd("0123456789".ToCharArray());
                    var name = stem;
                    for (var n = 1; used.Contains(name); n++)
                        name = $"{stem}{n}";
                    used.Add(name);
                    copy.Name = name;
                }
                items.Add(copy);
            }
            items[0].Parent = null;
            subtrees.Add(new Subtree(items, []));
        }
        var have = doc.Header.Split('\n').Select(l => l.Trim()).ToHashSet();
        var imports = parsed.Header.Split('\n').Select(l => l.Trim())
            .Where(l => l.StartsWith("import ", StringComparison.Ordinal) && !have.Contains(l)).ToList();
        return new Fragment(subtrees, imports);
    }

    /// <summary>The ops that insert <paramref name="fragment"/> at <paramref name="index"/> in
    /// <paramref name="parent"/>, adding its imports.</summary>
    public static List<Op> InsertOps(SceneDocument doc, Fragment fragment, ItemId parent, int index)
    {
        var ops = new List<Op>();
        if (fragment.Imports.Count > 0)
        {
            var lines = doc.Header.Split('\n').ToList();
            var at = lines.FindLastIndex(l => l.TrimStart().StartsWith("import ", StringComparison.Ordinal)) + 1;
            lines.InsertRange(at, fragment.Imports);
            ops.Add(new Op.SetHeader(string.Join('\n', lines)));
        }
        foreach (var subtree in fragment.Subtrees)
            ops.Add(new Op.InsertItem(subtree, parent, index++));
        return ops;
    }

    /// <summary>The names declared with <c>id: name</c> in <paramref name="text"/>, in order.</summary>
    private static List<string> DeclaredIds(string text)
    {
        var tokens = Tokens(text);
        var output = new List<string>();
        for (var i = 0; i + 2 < tokens.Count; i++)
            if (tokens[i].Text == "id" && tokens[i + 1].Text == ":" && IsIdent(tokens[i + 2].Text) && !output.Contains(tokens[i + 2].Text))
                output.Add(tokens[i + 2].Text);
        return output;
    }

    private static bool IsIdent(string text) => text.Length > 0 && (char.IsLetter(text[0]) || text[0] == '_');

    /// <summary><paramref name="text"/> with every identifier in <paramref name="renames"/> replaced, except after a
    /// <c>.</c> (a property of something else) or as a property name before a <c>:</c>.</summary>
    internal static string RenameIdentifiers(string text, IReadOnlyDictionary<string, string> renames)
    {
        if (renames.Count == 0)
            return text;
        var tokens = Tokens(text);
        var output = new StringBuilder();
        var copied = 0;
        for (var i = 0; i < tokens.Count; i++)
        {
            var (at, name) = tokens[i];
            if (!IsIdent(name) || !renames.TryGetValue(name, out var fresh))
                continue;
            var afterDot = i > 0 && tokens[i - 1].Text == ".";
            var isKey = i + 1 < tokens.Count && tokens[i + 1].Text == ":" && !(i > 0 && tokens[i - 1].Text == "?");
            var isIdValue = i >= 2 && tokens[i - 2].Text == "id" && tokens[i - 1].Text == ":";
            if (afterDot || (isKey && !isIdValue))
                continue;
            output.Append(text, copied, at - copied).Append(fresh);
            copied = at + name.Length;
        }
        output.Append(text, copied, text.Length - copied);
        return output.ToString();
    }

    /// <summary>Identifiers and punctuation with their offsets, skipping strings, comments, numbers and space.</summary>
    private static List<(int At, string Text)> Tokens(string text)
    {
        var output = new List<(int, string)>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n')
                    i++;
            }
            else if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < text.Length && !(text[i] == '*' && text[i + 1] == '/'))
                    i++;
                i += 2;
            }
            else if (c is '"' or '\'' or '`')
            {
                i++;
                while (i < text.Length && text[i] != c)
                    i += text[i] == '\\' ? 2 : 1;
                i++;
            }
            else if (char.IsLetter(c) || c == '_' || c == '$')
            {
                var start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '_' or '$'))
                    i++;
                output.Add((start, text[start..i]));
            }
            else if (char.IsDigit(c))
            {
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '.'))
                    i++;
            }
            else
            {
                if (!char.IsWhiteSpace(c))
                    output.Add((i, c.ToString()));
                i++;
            }
        }
        return output;
    }
}
