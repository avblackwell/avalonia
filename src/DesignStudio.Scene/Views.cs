using System.Globalization;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene;

/// <summary>One <c>ListElement</c>: its roles and their values as expression source, in file order.</summary>
public sealed record ListElement(IReadOnlyList<(string Role, string Source)> Roles);

/// <summary>
/// Views that show a model through a <c>delegate</c>: ListView, GridView and Repeater. The model and delegate are
/// kept as the file's text; this reads them: <c>ListModel { ListElement { ... } }</c> written inline or named by id,
/// arrays and counts, and the delegate object written inline or as a <c>Component { id: ... }</c>.
/// </summary>
public static class Views
{
    /// <summary>The most rows a view shows in the editor.</summary>
    public const int RowLimit = 200;

    public static bool IsView(string type) => type is "ListView" or "GridView" or "Repeater" or "PathView";

    /// <summary>The object text after <c>name:</c> in a kept member such as <c>delegate: Rectangle { ... }</c>.</summary>
    private static string? Member(Item item, string name) => item.Preserved
        .Select(p => p.TrimStart())
        .Where(p => p.StartsWith(name, StringComparison.Ordinal) && p[name.Length..].TrimStart().StartsWith(':'))
        .Select(p => p[(p.IndexOf(':') + 1)..].Trim())
        .FirstOrDefault();

    private static QmlObject? ParseObject(string text)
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

    /// <summary>Every object the file keeps as text, with its source, such as <c>ListModel { id: fruits ... }</c>.</summary>
    private static IEnumerable<(QmlObject Object, string Text)> KeptObjects(SceneDocument doc)
    {
        foreach (var item in doc.AllItems())
            foreach (var text in item.Preserved)
                if (text.Length > 0 && char.IsAsciiLetterUpper(text[0]) && ParseObject(text) is { } obj)
                    yield return (obj, text);
    }

    private static string? IdOf(QmlObject obj) => obj.Members.Select(m => m.Kind)
        .OfType<QmlMemberKind.Property>().FirstOrDefault(p => p.Name == "id")?.Value is QmlValue.Expr e ? e.Source.Trim() : null;

    /// <summary>The QML of the object a view's delegate makes, or null without one.</summary>
    public static string? DelegateText(SceneDocument doc, Item view)
    {
        if (Member(view, "delegate") is { } text)
            return Unwrap(text);
        // `delegate: fruitDelegate`, a Component the file declares.
        if (view.Props.GetValueOrDefault("delegate") is PropValue.Binding { Source: var name })
        {
            var found = KeptObjects(doc).FirstOrDefault(o => o.Object.TypeName == "Component" && IdOf(o.Object) == name.Trim());
            if (found.Text is { } component)
                return Unwrap(component);
        }
        return null;
    }

    /// <summary>The QML of the object a <c>Component { id: name ... }</c> the file keeps makes, or null.</summary>
    public static string? ComponentText(SceneDocument doc, string name)
    {
        var found = KeptObjects(doc).FirstOrDefault(o => o.Object.TypeName == "Component" && IdOf(o.Object) == name);
        return found.Text is { } text ? Unwrap(text) : null;
    }

    /// <summary>The ids of the <c>Component</c>s the file keeps as text.</summary>
    public static IEnumerable<string> ComponentNames(SceneDocument doc) =>
        KeptObjects(doc).Where(o => o.Object.TypeName == "Component").Select(o => IdOf(o.Object)).OfType<string>();

    /// <summary>The object inside <c>Component { ... }</c>, or the text itself.</summary>
    private static string? Unwrap(string text)
    {
        if (ParseObject(text) is not { } obj)
            return null;
        if (obj.TypeName != "Component")
            return text;
        var inner = obj.Members.FirstOrDefault(m => m.Kind is QmlMemberKind.Object);
        return inner is null ? null : QmlReader.Dedent(inner.Text, inner.Column);
    }

