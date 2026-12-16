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
        StartTimers();
        Layout = BuildLayout();
    }

    public SceneDocument Document { get; }
    public ScriptRuntime Runtime { get; }

    /// <summary>What the running design shows now.</summary>
    public SceneLayout Layout { get; private set; }

    /// <summary>Raised after something the design shows changed.</summary>
    public event EventHandler? Changed;

    public bool TryGet(ItemId id, string prop, out object? value)
    {
        if (_animations.Count > 0 && _animations.LastOrDefault(a => a.Id == id && a.Prop == prop) is { } run)
        {
            value = run.ValueAt(_clock);
            return true;
        }
        return _written.TryGetValue((id, prop), out value);
    }

    // ---- Transitions ----

    private sealed record Run(ItemId Id, string Prop, object From, object To, double Start, double Duration, string Easing)
    {
        public bool Done(double now) => now >= Start + Duration;

        public object ValueAt(double now)
        {
            var t = Duration <= 0 ? 1 : Math.Clamp((now - Start) / Duration, 0, 1);
            var p = Scene.Easing.Value(Easing, t) ?? t;
            return (From, To) switch
            {
                (double a, double b) => a + (b - a) * p,
                (Rgba a, Rgba b) => new Rgba(
                    (float)(a.R + (b.R - a.R) * p), (float)(a.G + (b.G - a.G) * p),
                    (float)(a.B + (b.B - a.B) * p), (float)(a.A + (b.A - a.A) * p)),
                _ => t >= 1 ? To : From,
            };
        }
    }

    private readonly List<Run> _animations = [];
    private IReadOnlyList<TransitionSpec>? _transitions;
    private double _clock;

    /// <summary>Whether something is moving, so the view should keep advancing the clock.</summary>
    public bool IsAnimating => _animations.Count > 0;

    /// <summary>Whether the view should keep advancing the clock: something moves or a Timer runs.</summary>
    public bool NeedsClock => _animations.Count > 0 || _timers.Any(t => t.Running);

    /// <summary>Moves the design's clock on by <paramref name="milliseconds"/>.</summary>
    public void Advance(double milliseconds)
    {
        if (!NeedsClock)
            return;
        var end = _clock + milliseconds;
        // Timers fire in time order, each seeing what earlier ones did.
        while (_timers.Where(t => t.Running && t.Next <= end).MinBy(t => t.Next) is { } timer)
        {
            _clock = Math.Max(_clock, timer.Next);
            timer.Next += Math.Max(1, timer.Interval);
            timer.Running = timer.Repeat;
            RunCode(timer.Owner, "onTriggered", timer.OnTriggered);
            var before = Layout;
            var oldState = CurrentState;
            Layout = BuildLayout();
            if (CurrentState != oldState)
                StartTransition(before, oldState, CurrentState);
        }
        _clock = end;
        _animations.RemoveAll(a => a.Done(_clock));
        Layout = BuildLayout();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // ---- Timers ----

    private sealed class TimerRun
    {
        public required ItemId Owner;
        public required double Interval;
        public required bool Repeat;
        public required string? OnTriggered;
        public bool Running;
        public double Next;
    }

    private readonly List<TimerRun> _timers = [];

    /// <summary>Starts the <c>Timer { running: true }</c> objects kept on items, which fire in their parent's scope.</summary>
    private void StartTimers()
    {
        foreach (var item in Document.AllItems())
        {
            foreach (var text in item.Preserved.Where(p => p.StartsWith("Timer", StringComparison.Ordinal)))
            {
                QmlObject timer;
                try
                {
                    timer = QmlParser.Parse(text).Root;
                }
                catch (QmlSyntaxException)
                {
                    continue;
                }
                string? Prop(string name) => timer.Members.Select(m => m.Kind).OfType<QmlMemberKind.Property>()
                    .FirstOrDefault(p => p.Name == name)?.Value is QmlValue.Expr e ? e.Source.Trim() : null;
                var interval = double.TryParse(Prop("interval"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var ms) ? ms : 1000;
                var run = new TimerRun
                {
                    Owner = item.Id,
                    Interval = interval,
                    Repeat = Prop("repeat") == "true",
                    OnTriggered = Prop("onTriggered"),
                    Running = Prop("running") == "true",
                };
                run.Next = _clock + (Prop("triggeredOnStart") == "true" ? 0 : interval);
                _timers.Add(run);
            }
        }
    }

    // ---- Hover ----

    private readonly HashSet<ItemId> _hovered = [];

    /// <summary>The pointer moved to a point in scene coordinates: MouseAreas with <c>hoverEnabled</c> and
    /// buttons under it are hovered (<c>containsMouse</c>, <c>hovered</c>, <c>entered</c>, <c>exited</c>).</summary>
    public void Hover(double x, double y)
    {
        var under = ItemsAt(x, y).Where(id => Document[id].TypeName switch
        {
            "MouseArea" => Layout.Bool(id, "hoverEnabled"),
            "Button" or "CheckBox" or "Switch" or "Slider" or "TextField" => true,
            _ => false,
        }).ToHashSet();
        if (under.SetEquals(_hovered))
            return;
        foreach (var left in _hovered.Except(under).ToList())
        {
            _hovered.Remove(left);
            Write(left, Document[left].TypeName == "MouseArea" ? "containsMouse" : "hovered", false);
            RunHandler(left, "onExited");
        }
        foreach (var entered in under.Except(_hovered).ToList())
        {
            _hovered.Add(entered);
            Write(entered, Document[entered].TypeName == "MouseArea" ? "containsMouse" : "hovered", true);
            RunHandler(entered, "onEntered");
        }
        Refresh();
    }

    private string StateName(StateId? id) => id is { } sid ? Document.GetState(sid)?.Name ?? "" : "";

    /// <summary>Every (item, property) a state or the states it extends change.</summary>
    private IEnumerable<(ItemId Item, string Prop)> ChangedBy(StateId? state)
    {
        var seen = new HashSet<StateId>();
        while (state is { } sid && seen.Add(sid) && Document.GetState(sid) is { } s)
        {
            foreach (var key in s.Overrides.Keys)
                yield return key;
            state = s.Extend;
        }
    }

    /// <summary>Starts the transition between two states, if one matches, from what <paramref name="before"/> showed.</summary>
    private void StartTransition(SceneLayout before, StateId? from, StateId? to)
    {
        _transitions ??= TransitionSpec.Read(Document.Root);
        var (fromName, toName) = (StateName(from), StateName(to));
        var match = _transitions.Select(t => (t, a: t.Applies(fromName, toName))).FirstOrDefault(x => x.a.Runs);
        if (match.t is not { } transition)
            return;
        var after = new SceneLayout(Document, to, Runtime, _metrics, this);
        var keys = ChangedBy(from).Concat(ChangedBy(to)).Distinct().ToList();
        foreach (var (id, prop) in keys)
        {
            if (Document.Get(id) is not { } item)
                continue;
            var anim = transition.Animations.FirstOrDefault(a => a.Covers(item.Name, prop));
            if (anim is null || before.Get(id, prop) is not { } start || after.Get(id, prop) is not { } end || Equals(start, end))
                continue;
            // A reversed transition plays its timing backwards.
            var delay = match.a.Reversed ? transition.Length - anim.Delay - anim.Duration : anim.Delay;
            _animations.RemoveAll(a => a.Id == id && a.Prop == prop);
            _animations.Add(new Run(id, prop, start, end, _clock + delay, anim.Duration, anim.Easing));
        }
    }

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
        var before = Layout;
        var oldState = CurrentState;
        Layout = BuildLayout();
        if (CurrentState != oldState)
        {
            StartTransition(before, oldState, CurrentState);
            Layout = BuildLayout();
        }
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

    private void RunHandler(ItemId id, string name) => RunCode(id, name, Handler(Document[id], name));

    private void RunCode(ItemId id, string name, string? body)
    {
        if (body is null)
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
