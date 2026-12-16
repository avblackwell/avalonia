using System.Globalization;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene;

/// <summary>
/// The ListModel the List Model editor edits: the item that keeps it as text, that text (null when applying creates
/// an inline model on a view), whether it is a view's inline <c>model: ListModel { ... }</c>, its other members such
/// as <c>id: fruits</c>, and its elements.
/// </summary>
public sealed record ListModelTarget(ItemId Owner, string? Member, bool Inline, IReadOnlyList<string> Kept, IReadOnlyList<ListElement> Elements, string Name);

/// <summary>Reading and writing list models for the List Model editor. Port of <c>scene::list_model</c> and
/// <c>list_model_editor.rs</c>.</summary>
public static class ListModels
{
    /// <summary>The roles the elements use, in the order they first appear.</summary>
    public static List<string> Roles(IEnumerable<ListElement> elements)
    {
        var roles = new List<string>();
        foreach (var element in elements)
            foreach (var (role, _) in element.Roles)
                if (!roles.Contains(role))
                    roles.Add(role);
        return roles;
    }

    /// <summary>Whether <paramref name="name"/> can be a role: a lowercase letter or _, then letters, digits or _.</summary>
    public static bool ValidRole(string name) =>
        name.Length > 0 && (char.IsAsciiLetterLower(name[0]) || name[0] == '_') && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')
        && name is not ("id" or "index" or "model" or "modelData");

    /// <summary>The source of a typed value: numbers, true, false and quoted text stay as they are; anything else
    /// becomes a string.</summary>
    public static string ValueSource(string text)
    {
        text = text.Trim();
        var quoted = text.Length >= 2 && ((text[0] == '"' && text[^1] == '"') || (text[0] == '\'' && text[^1] == '\''));
        if (quoted || text is "true" or "false" || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            return text;
        return $"\"{text.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";
    }

    /// <summary>What the editor shows for a value's source: strings without their quotes.</summary>
    public static string ValueText(string source)
    {
        var s = source.Trim();
        return s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? s[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\") : s;
    }

    private static QmlObject? Parse(string text)
    {
        try
        {
            return QmlParser.Parse(text).Root;
        }
        catch (QmlSyntaxException)
        {
            return null;
        }
    }

    private static ListModelTarget? FromText(Item owner, string member, bool inline, string name)
    {
        var text = inline ? member.TrimStart()[(member.TrimStart().IndexOf(':') + 1)..].Trim() : member;
        if (Parse(text) is not { TypeName: "ListModel" } model)
            return null;
        var kept = model.Members
            .Where(m => m.Kind is not QmlMemberKind.Object { Value.TypeName: "ListElement" })
            .Select(m => QmlReader.Dedent(m.Text, m.Column).Trim()).ToList();
        return new ListModelTarget(owner.Id, member, inline, kept, Views.Elements(model), name);
    }

    private static string? IdOf(QmlObject obj) => obj.Members.Select(m => m.Kind).OfType<QmlMemberKind.Property>()
        .FirstOrDefault(p => p.Name == "id")?.Value is QmlValue.Expr e ? e.Source.Trim() : null;

    /// <summary>The model the editor edits for <paramref name="item"/>: a view's inline model, the ListModel its
    /// <c>model</c> names, a new inline model for a view with none (or a count), or a ListModel the item keeps.
    /// Null when there is nothing the editor can show, such as a JavaScript array or placeholder data.</summary>
    public static ListModelTarget? For(SceneDocument doc, Item item)
    {
        var inlineMember = item.Preserved.FirstOrDefault(p => p.TrimStart() is var t && t.StartsWith("model", StringComparison.Ordinal)
            && t[5..].TrimStart().StartsWith(':'));
        if (Views.IsView(item.TypeName))
        {
            if (inlineMember is not null)
                return FromText(item, inlineMember, inline: true, $"{item.Name}'s model");
            switch (item.Props.GetValueOrDefault("model"))
            {
                case null or PropValue.Number or PropValue.Int:
                case PropValue.Binding { Source: var count } when double.TryParse(count.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out _):
                    return new ListModelTarget(item.Id, null, true, [], [], $"{item.Name}'s model");
                case PropValue.Binding when Views.ModelName(item) is { } name:
                    foreach (var owner in doc.AllItems())
                        foreach (var text in owner.Preserved)
                            if (text.StartsWith("ListModel", StringComparison.Ordinal) && Parse(text) is { } obj && IdOf(obj) == name)
                                return FromText(owner, text, inline: false, name);
                    return null;
                default:
                    return null;
            }
        }
        var own = item.Preserved.FirstOrDefault(p => p.StartsWith("ListModel", StringComparison.Ordinal) && Parse(p) is { TypeName: "ListModel" });
        return own is null ? null : FromText(item, own, inline: false, Parse(own) is { } m ? IdOf(m) ?? "ListModel" : "ListModel");
    }

    /// <summary><c>ListModel { ... }</c> with its kept members, then one <c>ListElement</c> per element, as Qt Design
    /// Studio writes them.</summary>
    public static string ToQml(IReadOnlyList<string> kept, IReadOnlyList<ListElement> elements)
    {
        var output = new System.Text.StringBuilder("ListModel {\n");
        static string Indent(string text) => string.Join("\n", text.Split('\n').Select(l => l.Length == 0 ? l : "    " + l));
        foreach (var member in kept)
            output.Append(Indent(member)).Append('\n');
        foreach (var element in elements)
        {
            output.Append("    ListElement {\n");
            foreach (var (role, source) in element.Roles)
                output.Append($"        {role}: {source}\n");
            output.Append("    }\n");
        }
        output.Append('}');
        return output.ToString();
    }

    /// <summary>The ops that give the target <paramref name="elements"/>; for a view with a count as its model, the
    /// count makes way for the new inline model.</summary>
    public static IReadOnlyList<Op> Apply(SceneDocument doc, ListModelTarget target, IReadOnlyList<ListElement> elements)
    {
        var text = (target.Inline ? "model: " : "") + ToQml(target.Kept, elements);
        if (target.Member is { } old)
            return [new Op.ReplacePreserved(target.Owner, old, text)];
        var owner = doc[target.Owner];
        var ops = new List<Op>();
        if (owner.Props.ContainsKey("model"))
            ops.Add(new Op.SetProp(target.Owner, null, "model", null));
        ops.Add(new Op.SetPreserved(target.Owner, [.. owner.Preserved, text]));
        return ops;
    }
}
