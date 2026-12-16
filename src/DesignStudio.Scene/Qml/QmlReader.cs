using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DesignStudio.Scene.Qml;

/// <summary>Why a file parsed but could not be loaded, such as an unknown root type.</summary>
public sealed class QmlLoadException(string message) : Exception(message);

/// <summary>Reads QML into a <see cref="SceneDocument"/>. What the model does not cover is kept
/// verbatim on its item and written back by <see cref="QmlWriter"/>.</summary>
public static partial class QmlReader
{
    [GeneratedRegex(@"^(?:(?<ro>readonly)\s+)?(?:(?:default|required)\s+)?property\s+(?<type>[\w.<>]+)\s+(?<name>\w+)\s*(?::\s*(?<value>[\s\S]*))?$")]
    internal static partial Regex PropertyDeclaration();

    /// <exception cref="QmlSyntaxException">The text does not parse.</exception>
    /// <exception cref="QmlLoadException">It parses but its root is not an editable type.</exception>
    public static SceneDocument Load(string text, TypeRegistry? types = null)
    {
        types ??= TypeRegistry.Builtin;
        var file = QmlParser.Parse(text);
        var reader = new Reader(types);
        var rootType = Unqualified(file.Root.TypeName);
        if (types.Get(rootType) is null)
            throw new QmlLoadException($"the root type {rootType} is not one the editor knows");
        var rootText = text[file.Header.Length..(text.Length - file.Footer.Length)];
        var root = reader.ReadObject(file.Root, null, rootText);
        reader.AssignNames();
        root = reader.UseStableIds(root);
        var (states, defaultState) = reader.ResolveStates(root);
        var content = new DocumentContent(reader.Items, root.Id, states, defaultState, file.Header, file.Footer);
        var doc = SceneDocument.FromContent(content, types);
        Designer.Apply(doc, file.Footer);
        foreach (var item in doc.AllItems())
            item.ReadFingerprint = QmlWriter.Fingerprint(doc, item);
        return doc;
    }

    internal static string Unqualified(string typeName) => typeName[(typeName.LastIndexOf('.') + 1)..];

    /// <summary>Removes the member's starting column from its continuation lines, so it can be re-indented.</summary>
    internal static string Dedent(string text, int column)
    {
        if (!text.Contains('\n'))
            return text;
        var lines = text.Split('\n');
        for (var i = 1; i < lines.Length; i++)
        {
            var strip = 0;
            while (strip < column && strip < lines[i].Length && lines[i][strip] == ' ')
                strip++;
            lines[i] = lines[i][strip..];
        }
        return string.Join('\n', lines);
    }

