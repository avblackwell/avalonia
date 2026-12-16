using System.Text.RegularExpressions;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene;

/// <summary>What Move to Component makes: the component file's text, its type, and the ops that put an instance
/// in the item's place.</summary>
public sealed record Extraction(string Text, TypeInfo Info, IReadOnlyList<Op> Ops, ItemId Instance);

public static partial class Components
{
    private static bool Names(string text, string name) =>
        name.Length > 0 && Regex.IsMatch(text, $@"(?<![\w.]){Regex.Escape(name)}\b");

    /// <summary>The code an item holds that may name other items: bindings and members kept as code.</summary>
    private static IEnumerable<string> CodeOf(Item item) =>
        item.Props.Values.OfType<PropValue.Binding>().Select(b => b.Source)
            .Concat(item.Preserved)
            .Concat(item.Custom.Select(c => c.Value ?? ""));

    /// <summary>A name for a new component made from <paramref name="item"/>: its id with a capital letter, or its
    /// type with a number, not taken by another type.</summary>
    public static string SuggestName(Item item, TypeRegistry types)
    {
        var stem = item.Name.Length > 0 && !item.ImplicitName ? char.ToUpperInvariant(item.Name[0]) + item.Name[1..] : item.TypeName + "Component";
        stem = new string(stem.Where(c => char.IsAsciiLetterOrDigit(c) || c == '_').ToArray());
        if (!IsComponentName(stem))
            stem = "MyComponent";
        var name = stem;
        for (var n = 1; types.Get(name) is not null; n++)
            name = $"{stem}{n}";
        return name;
    }

    /// <summary>Moves item <paramref name="id"/> and its children into component <paramref name="name"/>: the
    /// component file's text, and the ops that put an instance with the item's name and placement in its place.
    /// Refused for the root, for items states change inside, and when code outside names what is inside or code
    /// inside names what is outside, since that would stop working.</summary>
    public static Extraction Extract(SceneDocument doc, ItemId id, string name)
    {
        var item = doc.Get(id) ?? throw new InvalidOperationException("The item no longer exists.");
        if (!IsComponentName(name))
            throw new InvalidOperationException($"{name} cannot be a component name: start it with a capital letter and use only letters, digits and underscores.");
        if (doc.Types.Get(name) is not null)
            throw new InvalidOperationException($"There is already a type named {name}.");
        if (item.Parent is not { } parent)
            throw new InvalidOperationException("The root item is the whole file already.");
        if (doc.Types.Get(item.TypeName) is not { Visual: true })
            throw new InvalidOperationException($"{item.Name} is not a visual item.");
        var label = item.Name.Length > 0 ? item.Name : item.TypeName;
        var subtree = doc.Subtree(id).ToList();
        var inner = subtree.Where(i => i.Id != id).ToList();
        var innerIds = inner.Select(i => i.Id).ToHashSet();
        if (doc.States.FirstOrDefault(s => s.Overrides.Keys.Any(k => innerIds.Contains(k.Item))) is { } state)
            throw new InvalidOperationException($"State {state.Name} changes items inside {label}. Move those changes first.");
        var outside = doc.AllItems().Where(i => i.Id != id && !innerIds.Contains(i.Id)).ToList();
        foreach (var other in outside)
            foreach (var named in inner.Where(i => !i.ImplicitName))
                if (CodeOf(other).Any(code => Names(code, named.Name)))
                    throw new InvalidOperationException($"{other.Name} refers to {named.Name} inside {label}.");
        foreach (var own in subtree)
            foreach (var other in outside.Where(o => !o.ImplicitName))
                if (CodeOf(own).Any(code => Names(code, other.Name)))
                    throw new InvalidOperationException($"{label} uses {other.Name} from outside it, so it cannot stand alone.");

        // The component file: the item as its root, without its placement.
        var items = subtree.Select(i => i.Clone()).ToList();
        var root = items[0];
        root.Parent = null;
        foreach (var prop in root.Props.Keys.Where(IsPlacement).ToList())
            root.Props.Remove(prop);
        var file = new SceneDocument(types: doc.Types);
        file.Apply(new Op.ReplaceContent(new DocumentContent(items, root.Id, [], null, doc.Header, "\n")));
        var text = QmlWriter.Write(file);
        var info = ComponentType(name, QmlReader.Load(text, doc.Types));

        // The instance: the same name, placement and editor flags, and the states' changes to those values.
        var instance = new Item(name, item.Name) { Editor = item.Editor, ImplicitName = item.ImplicitName };
        foreach (var (prop, value) in item.Props.Where(p => IsPlacement(p.Key)))
            instance.Props[prop] = value;
        var overrides = doc.States
            .SelectMany(s => s.Overrides.Where(o => o.Key.Item == id && info.Prop(o.Key.Prop) is not null)
                .Select(o => (s.Id, instance.Id, o.Key.Prop, o.Value)))
            .ToList();
        var index = doc[parent].Children.IndexOf(id);
        // The item goes first, so the instance can take its name.
        IReadOnlyList<Op> ops =
        [
            new Op.RemoveItem(id),
            new Op.InsertItem(new Subtree([instance], overrides), parent, index),
        ];
        return new Extraction(text, info, ops, instance.Id);
    }

