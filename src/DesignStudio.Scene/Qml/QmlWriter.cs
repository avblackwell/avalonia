using System.Text;

namespace DesignStudio.Scene.Qml;

/// <summary>Writes a <see cref="SceneDocument"/> as QML, with 4-space indents and one member per line.
/// Values the user has not changed are written with the text they were read with.</summary>
public static class QmlWriter
{
    private const string Indent = "    ";

    public static string Write(SceneDocument doc)
    {
        var sb = new StringBuilder();
        sb.Append(doc.Header);
        WriteItem(doc, doc.Root, sb, 0);
        // The footer starts right after the root's closing brace, whose line is already ended.
        var footer = Designer.Write(doc, doc.Footer);
        sb.Append(footer.StartsWith('\n') ? footer[1..] : footer);
        return sb.ToString();
    }

    /// <summary>The QML text for one value of a property on <paramref name="item"/>.</summary>
    public static string ValueText(Item item, string prop, PropValue value)
    {
        if (item.SourceText.TryGetValue(prop, out var source) && source.Value == value)
            return source.Text;
        return value switch
        {
            PropValue.Binding b => b.Source,
            PropValue.String s => Quote(s.Value),
            PropValue.Url u => Quote(u.Value),
            PropValue.Color c => Quote(c.Value.ToHex()),
            PropValue.Enum e when e.Value.Contains('.') => e.Value,
            PropValue.Enum e => $"{EnumScope(item.TypeName)}.{e.Value}",
            _ => value.Display(),
        };
    }

    /// <summary>The type whose name qualifies an enum value: controls take Text's alignments.</summary>
    private static string EnumScope(string typeName) => typeName switch
    {
        "Label" => "Text",
        _ => typeName,
    };

