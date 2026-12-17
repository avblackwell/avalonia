using System.Text.RegularExpressions;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;

namespace DesignStudio.Runtime;

/// <summary>
/// Clicks inside project component instances, and signals. A press on an instance of a component such as
/// <c>MyButton.qml</c> goes to the item inside it with a press or click handler, which runs in the component's
/// own file. A signal its root declares (<c>signal clicked()</c>) and emits (<c>root.clicked()</c>) runs the
/// instance's handler (<c>MyButton { onClicked: ... }</c>) in the file that holds the instance, as Qt does.
/// Signals declared in the running file run their item's handler and its <c>Connections</c> too.
/// </summary>
public sealed partial class PlaySession
{
    /// <summary>Which instance a component layout shows: the item holding it and the layout that item is in.</summary>
    private readonly Dictionary<SceneLayout, (ItemId Owner, SceneLayout Outer)> _instanceOwners = new(ReferenceEqualityComparer.Instance);

    private bool Handles(SceneLayout layout, Item item) =>
        layout.Bool(item.Id, "enabled", true)
        && (Clickable.Contains(item.TypeName) || Handler(item, "onClicked") is not null || Handler(item, "onPressed") is not null
            || Handler(item, "onReleased") is not null);

    /// <summary>A press inside the instance <paramref name="owner"/> of <paramref name="outer"/>, at a point in
    /// the owner's coordinates. Returns whether an item inside it took the press.</summary>
    private bool PressInstance(SceneLayout outer, ItemId owner, double lx, double ly)
    {
        if (outer.Instance(owner) is not { } inner)
            return false;
        _instanceOwners[inner] = (owner, outer);
        var hit = inner.HitTest(lx, ly, item => inner.Instance(item.Id) is not null || Handles(inner, item));
        if (hit is not { } id)
            return false;
        var r = inner.SceneRect(id);
        // An instance inside the component: its own items come first.
        if (inner.Instance(id) is not null && PressInstance(inner, id, lx - r.X, ly - r.Y))
            return true;
        var item = inner.Document[id];
        if (!Handles(inner, item))
            return false;
        Runtime.SetEventGlobal("mouse", new Dictionary<string, object?>
        {
            ["x"] = lx - r.X, ["y"] = ly - r.Y, ["button"] = 1.0, ["buttons"] = 1.0, ["modifiers"] = 0.0,
            ["accepted"] = true, ["wasHeld"] = false,
        });
        foreach (var name in new[] { "onPressed", "onReleased", "onClicked" })
            RunCode(id, name, Handler(item, name), "mouse", inner);
        return true;
    }

    [GeneratedRegex(@"^signal\s+(?<name>\w+)\s*(\((?<params>[^)]*)\))?")]
    private static partial Regex SignalPattern();

    /// <summary>The parameter names of the signal <paramref name="name"/> that <paramref name="item"/>
    /// declares, or null when it declares none of that name.</summary>
    internal static IReadOnlyList<string>? SignalParameters(Item item, string name)
    {
        foreach (var member in item.Preserved)
        {
            var m = SignalPattern().Match(member);
            if (!m.Success || m.Groups["name"].Value != name)
                continue;
            // `string text`, `text: string` or a bare `text`.
            return m.Groups["params"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(p => p.Contains(':') ? p[..p.IndexOf(':')].Trim() : p.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1])
                .ToList();
        }
        return null;
    }

    /// <summary>Code emitted <paramref name="signal"/> on <paramref name="id"/> in <paramref name="layout"/>: runs
    /// its handler, in the file holding the instance when the signal is on a component's root.</summary>
    internal void Emit(SceneLayout layout, ItemId id, string signal, IReadOnlyList<object?> args)
    {
        var item = layout.Document[id];
        var names = SignalParameters(item, signal) ?? [];
        var handler = $"on{char.ToUpperInvariant(signal[0])}{signal[1..]}";
        if (id == layout.Document.RootId && _instanceOwners.TryGetValue(layout, out var instance))
        {
            (layout, id) = (instance.Outer, instance.Owner);
            item = layout.Document[id];
        }
        for (var i = 0; i < names.Count; i++)
            Runtime.SetGlobal(names[i], i < args.Count ? args[i] : null);
        var argument = string.Join(", ", names);
        if (ReferenceEquals(layout.Document, Document))
        {
            RunCode(id, handler, Handler(item, handler), argument);
            _connections ??= SignalConnections.All(Document)
                .SelectMany(c => c.Connection.Handlers.Select(h => (Target: c.Connection.TargetItem(Document, c.Holder), c.Holder, Handler: h)))
                .Where(c => c.Target is not null)
                .ToList();
            foreach (var (_, holder, connection) in _connections.Where(c => c.Target == id && c.Handler.Signal == handler))
                RunCode(holder, $"Connections.{handler}", SignalConnections.Callable(connection), argument);
        }
        else
        {
            RunCode(id, handler, Handler(item, handler), argument, layout);
        }
    }
}
