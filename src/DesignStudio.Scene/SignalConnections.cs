using System.Text;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene;

/// <summary><c>function onClicked(mouse) { ... }</c> or <c>onClicked: ...</c> in a <c>Connections</c> object.</summary>
/// <param name="Signal">The handler's name, such as <c>onClicked</c>.</param>
/// <param name="Params">The function form's parameters as written, such as <c>mouse</c>.</param>
/// <param name="Body">The statements, without the surrounding braces, dedented.</param>
public sealed record ConnectionHandler(string Signal, string Params, string Body);

/// <summary>A <c>Connections { target: ...; function onSignal() { ... } }</c> object, kept as code on the item it is in.</summary>
/// <param name="Target">What it listens to, as written: an item's id, <c>parent</c>, or another expression.</param>
/// <param name="Text">The object as read; null for a new one.</param>
/// <param name="Lossless">Whether the model holds everything the text says, so it can be edited and written anew.</param>
public sealed record Connection(string? Name, string Target, IReadOnlyList<ConnectionHandler> Handlers, string? Text = null, bool Lossless = true)
{
    public bool Same(Connection other) =>
        Name == other.Name && Target == other.Target && Handlers.SequenceEqual(other.Handlers);

    /// <summary>The item the target names in <paramref name="doc"/>, for a connection held by <paramref name="holder"/>.</summary>
    public ItemId? TargetItem(SceneDocument doc, ItemId holder) => Target switch
    {
        "parent" => doc.Get(holder)?.Parent,
        _ => doc.FindByName(Target)?.Id,
    };
}

/// <summary>Reading and writing <c>Connections</c> objects, which the editor keeps as code on their item.</summary>
public static class SignalConnections
{
    private const string Indent = "    ";

    public static bool IsConnections(string text)
    {
        var head = text.TrimStart();
        return head.StartsWith("Connections", StringComparison.Ordinal) && head["Connections".Length..].TrimStart().StartsWith('{');
    }

    /// <summary>The connections on <paramref name="item"/>, in file order.</summary>
    public static IReadOnlyList<Connection> Read(Item item) =>
        item.Preserved.Where(IsConnections).Select(Parse).OfType<Connection>().ToList();

    /// <summary>Every connection in the document with the item holding it.</summary>
    public static IEnumerable<(ItemId Holder, Connection Connection)> All(SceneDocument doc) =>
        doc.AllItems().SelectMany(i => Read(i).Select(c => (i.Id, c)));

    public static Connection? Parse(string text)
    {
        QmlFile file;
        try
        {
            file = QmlParser.Parse(text);
        }
        catch (QmlSyntaxException)
        {
            return null;
        }
        string? name = null, target = null;
        var handlers = new List<ConnectionHandler>();
        var lossless = true;
        foreach (var member in file.Root.Members)
        {
            switch (member.Kind)
            {
                case QmlMemberKind.Property { Name: "id", Value: QmlValue.Expr e }:
                    name = e.Source.Trim();
                    break;
                case QmlMemberKind.Property { Name: "target", Value: QmlValue.Expr e }:
                    target = QmlReader.Dedent(e.Source.Trim(), member.Column);
                    break;
                case QmlMemberKind.Property { Value: QmlValue.Expr e } p when p.Name.StartsWith("on", StringComparison.Ordinal):
                {
                    var body = QmlReader.Dedent(e.Source.Trim(), member.Column);
                    handlers.Add(new ConnectionHandler(p.Name, "", body.StartsWith('{') && body.EndsWith('}') ? Unwrap(body) : body));
                    break;
                }
                case QmlMemberKind.Other when Function(QmlReader.Dedent(member.Text, member.Column)) is { } handler:
                    handlers.Add(handler);
                    break;
                default:
                    lossless = false;
                    break;
            }
        }
        return target is null ? null : new Connection(name, target, handlers, text, lossless);
    }

    /// <summary><c>function onClicked(mouse) { ... }</c>.</summary>
    private static ConnectionHandler? Function(string text)
    {
        if (!text.StartsWith("function ", StringComparison.Ordinal))
            return null;
        var open = text.IndexOf('(');
        var close = text.IndexOf(')');
        var brace = text.IndexOf('{');
        if (open < 0 || close < open || brace < close || !text.TrimEnd().EndsWith('}'))
            return null;
        var name = text["function ".Length..open].Trim();
        if (!name.StartsWith("on", StringComparison.Ordinal))
            return null;
        return new ConnectionHandler(name, text[(open + 1)..close].Trim(), Unwrap(text[brace..].TrimEnd()));
    }

    /// <summary>The statements inside <c>{ ... }</c>, with the block's indent removed.</summary>
    private static string Unwrap(string block)
    {
        var inner = block[1..^1].Trim('\n', '\r');
        var lines = inner.Split('\n');
        var indent = lines.Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart(' ').Length).DefaultIfEmpty(0).Min();
        return string.Join('\n', lines.Select(l => l.Length >= indent ? l[indent..] : l.TrimStart())).Trim();
    }

    /// <summary>A connection as Qt Design Studio writes it, with each handler in the function form.</summary>
    public static string Write(Connection connection)
    {
        var sb = new StringBuilder("Connections {\n");
        if (connection.Name is { } name)
            sb.Append(Indent).Append($"id: {name}\n");
        sb.Append(Indent).Append($"target: {connection.Target}\n");
        foreach (var handler in connection.Handlers)
        {
            sb.Append(Indent).Append($"function {handler.Signal}({handler.Params}) {{\n");
            foreach (var line in handler.Body.Split('\n'))
                sb.Append(line.Length > 0 ? Indent + Indent + line : "").Append('\n');
            sb.Append(Indent).Append("}\n");
        }
        sb.Append('}');
        return sb.ToString();
    }

    /// <summary>The handler's body as code that runs with the event, such as <c>function (mouse) { ... }</c>.</summary>
    public static string Callable(ConnectionHandler handler) => $"function ({handler.Params}) {{\n{handler.Body}\n}}";
}
