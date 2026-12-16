namespace DesignStudio.Scene;

/// <summary>How the editor treats an item, without changing what the QML does.</summary>
/// <param name="Locked">The item and its children cannot be selected or moved on the canvas.</param>
/// <param name="Hidden">The item and its children are not drawn on the canvas.</param>
public readonly record struct EditorFlags(bool Locked = false, bool Hidden = false);

/// <summary>A <c>property type name: value</c> declaration.</summary>
public sealed record CustomProperty(string Type, string Name, string? Value, bool Readonly = false);

/// <summary>One item in the scene, such as a Rectangle or a Text.</summary>
public sealed class Item
{
    public Item(string typeName, string name, ItemId? id = null)
    {
        Id = id ?? ItemId.New();
        TypeName = typeName;
        Name = name;
    }

    public ItemId Id { get; }
    public string TypeName { get; internal set; }
    /// <summary>QML-style id, unique in the document.</summary>
    public string Name { get; internal set; }
    public ItemId? Parent { get; internal set; }
    /// <summary>Order is z-order and layout order.</summary>
    public List<ItemId> Children { get; } = [];
    /// <summary>Base values, in the order they were read or first set. An absent property falls back to the type default.</summary>
    public OrderedDictionary<string, PropValue> Props { get; } = new();
    public List<CustomProperty> Custom { get; } = [];
    /// <summary>Members the editor does not model (handlers, functions, unknown objects), kept verbatim and written back.</summary>
    public List<string> Preserved { get; } = [];
    public EditorFlags Editor { get; internal set; }
    /// <summary>The item's annotation from the Designer block, or null.</summary>
    public Annotation? Annotation { get; internal set; }
    /// <summary>On the root, the whole file's annotation and review status, or null.</summary>
    public FileAnnotation? FileAnnotation { get; internal set; }
    /// <summary>Whether the file gave the item no id, so the name was made up and is not written back.</summary>
    public bool ImplicitName { get; internal set; }
    /// <summary>The object's text as read (continuation lines dedented), written back unchanged while
    /// <see cref="ReadFingerprint"/> still matches.</summary>
    internal string? ReadText { get; set; }
    internal string? ReadFingerprint { get; set; }
    /// <summary>The order members were read in. Null for items made in the editor.</summary>
    internal List<Qml.Slot>? Slots { get; set; }

    /// <summary>Everything about the item that saving writes, to tell whether it changed since reading.</summary>
    internal string Fingerprint() => string.Join('\u0001',
        new[] { TypeName, Name, ImplicitName.ToString() }
            .Concat(Props.Select(p => $"{p.Key}={p.Value}"))
            .Concat(Custom.Select(c => c.ToString()))
            .Concat(Preserved)
            .Concat(Children.Select(c => c.ToString())));

    /// <summary>The text each property was read with, so an unchanged value is written back as it was.</summary>
    internal Dictionary<string, (PropValue Value, string Text)> SourceText { get; } = new();

    public Item With(string prop, PropValue value)
    {
        Props[prop] = value;
        return this;
    }

    /// <summary>A copy with the same id.</summary>
    public Item Clone()
    {
        var copy = new Item(TypeName, Name, Id) { Parent = Parent, Editor = Editor, ImplicitName = ImplicitName,
            Annotation = Annotation, FileAnnotation = FileAnnotation,
            ReadText = ReadText, ReadFingerprint = ReadFingerprint, Slots = Slots };
        foreach (var (k, v) in SourceText)
            copy.SourceText[k] = v;
        copy.Children.AddRange(Children);
        foreach (var (k, v) in Props)
            copy.Props[k] = v;
        copy.Custom.AddRange(Custom);
        copy.Preserved.AddRange(Preserved);
        return copy;
    }

    /// <summary>A copy under another id, with parent and child links mapped through <paramref name="map"/>.</summary>
    internal Item WithId(ItemId id, IReadOnlyDictionary<ItemId, ItemId> map)
    {
        var copy = new Item(TypeName, Name, id) { Editor = Editor, ImplicitName = ImplicitName, Annotation = Annotation,
            ReadText = ReadText, ReadFingerprint = ReadFingerprint, Slots = Slots };
        copy.Parent = Parent is { } p ? map.GetValueOrDefault(p, p) : null;
        copy.Children.AddRange(Children.Select(c => map.GetValueOrDefault(c, c)));
        foreach (var (k, v) in Props)
            copy.Props[k] = v;
        foreach (var (k, v) in SourceText)
            copy.SourceText[k] = v;
        copy.Custom.AddRange(Custom);
        copy.Preserved.AddRange(Preserved);
        return copy;
    }

