using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Projects;

/// <summary>A ListModel from <c>dummydata/</c>: the name a view's <c>model</c> uses and its elements.</summary>
public sealed record PlaceholderModel(string Name, IReadOnlyList<ListElement> Elements);

/// <summary>
/// Placeholder data, so a design renders without its real backend, as Qt Design Studio reads it: each
/// <c>dummydata/&lt;name&gt;.qml</c> is an object named <c>&lt;name&gt;</c>, often a ListModel a view's <c>model</c>
/// names; and <c>dummydata/context/&lt;file&gt;.qml</c>, a <c>DummyContextObject</c>, gives the root's missing
/// <c>parent</c>, such as its width and height. The project's <c>dummydata</c> folder is read, then the file's own,
/// which wins.
/// </summary>
public sealed record PlaceholderData(
    IReadOnlyList<PlaceholderModel> Models,
    IReadOnlyList<Singleton> Objects,
    IReadOnlyList<(string Prop, string Source)> Parent,
    IReadOnlyList<string> Sources)
{
    public const string Folder = "dummydata";

    public static PlaceholderData Empty { get; } = new([], [], [], []);

    /// <summary>The root's stand-in parent size from the context file, when it sets one.</summary>
    public Vec2? ParentSize =>
        Number("width") is { } w && Number("height") is { } h ? new Vec2(w, h) : null;

    private double? Number(string prop) =>
        Parent.LastOrDefault(p => p.Prop == prop).Source is { } source && Views.Literal(source) is double d ? d : null;

    /// <summary>The placeholder data the file at <paramref name="path"/> sees.</summary>
    public static PlaceholderData For(string path)
    {
        var full = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(full)!;
        var root = Components.ProjectRoot(dir) ?? dir;
        var folders = new List<string> { Path.Combine(root, Folder) };
        if (!string.Equals(Path.GetFullPath(root), dir, StringComparison.Ordinal))
            folders.Add(Path.Combine(dir, Folder));
        var models = new Dictionary<string, PlaceholderModel>();
        var objects = new Dictionary<string, Singleton>();
        var parent = new List<(string, string)>();
        var sources = new List<string>();
        foreach (var folder in folders.Where(Directory.Exists))
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.qml").Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (!IsName(name) || Parse(file) is not { } parsed)
                    continue;
                var obj = parsed.Root;
                if (obj.TypeName == "ListModel")
                {
                    models[name] = new PlaceholderModel(name, Views.Elements(obj));
                    objects.Remove(name);
                }
                else
                {
                    objects[name] = new Singleton(name, Properties(obj), parsed, file);
                    models.Remove(name);
                }
                sources.Add(file);
            }
        }
        // The context file is named after the file, with or without `.ui`.
        var stem = Path.GetFileName(full);
        stem = stem.EndsWith(".ui.qml", StringComparison.Ordinal) ? stem[..^7] : Path.GetFileNameWithoutExtension(stem);
        foreach (var folder in folders)
            foreach (var name in new[] { stem + ".qml", stem + ".ui.qml" })
            {
                var file = Path.Combine(folder, "context", name);
                if (Parse(file)?.Root is not { } context)
                    continue;
                if (context.Members.Select(m => m.Kind).OfType<QmlMemberKind.Property>()
                        .FirstOrDefault(p => p.Name == "parent")?.Value is QmlValue.Object { Value: var holder })
                    parent.AddRange(Properties(holder));
                sources.Add(file);
            }
        return new PlaceholderData(models.Values.OrderBy(m => m.Name, StringComparer.Ordinal).ToList(),
            objects.Values.OrderBy(o => o.Name, StringComparer.Ordinal).ToList(), parent, sources);
    }

    private static bool IsName(string name) =>
        name.Length > 0 && (char.IsAsciiLetter(name[0]) || name[0] == '_') && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    private static QmlFile? Parse(string file)
    {
        if (Components.Read(file) is not { } text)
            return null;
        try
        {
            return QmlParser.Parse(text);
        }
        catch (QmlSyntaxException)
        {
            return null;
        }
    }

    /// <summary>An object's properties as source text, set and declared alike, in file order.</summary>
    internal static List<(string Prop, string Source)> Properties(QmlObject obj)
    {
        var props = new List<(string, string)>();
        foreach (var member in obj.Members)
        {
            if (member.Kind is QmlMemberKind.Property p && p.Value is QmlValue.Expr e && p.Name != "id")
                props.Add((p.Name, e.Source.Trim()));
            else if (QmlReader.PropertyDeclaration().Match(member.Text) is { Success: true } m && m.Groups["value"].Success)
                props.Add((m.Groups["name"].Value, m.Groups["value"].Value.Trim()));
        }
        return props;
    }
}
