using DesignStudio.Scene;
using DesignStudio.Scene.Eval;

namespace DesignStudio.Runtime;

/// <summary>ListModels code changes while the design runs: <c>append</c>, <c>insert</c>, <c>remove</c>, <c>clear</c>,
/// <c>set</c>, <c>setProperty</c>, <c>move</c>, <c>get</c> and <c>count</c> on a <c>ListModel { id: ... }</c>.
/// Views that name the model show its rows as they are now.</summary>
public sealed partial class PlaySession : ILiveModels
{
    private readonly Dictionary<string, List<ListElement>> _modelSources = [];
    private readonly Dictionary<string, List<Dictionary<string, object?>>> _liveModels = [];

    public IReadOnlyList<IReadOnlyDictionary<string, object?>>? Rows(string name) =>
        _liveModels.TryGetValue(name, out var rows) ? rows : null;

    private void DefineModels()
    {
        foreach (var (name, elements) in Views.NamedListModels(Document))
        {
            if (!_modelSources.TryAdd(name, elements))
                continue;
            var model = name;
            Runtime.DefineHostObject(model,
                prop => prop == "count" ? (double)ModelRows(model).Count : null,
                (_, _) => { },
                new Dictionary<string, Action>(),
                new Dictionary<string, Func<object?[], object?>>
                {
                    ["append"] = args => { foreach (var row in RowsOf(args.ElementAtOrDefault(0))) ModelRows(model).Add(row); return null; },
                    ["insert"] = args =>
                    {
                        var rows = ModelRows(model);
                        var at = Math.Clamp(Index(args, 0), 0, rows.Count);
                        rows.InsertRange(at, RowsOf(args.ElementAtOrDefault(1)));
                        return null;
                    },
                    ["remove"] = args =>
                    {
                        var rows = ModelRows(model);
                        var at = Index(args, 0);
                        var count = args.Length > 1 ? Index(args, 1) : 1;
                        if (at >= 0 && at < rows.Count)
                            rows.RemoveRange(at, Math.Clamp(count, 0, rows.Count - at));
                        return null;
                    },
                    ["clear"] = _ => { ModelRows(model).Clear(); return null; },
                    ["get"] = args => ModelRows(model).ElementAtOrDefault(Index(args, 0)) is { } row ? new Dictionary<string, object?>(row) : null,
                    ["set"] = args =>
                    {
                        var rows = ModelRows(model);
                        var at = Index(args, 0);
                        if (args.ElementAtOrDefault(1) is Dictionary<string, object?> values)
                        {
                            if (at == rows.Count)
                                rows.Add(new Dictionary<string, object?>(values));
                            else if (at >= 0 && at < rows.Count)
                                foreach (var (k, v) in values)
                                    rows[at][k] = v;
                        }
                        return null;
                    },
                    ["setProperty"] = args =>
                    {
                        var rows = ModelRows(model);
                        var at = Index(args, 0);
                        if (at >= 0 && at < rows.Count && args.ElementAtOrDefault(1) is string role)
                            rows[at][role] = args.ElementAtOrDefault(2);
                        return null;
                    },
                    ["move"] = args =>
                    {
                        var rows = ModelRows(model);
                        var (from, to, n) = (Index(args, 0), Index(args, 1), args.Length > 2 ? Index(args, 2) : 1);
                        if (from >= 0 && to >= 0 && n > 0 && from + n <= rows.Count && to + n <= rows.Count)
                        {
                            var moved = rows.GetRange(from, n);
                            rows.RemoveRange(from, n);
                            rows.InsertRange(to, moved);
                        }
                        return null;
                    },
                });
        }
    }

    // ---- Loader and StackView ----

    /// <summary>Names each kept <c>Component</c> by its id, so <c>loader.sourceComponent = card</c> and
    /// <c>stack.push(card)</c> say which to load.</summary>
    private void DefineComponents()
    {
        foreach (var name in Views.ComponentNames(Document).Distinct())
            Runtime.DefineGlobal(name, name);
    }

    private readonly Dictionary<ItemId, List<string>> _stacks = [];

    private List<string> Stack(ItemId id)
    {
        if (!_stacks.TryGetValue(id, out var stack))
        {
            stack = Layout?.Spec(id, "initialItem") is { Length: > 0 } initial ? [initial] : [];
            _stacks[id] = stack;
        }
        return stack;
    }

    private readonly Dictionary<ItemId, (string From, double Start, bool Pop)> _stackMoves = [];

    /// <summary>Shows the stack's top page, sliding from <paramref name="from"/> when there was one.</summary>
    private void ShowTop(ItemId id, string? from = null, bool pop = false)
    {
        var top = Stack(id).LastOrDefault() ?? "";
        _written[(id, SceneLayout.StackTop)] = top;
        if (from is { Length: > 0 } && from != top)
            _stackMoves[id] = (from, _clock, pop);
        else
            _stackMoves.Remove(id);
    }

    /// <summary>The page a StackView is sliding out and how far it has gone, while it moves.</summary>
    public Scene.Eval.StackTransition? StackTransition(ItemId id) =>
        _stackMoves.TryGetValue(id, out var move) && (_clock - move.Start) / Scene.Eval.StackTransition.DurationMs is var progress && progress < 1
            ? new Scene.Eval.StackTransition(move.From, progress, move.Pop)
            : null;

    private bool StacksMoving => _stackMoves.Count > 0;

    private void StepStacks() =>
        _stackMoves.Keys.Where(id => StackTransition(id) is null).ToList().ForEach(id => _stackMoves.Remove(id));

    private string? Top(ItemId id) => Stack(id).LastOrDefault();

    internal int StackDepth(ItemId id) => Stack(id).Count;

    internal void StackPush(ItemId id, string spec)
    {
        var from = Top(id);
        Stack(id).Add(spec);
        ShowTop(id, from);
    }

    internal void StackReplace(ItemId id, string spec)
    {
        var from = Top(id);
        var stack = Stack(id);
        if (stack.Count > 0)
            stack[^1] = spec;
        else
            stack.Add(spec);
        ShowTop(id, from);
    }

    internal void StackPop(ItemId id)
    {
        var from = Top(id);
        var stack = Stack(id);
        if (stack.Count > 1)
            stack.RemoveAt(stack.Count - 1);
        ShowTop(id, from, pop: true);
    }

    internal void StackClear(ItemId id)
    {
        Stack(id).Clear();
        ShowTop(id);
    }

    private static int Index(object?[] args, int i) => args.ElementAtOrDefault(i) is double d ? (int)d : -1;

    /// <summary>The rows an <c>append</c> or <c>insert</c> argument holds: one object, or an array of them.</summary>
    private static IEnumerable<Dictionary<string, object?>> RowsOf(object? value) => value switch
    {
        Dictionary<string, object?> row => [new Dictionary<string, object?>(row)],
        IEnumerable<object?> list when value is not string => list.OfType<Dictionary<string, object?>>().Select(r => new Dictionary<string, object?>(r)),
        _ => [],
    };

    /// <summary>A model's rows, read from its elements the first time code touches it.</summary>
    private List<Dictionary<string, object?>> ModelRows(string name)
    {
        if (_liveModels.TryGetValue(name, out var rows))
            return rows;
        rows = _modelSources[name].Select(element =>
        {
            var row = new Dictionary<string, object?>();
            foreach (var (role, source) in element.Roles)
                row[role] = Views.Literal(source) ?? (Layout is null ? null : Runtime.Evaluate(Layout, Document.RootId, source));
            return row;
        }).ToList();
        _liveModels[name] = rows;
        return rows;
    }
}