    /// <summary>Reads a literal for a property of <paramref name="kind"/> (null when the property is
    /// not in the type), or returns a binding.</summary>
    public static PropValue ParseValue(string source, PropKind? kind)
    {
        var text = source.Trim();
        var str = StringLiteral(text);
        switch (kind)
        {
            case PropKind.NumberKind when double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n):
                return new PropValue.Number(n);
            case PropKind.IntKind when long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i):
                return new PropValue.Int(i);
            case PropKind.IntKind or PropKind.NumberKind:
                break;
            case PropKind.BoolKind when text is "true" or "false":
                return new PropValue.Bool(text == "true");
            case PropKind.StringKind when str is not null:
                return new PropValue.String(str);
            case PropKind.UrlKind when str is not null:
                return new PropValue.Url(str);
            case PropKind.ColorKind when str is not null && Rgba.Parse(str) is { } color:
                return new PropValue.Color(color);
            case PropKind.EnumKind e when e.Names.Contains(text):
                return new PropValue.Enum(text);
            case PropKind.EnumKind e when e.Names.Contains(Unqualified(text)):
                return new PropValue.Enum(Unqualified(text));
            case null:
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var any))
                    return new PropValue.Number(any);
                if (text is "true" or "false")
                    return new PropValue.Bool(text == "true");
                if (str is not null)
                    return new PropValue.String(str);
                break;
        }
        return new PropValue.Binding(text);
    }

    /// <summary>The value of a single JavaScript string literal, or null if the text is anything else.</summary>
    public static string? StringLiteral(string text)
    {
        if (text.Length < 2 || text[0] is not ('"' or '\'') || text[^1] != text[0])
            return null;
        var quote = text[0];
        var sb = new StringBuilder();
        for (var i = 1; i < text.Length - 1; i++)
        {
            var c = text[i];
            if (c == quote)
                return null;
            if (c == '\\' && i + 1 < text.Length - 1)
            {
                var e = text[++i];
                sb.Append(e switch { 'n' => '\n', 't' => '\t', 'r' => '\r', _ => e });
            }
            else
                sb.Append(c);
        }
        return sb.ToString();
    }

    private sealed class Reader(TypeRegistry types)
    {
        public readonly List<Item> Items = [];
        private QmlMember? _states;
        private string? _defaultState;

        public Item ReadObject(QmlObject obj, Item? parent, string text)
        {
            var typeName = Unqualified(obj.TypeName);
            var type = types.Get(typeName)!;
            var item = new Item(typeName, "", ItemId.New()) { Parent = parent?.Id, ReadText = text, Slots = [] };
            Items.Add(item);
            foreach (var node in obj.Nodes)
            {
                switch (node)
                {
                    case QmlNode.Blank:
                        item.Slots.Add(new Slot.Blank());
                        break;
                    case QmlNode.Comment c:
                        item.Slots.Add(new Slot.Comment(c.Text));
                        break;
                    case QmlNode.Member m:
                        item.Slots.Add(ReadMember(item, type, m.Value, parent is null));
                        break;
                }
            }
            return item;
        }

        private Slot ReadMember(Item item, TypeInfo type, QmlMember member, bool isRoot)
        {
            switch (member.Kind)
            {
                case QmlMemberKind.Property { Name: "id", Value: QmlValue.Expr id }:
                    item.Name = id.Source.Trim();
                    return new Slot.Id();
                case QmlMemberKind.Property { Name: "states", Value: QmlValue.Array } when isRoot && _states is null:
                    _states = member;
                    return new Slot.States();
                case QmlMemberKind.Property { Name: "state", Value: QmlValue.Expr e } when isRoot && StringLiteral(e.Source.Trim()) is { } name:
                    _defaultState = name;
                    return new Slot.DefaultState();
                case QmlMemberKind.Property { Value: QmlValue.Expr e } p:
                    SetProp(item, type, p.Name, Dedent(e.Source, member.Column));
                    return new Slot.Prop(p.Name);
                case QmlMemberKind.Group g when g.Nodes.OfType<QmlNode.Member>().All(m => m.Value.Kind is QmlMemberKind.Property { Value: QmlValue.Expr })
                                              && !g.Nodes.OfType<QmlNode.Comment>().Any():
                {
                    var names = new List<string>();
                    foreach (var m in g.Nodes.OfType<QmlNode.Member>())
                    {
                        var p = (QmlMemberKind.Property)m.Value.Kind;
                        names.Add($"{g.Name}.{p.Name}");
                        SetProp(item, type, names[^1], ((QmlValue.Expr)p.Value).Source);
                    }
                    return new Slot.Group(g.Name, names, Dedent(member.Text, member.Column));
                }
                case QmlMemberKind.Object o when types.Get(Unqualified(o.Value.TypeName)) is not null:
                    item.Children.Add(ReadObject(o.Value, item, Dedent(member.Text, member.Column)).Id);
                    return new Slot.Child();
                case QmlMemberKind.Other when PropertyDeclaration().Match(member.Text) is { Success: true } m:
                    item.Custom.Add(new CustomProperty(
                        m.Groups["type"].Value,
                        m.Groups["name"].Value,
                        m.Groups["value"].Success ? Dedent(m.Groups["value"].Value.Trim(), member.Column) : null,
                        m.Groups["ro"].Success));
                    return new Slot.Custom(m.Groups["name"].Value);
                default:
                    item.Preserved.Add(Dedent(member.Text, member.Column));
                    return new Slot.Preserved(item.Preserved[^1]);
            }
        }

        private static void SetProp(Item item, TypeInfo type, string name, string source)
        {
            var value = ParseValue(source, type.Prop(name)?.Kind);
            item.Props[name] = value;
            item.SourceText[name] = (value, source.Trim());
        }

        /// <summary>Gives every item without an id a unique made-up one.</summary>
        public void AssignNames()
        {
            var used = new HashSet<string>();
            foreach (var named in Items.Where(i => i.Name.Length > 0))
                if (!used.Add(named.Name))
                    throw new QmlLoadException($"the id {named.Name} is used twice");
            foreach (var item in Items.Where(i => i.Name.Length == 0))
            {
                var prefix = char.ToLowerInvariant(item.TypeName[0]) + item.TypeName[1..];
                var name = prefix;
                for (var n = 1; used.Contains(name); n++)
                    name = $"{prefix}{n}";
                used.Add(name);
                item.Name = name;
                item.ImplicitName = true;
            }
        }

        /// <summary>Gives each item the id its name derives, so a file always loads with the same ids
        /// and the selection survives editing the code.</summary>
        public Item UseStableIds(Item root)
        {
            var map = Items.ToDictionary(i => i.Id, i => ItemId.FromQmlId(i.Name));
            var remapped = Items.Select(i => i.WithId(map[i.Id], map)).ToList();
            Items.Clear();
            Items.AddRange(remapped);
            return Items.First(i => i.Id == map[root.Id]);
        }

        /// <summary>Reads the root's states, or keeps them as text if they use more than the editor models.</summary>
        public (List<State>, StateId?) ResolveStates(Item root)
        {
            var states = new List<State>();
            if (_states?.Kind is QmlMemberKind.Property { Value: QmlValue.Array array })
            {
                var byName = Items.ToDictionary(i => i.Name);
                foreach (var node in array.Nodes.OfType<QmlNode.Member>())
                {
                    if (ReadState(node.Value, byName, states) is not { } state)
                    {
                        // Something the editor cannot model: keep the whole list as written.
                        root.Preserved.Insert(0, Dedent(_states.Text, _states.Column));
                        ReplaceSlot(root, new Slot.States(), root.Preserved[0]);
                        if (_defaultState is not null)
                        {
                            root.Preserved.Insert(0, $"state: \"{_defaultState}\"");
                            ReplaceSlot(root, new Slot.DefaultState(), root.Preserved[0]);
                        }
                        return ([], null);
                    }
                    states.Add(state);
                }
            }
            StateId? defaultState = null;
            if (_defaultState is not null)
            {
                if (states.FirstOrDefault(s => s.Name == _defaultState) is { } s)
                    defaultState = s.Id;
                else
                {
                    root.Preserved.Insert(0, $"state: \"{_defaultState}\"");
                    ReplaceSlot(root, new Slot.DefaultState(), root.Preserved[0]);
                }
            }
            return (states, defaultState);
        }

        private static void ReplaceSlot(Item item, Slot slot, string preserved)
        {
            var index = item.Slots?.IndexOf(slot) ?? -1;
            if (index >= 0)
                item.Slots![index] = new Slot.Preserved(preserved);
        }

        private State? ReadState(QmlMember member, Dictionary<string, Item> byName, List<State> earlier)
        {
            if (member.Kind is not QmlMemberKind.Object { Value: { TypeName: "State" } obj })
                return null;
            string? name = null, when = null, extend = null;
            var changes = new List<(Item, string, string)>();
            var kept = new List<KeptChange>();
            foreach (var m in obj.Members)
            {
                switch (m.Kind)
                {
                    case QmlMemberKind.Property { Name: "name", Value: QmlValue.Expr e } when StringLiteral(e.Source.Trim()) is { } n:
                        name = n;
                        break;
                    case QmlMemberKind.Property { Name: "when", Value: QmlValue.Expr e }:
                        when = Dedent(e.Source.Trim(), m.Column);
                        break;
                    case QmlMemberKind.Property { Name: "extend", Value: QmlValue.Expr e } when StringLiteral(e.Source.Trim()) is { } x:
                        extend = x;
                        break;
                    case QmlMemberKind.Object { Value: { TypeName: "PropertyChanges" } pc }:
                        Item? target = null;
                        string? keptTarget = null;
                        var props = new List<(string, string)>();
                        foreach (var c in pc.Members)
                        {
                            if (c.Kind is not QmlMemberKind.Property { Value: QmlValue.Expr v } p)
                                return null;
                            if (p.Name == "target")
                            {
                                target = byName.GetValueOrDefault(v.Source.Trim());
                                // A target that is no item, such as a Timeline kept as code.
                                if (target is null && SceneDocument.IsValidName(v.Source.Trim()))
                                    keptTarget = v.Source.Trim();
                            }
                            else
                                props.Add((p.Name, Dedent(v.Source.Trim(), c.Column)));
                        }
                        if (keptTarget is not null)
                        {
                            if (props.Count == 0)
                                return null;
                            kept.AddRange(props.Select(p => new KeptChange(keptTarget, p.Item1, p.Item2)));
                            break;
                        }
                        foreach (var (prop, value) in props)
                        {
                            // Qt 6 also writes `PropertyChanges { button.color: "red" }`.
                            var dot = prop.IndexOf('.');
                            if (target is null && dot > 0 && byName.GetValueOrDefault(prop[..dot]) is { } named)
                                changes.Add((named, prop[(dot + 1)..], value));
                            else if (target is not null)
                                changes.Add((target, prop, value));
                            else
                                return null;
                        }
                        break;
                    default:
                        return null;
                }
            }
            if (name is null)
                return null;
            var state = new State(name, StateId.FromQmlName(name)) { When = when };
            if (extend is not null)
            {
                if (earlier.FirstOrDefault(s => s.Name == extend) is not { } parent)
                    return null;
                state.Extend = parent.Id;
            }
            foreach (var (target, prop, value) in changes)
                state.Overrides[(target.Id, prop)] = ParseValue(value, types.Get(target.TypeName)?.Prop(prop)?.Kind);
            state.Kept.AddRange(kept);
            return state;
        }
    }
}