    public static string Quote(string text)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in text)
        {
            sb.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\t' => "\\t",
                _ => c.ToString(),
            });
        }
        return sb.Append('"').ToString();
    }

    private static void Line(StringBuilder sb, int depth, string text)
    {
        var pad = string.Concat(Enumerable.Repeat(Indent, depth));
        // Blank lines inside a member stay empty rather than holding the indent.
        var lines = text.Split('\n').Select((l, i) => i == 0 || l.Length > 0 ? (i == 0 ? pad + l : pad + l) : l);
        sb.Append(string.Join('\n', lines)).Append('\n');
    }

    /// <summary>What saving the item would write, to tell whether it changed since reading. The root's includes its states.</summary>
    internal static string Fingerprint(SceneDocument doc, Item item)
    {
        var own = item.Fingerprint();
        if (item.Id != doc.RootId)
            return own;
        var states = new StringBuilder();
        if (doc.States.Count > 0)
            WriteStates(doc, states, 0);
        var def = doc.DefaultState is { } sid ? doc.GetState(sid)?.Name : null;
        return $"{own}\u0002{def}\u0002{states}";
    }

    private static bool Unchanged(SceneDocument doc, Item item) =>
        item.ReadText is not null && item.ReadFingerprint == Fingerprint(doc, item)
        && item.Children.All(c => Unchanged(doc, doc[c]));

    private static void WriteItem(SceneDocument doc, Item item, StringBuilder sb, int depth)
    {
        // An object nothing changed in is written exactly as it was read.
        if (Unchanged(doc, item))
        {
            Line(sb, depth, item.ReadText!);
            return;
        }
        if (item.Slots is not null)
        {
            WriteInPlace(doc, item, sb, depth);
            return;
        }
        Line(sb, depth, $"{item.TypeName} {{");
        var inner = depth + 1;
        if (!item.ImplicitName)
            Line(sb, inner, $"id: {item.Name}");
        foreach (var custom in item.Custom)
        {
            var decl = $"{(custom.Readonly ? "readonly " : "")}property {custom.Type} {custom.Name}";
            Line(sb, inner, custom.Value is null ? decl : $"{decl}: {custom.Value}");
        }
        foreach (var (prop, value) in item.Props)
            Line(sb, inner, $"{prop}: {ValueText(item, prop, value)}");
        if (item.Id == doc.RootId)
        {
            if (doc.DefaultState is { } sid && doc.GetState(sid) is { } def)
                Line(sb, inner, $"state: {Quote(def.Name)}");
            if (doc.States.Count > 0)
                WriteStates(doc, sb, inner);
        }
        foreach (var preserved in item.Preserved)
            Line(sb, inner, preserved);
        foreach (var child in item.Children)
            WriteItem(doc, doc[child], sb, inner);
        Line(sb, depth, "}");
    }

    /// <summary>Writes a changed object in the order it was read, with its comments and blank lines,
    /// unchanged values as they were written, and new members before its first child.</summary>
    private static void WriteInPlace(SceneDocument doc, Item item, StringBuilder sb, int depth)
    {
        var inner = depth + 1;
        var isRoot = item.Id == doc.RootId;
        var slots = item.Slots!;
        var writtenProps = new HashSet<string>();
        var writtenCustom = new HashSet<string>();
        var preserved = item.Preserved.ToList();
        var children = new Queue<ItemId>(item.Children);
        var wroteStates = false;
        var wroteDefault = false;
        var flushed = false;
        // Every property any slot names, so a property removed in the editor is not written as new.
        var slotted = slots.SelectMany(s => s switch
        {
            Slot.Prop p => [p.Name],
            Slot.Group g => g.Props,
            _ => (IEnumerable<string>)[],
        }).ToHashSet();
        var slottedCustom = slots.OfType<Slot.Custom>().Select(c => c.Name).ToHashSet();

        Line(sb, depth, $"{item.TypeName} {{");
        if (!item.ImplicitName && !slots.OfType<Slot.Id>().Any())
            Line(sb, inner, $"id: {item.Name}");

        void WriteProp(string prop)
        {
            if (writtenProps.Add(prop) && item.Props.TryGetValue(prop, out var value))
                Line(sb, inner, $"{prop}: {ValueText(item, prop, value)}");
        }

        void WriteCustom(CustomProperty custom)
        {
            writtenCustom.Add(custom.Name);
            var decl = $"{(custom.Readonly ? "readonly " : "")}property {custom.Type} {custom.Name}";
            Line(sb, inner, custom.Value is null ? decl : $"{decl}: {custom.Value}");
        }

        void WriteDefault()
        {
            wroteDefault = true;
            if (isRoot && doc.DefaultState is { } sid && doc.GetState(sid) is { } def)
                Line(sb, inner, $"state: {Quote(def.Name)}");
        }

        void WriteStatesOnce()
        {
            wroteStates = true;
            if (isRoot && doc.States.Count > 0)
                WriteStates(doc, sb, inner);
        }

        // Members the file did not have: written together before the first child.
        void FlushNew()
        {
            flushed = true;
            foreach (var custom in item.Custom.Where(c => !slottedCustom.Contains(c.Name) && !writtenCustom.Contains(c.Name)))
                WriteCustom(custom);
            foreach (var prop in item.Props.Keys.Where(k => !slotted.Contains(k)))
                WriteProp(prop);
            if (!wroteDefault)
                WriteDefault();
            if (!wroteStates)
                WriteStatesOnce();
            foreach (var text in preserved.Where(p => !slots.Contains(new Slot.Preserved(p))).ToList())
            {
                Line(sb, inner, text);
                preserved.Remove(text);
            }
        }

        foreach (var slot in slots)
        {
            switch (slot)
            {
                case Slot.Blank:
                    sb.Append('\n');
                    break;
                case Slot.Comment c:
                    Line(sb, inner, c.Text);
                    break;
                case Slot.Id:
                    if (!item.ImplicitName)
                        Line(sb, inner, $"id: {item.Name}");
                    break;
                case Slot.Prop p:
                    WriteProp(p.Name);
                    break;
                case Slot.Group g:
                {
                    var unchanged = g.Props.All(name => item.Props.TryGetValue(name, out var v)
                        && item.SourceText.TryGetValue(name, out var src) && src.Value == v);
                    if (unchanged)
                    {
                        Line(sb, inner, g.Text);
                        writtenProps.UnionWith(g.Props);
                    }
                    else
                        foreach (var name in g.Props)
                            WriteProp(name);
                    break;
                }
                case Slot.Custom c:
                    if (item.Custom.FirstOrDefault(x => x.Name == c.Name) is { } custom)
                        WriteCustom(custom);
                    break;
                case Slot.Preserved p:
                    if (preserved.Remove(p.Text))
                        Line(sb, inner, p.Text);
                    break;
                case Slot.States:
                    WriteStatesOnce();
                    break;
                case Slot.DefaultState:
                    WriteDefault();
                    break;
                case Slot.Child:
                    if (!flushed)
                        FlushNew();
                    if (children.Count > 0)
                        WriteItem(doc, doc[children.Dequeue()], sb, inner);
                    break;
            }
        }
        if (!flushed)
            FlushNew();
        while (children.Count > 0)
            WriteItem(doc, doc[children.Dequeue()], sb, inner);
        Line(sb, depth, "}");
    }

    private static void WriteStates(SceneDocument doc, StringBuilder sb, int depth)
    {
        Line(sb, depth, "states: [");
        for (var i = 0; i < doc.States.Count; i++)
        {
            var state = doc.States[i];
            var s = depth + 1;
            Line(sb, s, "State {");
            Line(sb, s + 1, $"name: {Quote(state.Name)}");
            if (state.Extend is { } ext && doc.GetState(ext) is { } parent)
                Line(sb, s + 1, $"extend: {Quote(parent.Name)}");
            if (state.When is { } when)
                Line(sb, s + 1, $"when: {when}");
            foreach (var group in state.Overrides.GroupBy(o => o.Key.Item))
            {
                if (doc.Get(group.Key) is not { } target)
                    continue;
                Line(sb, s + 1, "PropertyChanges {");
                Line(sb, s + 2, $"target: {target.Name}");
                foreach (var (key, value) in group)
                    Line(sb, s + 2, $"{key.Prop}: {ValueText(new Item(target.TypeName, target.Name), key.Prop, value)}");
                Line(sb, s + 1, "}");
            }
            foreach (var group in state.Kept.GroupBy(k => k.Target))
            {
                Line(sb, s + 1, "PropertyChanges {");
                Line(sb, s + 2, $"target: {group.Key}");
                foreach (var change in group)
                    Line(sb, s + 2, $"{change.Prop}: {change.Value}");
                Line(sb, s + 1, "}");
            }
            Line(sb, s, i + 1 < doc.States.Count ? "}," : "}");
        }
        Line(sb, depth, "]");
    }
}