    internal bool ContentEquals(Item other) =>
        Id == other.Id && TypeName == other.TypeName && Name == other.Name && Parent == other.Parent
        && Editor == other.Editor && Equals(Annotation, other.Annotation) && Equals(FileAnnotation, other.FileAnnotation)
        && Children.SequenceEqual(other.Children)
        && Props.Count == other.Props.Count
        && Props.All(p => other.Props.TryGetValue(p.Key, out var v) && v == p.Value)
        && Custom.SequenceEqual(other.Custom) && Preserved.SequenceEqual(other.Preserved);
}

/// <summary>A named state whose overrides replace base values while it is active, like QML's
/// <c>State { PropertyChanges { ... } }</c>.</summary>
public sealed class State
{
    public State(string name, StateId? id = null)
    {
        Id = id ?? StateId.New();
        Name = name;
    }

    public StateId Id { get; }
    public string Name { get; internal set; }
    /// <summary>A condition that applies the state automatically.</summary>
    public string? When { get; internal set; }
    /// <summary>The state this one builds on.</summary>
    public StateId? Extend { get; internal set; }
    public Dictionary<(ItemId Item, string Prop), PropValue> Overrides { get; } = new();
    /// <summary>Changes to objects kept as code, such as a timeline's <c>currentFrame</c> or an animation's
    /// <c>running</c>, as written.</summary>
    public List<KeptChange> Kept { get; } = [];

    public State Clone()
    {
        var copy = new State(Name, Id) { When = When, Extend = Extend };
        foreach (var (k, v) in Overrides)
            copy.Overrides[k] = v;
        copy.Kept.AddRange(Kept);
        return copy;
    }

    internal bool ContentEquals(State other) =>
        Id == other.Id && Name == other.Name && When == other.When && Extend == other.Extend
        && Overrides.Count == other.Overrides.Count
        && Overrides.All(o => other.Overrides.TryGetValue(o.Key, out var v) && v == o.Value)
        && Kept.SequenceEqual(other.Kept);
}

/// <summary>A state's change to an object the editor keeps as code, named by its id: <c>PropertyChanges { target: timeline; currentFrame: 1000 }</c>.</summary>
public sealed record KeptChange(string Target, string Prop, string Value);

/// <summary>A deep copy of a document's content, for whole-document edits such as typing in Code.</summary>
public sealed record DocumentContent(
    IReadOnlyList<Item> Items,
    ItemId Root,
    IReadOnlyList<State> States,
    StateId? DefaultState,
    string Header,
    string Footer);

/// <summary>
/// The scene document: a flat arena of items with parent and child links, plus states.
/// Read it freely; change it only through <see cref="Apply"/>, so every change has an inverse.
/// </summary>
public sealed partial class SceneDocument
{
    public const string DefaultHeader = "import QtQuick\n\n";

    private readonly Dictionary<ItemId, Item> _items = new();
    private readonly List<State> _states = [];

    /// <summary>A document holding only a root item.</summary>
    public SceneDocument(string rootType = "Rectangle", string rootName = "root", TypeRegistry? types = null)
    {
        Types = types ?? TypeRegistry.Builtin;
        if (Types.Get(rootType) is null)
            throw new ArgumentException($"unknown root type {rootType}", nameof(rootType));
        var root = new Item(rootType, rootName);
        _items[root.Id] = root;
        RootId = root.Id;
    }

    public TypeRegistry Types { get; }
    public ItemId RootId { get; private set; }
    public Item Root => _items[RootId];
    public IReadOnlyList<State> States => _states;
    /// <summary>The state the scene starts in, written as the root's <c>state</c> property. Null is base.</summary>
    public StateId? DefaultState { get; private set; }
    /// <summary>Everything before the root object: imports, pragmas and comments, verbatim.</summary>
    public string Header { get; internal set; } = DefaultHeader;
    /// <summary>Everything after the root object's closing brace.</summary>
    public string Footer { get; internal set; } = "";
    /// <summary>Bumped once per applied edit, undo or redo.</summary>
    public long Revision { get; private set; }

    public event EventHandler? Changed;

    public int Count => _items.Count;

