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
        sb.Append(doc.Footer.StartsWith('\n') ? doc.Footer[1..] : doc.Footer);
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
        sb.Append(pad).Append(text.Replace("\n", "\n" + pad)).Append('\n');
    }

    private static void WriteItem(SceneDocument doc, Item item, StringBuilder sb, int depth)
    {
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
            Line(sb, s, i + 1 < doc.States.Count ? "}," : "}");
        }
        Line(sb, depth, "]");
    }
}