    /// <summary>The elements of a <c>ListModel</c> object.</summary>
    public static List<ListElement> Elements(QmlObject model) => model.Members
        .Select(m => m.Kind).OfType<QmlMemberKind.Object>()
        .Where(o => o.Value.TypeName == "ListElement")
        .Select(o => new ListElement(o.Value.Members.Select(m => m.Kind).OfType<QmlMemberKind.Property>()
            .Where(p => p.Value is QmlValue.Expr)
            .Select(p => (p.Name, ((QmlValue.Expr)p.Value).Source.Trim())).ToList()))
        .ToList();

    /// <summary>The ListModel a view shows, written inline or named by id; null for another kind of model.</summary>
    public static List<ListElement>? ListModel(SceneDocument doc, Item view)
    {
        if (Member(view, "model") is { } inline && ParseObject(inline) is { TypeName: "ListModel" } model)
            return Elements(model);
        if (view.Props.GetValueOrDefault("model") is PropValue.Binding { Source: var name })
        {
            var found = KeptObjects(doc).FirstOrDefault(o => o.Object.TypeName == "ListModel" && IdOf(o.Object) == name.Trim());
            if (found.Object is { } named)
                return Elements(named);
            if (doc.Types.Placeholders.Models.FirstOrDefault(m => m.Name == name.Trim()) is { } placeholder)
                return placeholder.Elements.ToList();
        }
        return null;
    }

    /// <summary>The id a view's <c>model</c> names, such as <c>fruits</c> in <c>model: fruits</c>.</summary>
    public static string? ModelName(Item view) =>
        view.Props.GetValueOrDefault("model") is PropValue.Binding { Source: var source }
        && source.Trim() is var name && name.Length > 0 && name.All(c => char.IsLetterOrDigit(c) || c == '_')
            ? name : null;

    /// <summary>Every <c>ListModel { id: ... }</c> the file keeps as text, by id, with its elements.</summary>
    public static IEnumerable<(string Name, List<ListElement> Elements)> NamedListModels(SceneDocument doc)
    {
        var own = KeptObjects(doc).Where(o => o.Object.TypeName == "ListModel" && IdOf(o.Object) is not null)
            .Select(o => (Name: IdOf(o.Object)!, Elements: Elements(o.Object))).ToList();
        // Placeholder models from dummydata/, unless the file has its own by that name.
        var names = own.Select(o => o.Name).Concat(doc.AllItems().Select(i => i.Name)).ToHashSet();
        return own.Concat(doc.Types.Placeholders.Models.Where(m => !names.Contains(m.Name)).Select(m => (m.Name, m.Elements.ToList())));
    }

    /// <summary>A role's value from its source when it is a plain literal: a number, string or bool.</summary>
    public static object? Literal(string source)
    {
        var s = source.Trim();
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
            return d;
        if (s is "true" or "false")
            return s == "true";
        return QmlReader.StringLiteral(s);
    }

    /// <summary>
    /// The rows a view shows: each has its roles, <c>index</c>, and for an array or count model <c>modelData</c>.
    /// <paramref name="evaluate"/> works out role values that are not literals and the model when it is an
    /// expression.
    /// </summary>
    public static List<Dictionary<string, object?>> Rows(SceneDocument doc, Item view, Func<string, object?> evaluate, object? modelValue)
    {
        static Dictionary<string, object?> Row(int index) => new() { ["index"] = (double)index };
        if (ListModel(doc, view) is { } elements)
        {
            return elements.Take(RowLimit).Select((element, i) =>
            {
                var row = Row(i);
                foreach (var (role, source) in element.Roles)
                    row[role] = Literal(source) ?? evaluate(source);
                return row;
            }).ToList();
        }
        // A count written in a property kept as text reads as a string.
        if (modelValue is string text && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var count))
            modelValue = count;
        return modelValue switch
        {
            double n when double.IsFinite(n) && n > 0 => Enumerable.Range(0, (int)Math.Min(n, RowLimit))
                .Select(i => { var row = Row(i); row["modelData"] = (double)i; return row; }).ToList(),
            IEnumerable<object?> values when modelValue is not string => values.Take(RowLimit)
                .Select((v, i) => { var row = Row(i); row["modelData"] = v; return row; }).ToList(),
            _ => [],
        };
    }
}