    /// <summary>Extract Component, the reverse of <see cref="Extract"/>: the ops that replace instance
    /// <paramref name="id"/> with the contents of its component's file. The new item keeps the instance's name,
    /// placement, the values it sets, its children and the states' changes to it; ids inside the component that the
    /// file already uses are renamed. Refused for a component with states of its own.</summary>
    public static (IReadOnlyList<Op> Ops, ItemId Root) Inline(SceneDocument doc, ItemId id)
    {
        var item = doc.Get(id) ?? throw new InvalidOperationException("The item no longer exists.");
        if (item.Parent is not { } parent)
            throw new InvalidOperationException("The root item is not an instance.");
        if (doc.Types.Source(item.TypeName) is not { } source)
            throw new InvalidOperationException("Select an instance of a component from this project.");
        var file = QmlReader.Load(source.Text, doc.Types);
        if (file.States.Count > 0)
            throw new InvalidOperationException($"{item.TypeName} has states of its own, which stay in its file.");

        // Fresh ids, and names that do not clash with the file's.
        var map = file.AllItems().ToDictionary(i => i.Id, _ => ItemId.New());
        var renames = new Dictionary<string, string>();
        var taken = doc.AllItems().Where(i => i.Id != id).Select(i => i.Name).ToHashSet();
        foreach (var i in file.AllItems().Skip(1).Where(i => i.Name.Length > 0 && !i.ImplicitName))
            if (taken.Contains(i.Name))
            {
                var fresh = i.Name;
                for (var n = 1; taken.Contains(fresh) || file.FindByName(fresh) is not null; n++)
                    fresh = $"{i.Name}{n}";
                renames[i.Name] = fresh;
                taken.Add(fresh);
            }
        string Renamed(string code) => renames.Aggregate(code, (c, r) => Regex.Replace(c, $@"(?<![\w.]){Regex.Escape(r.Key)}\b", r.Value));
        var items = new List<Item>();
        foreach (var original in file.AllItems())
        {
            var copy = original.WithId(map[original.Id], map);
            if (renames.TryGetValue(copy.Name, out var newName))
                copy.Name = newName;
            foreach (var (prop, value) in copy.Props.ToList())
                if (value is PropValue.Binding b)
                    copy.Props[prop] = new PropValue.Binding(Renamed(b.Source));
            for (var p = 0; p < copy.Preserved.Count; p++)
                copy.Preserved[p] = Renamed(copy.Preserved[p]);
            copy.ReadText = null;
            copy.ReadFingerprint = null;
            copy.Slots = null;
            copy.SourceText.Clear();
            items.Add(copy);
        }
        var root = items[0];
        root.Parent = null;
        // What the instance sets wins over the component's own values; its name comes once the instance is gone.
        root.Name = "";
        root.ImplicitName = true;
        foreach (var (prop, value) in item.Props)
            root.Props[prop] = value;
        foreach (var custom in item.Custom)
        {
            root.Custom.RemoveAll(c => c.Name == custom.Name);
            root.Custom.Add(custom);
        }
        root.Preserved.AddRange(item.Preserved);
        root.Editor = item.Editor;
        var overrides = doc.States
            .SelectMany(s => s.Overrides.Where(o => o.Key.Item == id).Select(o => (s.Id, root.Id, o.Key.Prop, o.Value)))
            .ToList();
        var ops = new List<Op>();
        // Imports the component needs that the file lacks.
        var missing = file.Header.Split('\n').Select(l => l.Trim())
            .Where(l => l.StartsWith("import ", StringComparison.Ordinal) && !doc.Header.Split('\n').Any(h => h.Trim() == l)).ToList();
        if (missing.Count > 0)
        {
            var lines = doc.Header.Split('\n').ToList();
            var at = lines.FindLastIndex(l => l.TrimStart().StartsWith("import ", StringComparison.Ordinal)) + 1;
            lines.InsertRange(at, missing);
            ops.Add(new Op.SetHeader(string.Join('\n', lines)));
        }
        var index = doc[parent].Children.IndexOf(id);
        ops.Add(new Op.InsertItem(new Subtree(items, overrides), parent, index));
        // The instance's own children move into the new item, after the component's.
        var existing = root.Children.Count;
        for (var c = 0; c < item.Children.Count; c++)
            ops.Add(new Op.MoveItem(item.Children[c], root.Id, existing + c));
        ops.Add(new Op.RemoveItem(id));
        if (item.Name.Length > 0 && !item.ImplicitName)
            ops.Add(new Op.RenameItem(root.Id, item.Name));
        return (ops, root.Id);
    }
}