    public Item? Get(ItemId id) => _items.GetValueOrDefault(id);
    public Item this[ItemId id] => _items[id];
    public bool Contains(ItemId id) => _items.ContainsKey(id);
    public Item? FindByName(string name) => _items.Values.FirstOrDefault(i => i.Name == name);
    public State? GetState(StateId id) => _states.FirstOrDefault(s => s.Id == id);
    public State? FindState(string name) => _states.FirstOrDefault(s => s.Name == name);
    public TypeInfo? TypeOf(ItemId id) => Get(id) is { } item ? Types.Get(item.TypeName) : null;

    /// <summary>The item and its descendants, depth first, parents before children.</summary>
    public IEnumerable<Item> Subtree(ItemId id)
    {
        var stack = new Stack<ItemId>();
        stack.Push(id);
        while (stack.Count > 0)
        {
            var item = _items[stack.Pop()];
            yield return item;
            for (var i = item.Children.Count - 1; i >= 0; i--)
                stack.Push(item.Children[i]);
        }
    }

    /// <summary>Every item, depth first from the root.</summary>
    public IEnumerable<Item> AllItems() => Subtree(RootId);

    public IEnumerable<Item> Ancestors(ItemId id)
    {
        var current = Get(id)?.Parent;
        while (current is { } parent)
        {
            var item = _items[parent];
            yield return item;
            current = item.Parent;
        }
    }

    public bool IsAncestorOrSelf(ItemId ancestor, ItemId id) =>
        ancestor == id || Ancestors(id).Any(a => a.Id == ancestor);

    /// <summary>A name not used yet, from a prefix such as <c>rectangle</c>: rectangle, rectangle1, ...</summary>
    public string UniqueName(string prefix)
    {
        if (FindByName(prefix) is null)
            return prefix;
        for (var n = 1; ; n++)
            if (FindByName($"{prefix}{n}") is null)
                return $"{prefix}{n}";
    }

    /// <summary>The value set on the item in the base state, without defaults.</summary>
    public PropValue? BaseValue(ItemId id, string prop) =>
        Get(id) is { } item && item.Props.TryGetValue(prop, out var v) ? v : null;

    /// <summary>The value the property has in <paramref name="state"/>: that state's override (or one of
    /// the states it extends), else the base value, else the type's default.</summary>
    public PropValue? Value(ItemId id, string prop, StateId? state = null)
    {
        if (StateValue(id, prop, state) is { } overridden)
            return overridden;
        if (BaseValue(id, prop) is { } value)
            return value;
        return TypeOf(id)?.Prop(prop)?.Default;
    }

    /// <summary>The state's own or inherited override, if any.</summary>
    public PropValue? StateValue(ItemId id, string prop, StateId? state)
    {
        var seen = new HashSet<StateId>();
        while (state is { } sid && seen.Add(sid) && GetState(sid) is { } s)
        {
            if (s.Overrides.TryGetValue((id, prop), out var v))
                return v;
            state = s.Extend;
        }
        return null;
    }

    /// <summary>A deep copy of the content.</summary>
    public DocumentContent Snapshot() => new(
        _items.Values.Select(i => i.Clone()).ToList(),
        RootId,
        _states.Select(s => s.Clone()).ToList(),
        DefaultState,
        Header,
        Footer);

    /// <summary>Whether two documents hold the same content (ignoring the revision).</summary>
    public bool ContentEquals(SceneDocument other) =>
        RootId == other.RootId && DefaultState == other.DefaultState && Header == other.Header
        && Footer == other.Footer && _items.Count == other._items.Count
        && _items.Values.All(i => other.Get(i.Id) is { } o && i.ContentEquals(o))
        && _states.Count == other._states.Count
        && _states.Zip(other._states).All(p => p.First.ContentEquals(p.Second));

    private void Restore(DocumentContent content)
    {
        _items.Clear();
        foreach (var item in content.Items)
            _items[item.Id] = item.Clone();
        RootId = content.Root;
        _states.Clear();
        _states.AddRange(content.States.Select(s => s.Clone()));
        DefaultState = content.DefaultState;
        Header = content.Header;
        Footer = content.Footer;
    }

    internal static bool IsValidName(string name) =>
        name.Length > 0 && (char.IsAsciiLetterLower(name[0]) || name[0] == '_')
        && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>Builds a document from parsed content, used by the QML reader.</summary>
    internal static SceneDocument FromContent(DocumentContent content, TypeRegistry? types)
    {
        var doc = new SceneDocument(types: types);
        doc.Restore(content);
        return doc;
    }

    /// <summary>Tells views the file shows differently though it did not change, as when its project's design
    /// tokens change.</summary>
    public void NotifyOutsideChange() => Touch();

    private void Touch()
    {
        Revision++;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
