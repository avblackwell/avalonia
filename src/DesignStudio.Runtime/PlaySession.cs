using System.Text.RegularExpressions;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime;

/// <summary>
/// A design running without Qt: clicks go to its MouseAreas and buttons, their handlers run
/// in the script engine, and what they write shows at once. The document is never changed;
/// written values live here and win over the file's, breaking the property's binding as in Qt.
/// </summary>
public sealed partial class PlaySession : IValueOverrides
{
    private static readonly HashSet<string> Clickable = ["MouseArea", "Button", "CheckBox", "Switch"];

    private readonly Dictionary<(ItemId, string), object?> _written = new();
    private readonly ISceneMetrics? _metrics;
    private string? _stateName;
    private bool _stateWritten;

    public PlaySession(SceneDocument document, ISceneMetrics? metrics = null, ScriptRuntime? runtime = null)
    {
        Document = document;
        _metrics = metrics;
        Runtime = runtime ?? new ScriptRuntime();
        Runtime.Session = this;
        Layout = BuildLayout();
        foreach (var item in document.AllItems())
            RunHandler(item.Id, "Component.onCompleted");
        Layout = BuildLayout();
    }

    public SceneDocument Document { get; }
    public ScriptRuntime Runtime { get; }

    /// <summary>What the running design shows now.</summary>
    public SceneLayout Layout { get; private set; }

    /// <summary>Raised after something the design shows changed.</summary>
    public event EventHandler? Changed;

    public bool TryGet(ItemId id, string prop, out object? value) => _written.TryGetValue((id, prop), out value);

    /// <summary>The state being shown: one code set on the root, else the first whose <c>when</c> holds, else the default.</summary>
    public StateId? CurrentState { get; private set; }

    private SceneLayout BuildLayout()
    {
        CurrentState = ChooseState();
        return new SceneLayout(Document, CurrentState, Runtime, _metrics, this);
    }

    private StateId? ChooseState()
    {
        if (_stateWritten)
            return _stateName is { Length: > 0 } name ? Document.FindState(name)?.Id : null;
        var probe = new SceneLayout(Document, null, Runtime, _metrics, this);
        foreach (var state in Document.States)
            if (state.When is { } when && Runtime.Evaluate(probe, Document.RootId, when) is true)
                return state.Id;
        return Document.DefaultState;
    }

    /// <summary>Called by the script engine when code assigns a property.</summary>
    internal void Write(ItemId id, string prop, object? value)
    {
        if (id == Document.RootId && prop == "state")
        {
            _stateName = value as string;
            _stateWritten = true;
            return;
        }
        _written[(id, prop)] = value;
    }

    /// <summary>A value code wrote, so a handler reads its own writes at once.</summary>
    internal bool TryRead(ItemId id, string prop, out object? value)
    {
        if (id == Document.RootId && prop == "state" && _stateWritten)
        {
            value = _stateName ?? "";
            return true;
        }
        return _written.TryGetValue((id, prop), out value);
    }

    /// <summary>A press and release at a point in scene coordinates: the topmost clickable item there gets it.</summary>
    public bool Click(double x, double y)
    {
        var target = ItemsAt(x, y).Where(IsClickable).Cast<ItemId?>().FirstOrDefault();
        if (target is not { } id)
            return false;
        var item = Document[id];
        if (item.TypeName is "CheckBox" or "Switch" || (item.TypeName == "Button" && Layout.Bool(id, "checkable")))
        {
            Write(id, "checked", !Layout.Bool(id, "checked"));
            RunHandler(id, "onToggled");
        }
        RunHandler(id, "onPressed");
        RunHandler(id, "onReleased");
        RunHandler(id, "onClicked");
        Refresh();
        return true;
    }

    /// <summary>Runs code against the running design, as the Output view's prompt would.</summary>
    public void Execute(ItemId self, string script)
    {
        Runtime.Run(Layout, self, script);
        Refresh();
    }

    private void Refresh()
    {
        Layout = BuildLayout();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private bool IsClickable(ItemId id)
    {
        var item = Document[id];
        if (!Layout.Bool(id, "enabled", true))
            return false;
        return Clickable.Contains(item.TypeName) || Handler(item, "onClicked") is not null;
    }

    /// <summary>The shown items under a point, topmost first.</summary>
    private IEnumerable<ItemId> ItemsAt(double x, double y)
    {
        var found = new List<ItemId>();
        Visit(Document.RootId);
        found.Reverse();
        return found;

        void Visit(ItemId id)
        {
            var item = Document[id];
            if (!Layout.IsVisual(item) || !Layout.Bool(id, "visible", true))
                return;
            if (Layout.SceneRect(id).Contains(x, y))
                found.Add(id);
            foreach (var child in Layout.OrderedChildren(id))
                Visit(child);
        }
    }

    [GeneratedRegex(@"^(?<name>[\w.]+)\s*:\s*(?<body>[\s\S]*)$")]
    private static partial Regex HandlerPattern();

    /// <summary>The body of a handler such as <c>onClicked: ...</c> kept on the item.</summary>
    internal static string? Handler(Item item, string name)
    {
        foreach (var member in item.Preserved)
        {
            var m = HandlerPattern().Match(member);
            if (m.Success && m.Groups["name"].Value == name)
                return m.Groups["body"].Value.Trim();
        }
        // Handlers read as plain properties when they are simple expressions.
        return item.Props.TryGetValue(name, out var value) && value is PropValue.Binding b ? b.Source : null;
    }

    private void RunHandler(ItemId id, string name)
    {
        if (Handler(Document[id], name) is not { } body)
            return;
        try
        {
            // `onClicked: (mouse) => { ... }` and `function (mouse) { ... }` are called; anything else runs as statements.
            var script = body.StartsWith('(') && body.Contains("=>") || body.StartsWith("function", StringComparison.Ordinal)
                ? $"({body})()"
                : body.StartsWith('{') ? body[1..^1] : body;
            Runtime.Run(Layout, id, script);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Runtime.Output.Add(new ConsoleMessage("error", $"{Document[id].Name}.{name}: {e.Message}"));
        }
    }
}
