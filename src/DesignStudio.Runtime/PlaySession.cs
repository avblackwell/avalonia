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
public sealed partial class PlaySession : IValueOverrides, IClock, IStackTransitions
{
    private static readonly HashSet<string> Clickable = ["MouseArea", "Button", "CheckBox", "Switch"];

    /// <summary>Qt's key codes that handlers compare against.</summary>
    public static class QtKeys
    {
        public const int Escape = 0x01000000, Tab = 0x01000001, Backspace = 0x01000003, Return = 0x01000004, Enter = 0x01000005;
        public const int Delete = 0x01000007, Left = 0x01000012, Up = 0x01000013, Right = 0x01000014, Down = 0x01000015, Space = 0x20;

        /// <summary>The part of a key handler's name for a key, such as <c>Left</c> in <c>Keys.onLeftPressed</c>.</summary>
        public static string? HandlerName(int key) => key switch
        {
            Escape => "Escape", Tab => "Tab", Backspace => "Backspace", Return => "Return", Enter => "Enter",
            Delete => "Delete", Left => "Left", Up => "Up", Right => "Right", Down => "Down", Space => "Space",
            >= 0x30 and <= 0x39 => $"Digit{key - 0x30}",
            _ => null,
        };
    }

    private readonly Dictionary<(ItemId, string), object?> _written = new();
    private readonly ISceneMetrics? _metrics;
    private string? _stateName;
    private bool _stateWritten;

    public PlaySession(SceneDocument document, ISceneMetrics? metrics = null, ScriptRuntime? runtime = null)
    {
        Document = Popups.WithPopups(document);
        _metrics = metrics;
        Runtime = runtime ?? new ScriptRuntime();
        Runtime.Session = this;
        StartTimeline();
        DefineAnimations();
        DefineModels();
        DefineComponents();
        Layout = BuildLayout();
        foreach (var item in Document.AllItems())
            RunHandler(item.Id, "Component.onCompleted");
        StartAnimations();
        StartTimers();
        Layout = BuildLayout();
        EnterTimelineState(CurrentState);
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

        public object? ValueAt(double now)
        {
            var t = Duration <= 0 ? 1 : Math.Clamp((now - Start) / Duration, 0, 1);
            return Mix(From, To, t, Easing);
        }
    }

    /// <summary>The value <paramref name="t"/> (0..1) of the way from one value to another along an easing curve.</summary>
    private static object? Mix(object? from, object? to, double t, string easing)
    {
        var p = Scene.Easing.Value(easing, t) ?? t;
        return (from, to) switch
        {
            (double a, double b) => a + (b - a) * p,
            (Rgba a, Rgba b) => new Rgba(
                (float)(a.R + (b.R - a.R) * p), (float)(a.G + (b.G - a.G) * p),
                (float)(a.B + (b.B - a.B) * p), (float)(a.A + (b.A - a.A) * p)),
            _ => t >= 1 ? to : from,
        };
    }

    private readonly List<Run> _animations = [];
    private IReadOnlyList<TransitionSpec>? _transitions;
    private double _clock;

    /// <summary>Whether something is moving, so the view should keep advancing the clock.</summary>
    public bool IsAnimating => _animations.Count > 0;

    /// <summary>Whether the view should keep advancing the clock: something moves or a Timer runs.</summary>
    public bool NeedsClock => _animations.Count > 0 || _fling is not null || StacksMoving || _timers.Any(t => t.Running) || TimelinePlaying || AnimationsRunning || ImagesPlaying;

    /// <summary>Milliseconds since the design started.</summary>
    public double Clock => _clock;

    /// <summary>Whether an AnimatedImage plays, so the clock should run for it.</summary>
    private bool ImagesPlaying => Document.AllItems().Any(i => i.TypeName == "AnimatedImage" && Layout.Bool(i.Id, "playing", true) && !Layout.Bool(i.Id, "paused"));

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
            Rebuild();
        }
        _clock = end;
        _animations.RemoveAll(a => a.Done(_clock));
        StepFling(milliseconds);
        StepStacks();
        StepTimeline();
        StepAnimations();
        Rebuild();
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
            "Button" or "CheckBox" or "Switch" or "Slider" or "TextField" or "MenuItem" => true,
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
        var after = Timelined(new SceneLayout(Document, to, Runtime, _metrics, this));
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
        return Timelined(new SceneLayout(Document, CurrentState, Runtime, _metrics, this));
    }

    /// <summary>The layout with the timeline's frame shown, when there is a timeline.</summary>
    private SceneLayout Timelined(SceneLayout layout) =>
        _timeline is { } timeline
            ? new SceneLayout(Document, layout.State, Runtime, _metrics, this) { TimelineFrame = (timeline, FrameFor(layout)) }
            : layout;

    /// <summary>A new layout; on a state change, the transition and what the state does with the timeline start.</summary>
    private void Rebuild()
    {
        var before = Layout;
        var oldState = CurrentState;
        Layout = BuildLayout();
        if (CurrentState != oldState)
        {
            StartTransition(before, oldState, CurrentState);
            EnterTimelineState(CurrentState);
            Layout = BuildLayout();
        }
        if (_runs.Count > 0)
            FollowRunningBindings();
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
        AnimateBehavior(id, prop, value);
        _written[(id, prop)] = value;
    }

    // ---- Behaviors ----

    private Dictionary<ItemId, IReadOnlyList<BehaviorSpec>>? _behaviors;

    /// <summary>With a <c>Behavior on prop</c>, a new value moves there over the behavior's time, from what shows now.</summary>
    private void AnimateBehavior(ItemId id, string prop, object? value)
    {
        _behaviors ??= Document.AllItems().Select(i => (i.Id, List: Behaviors.Read(i))).Where(x => x.List.Count > 0)
            .ToDictionary(x => x.Id, x => x.List);
        if (_behaviors.Count == 0 || !_behaviors.TryGetValue(id, out var list) || list.FirstOrDefault(b => b.Property == prop) is not { } behavior)
            return;
        if (Layout is null)
            return;
        var from = (TryGet(id, prop, out var current) ? current : Layout.Get(id, prop)) ?? Unset(prop, value);
        object? to = value;
        if (from is Rgba && to is string text)
            to = Rgba.Parse(text);
        from = from is int i ? (double)i : from;
        to = to is int j ? (double)j : to;
        if (from is null || to is null || from.GetType() != to.GetType() || from is not (double or Rgba) || Equals(from, to))
            return;
        _animations.RemoveAll(a => a.Id == id && a.Prop == prop);
        _animations.Add(new Run(id, prop, from, to, _clock, behavior.Duration, behavior.Easing));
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
        var handled = Press(x, y);
        Release(x, y);
        return handled;
    }

    // ---- Pointer ----

    private static readonly HashSet<string> Draggable = ["Slider", "RangeSlider", "Dial"];
    private static readonly HashSet<string> Editable = ["TextField", "TextArea", "TextInput", "TextEdit"];

    /// <summary>The item a press went to, until the release.</summary>
    private ItemId? _pressed;
    private (double X, double Y) _pressAt;
    private (ItemId Target, double X, double Y)? _dragStart;
    private string? _rangeHandle;

    /// <summary>The item keys go to: a text field clicked last, or an item with <c>focus: true</c>.</summary>
    public ItemId? Focus { get; private set; }

    private bool Accepts(ItemId id)
    {
        if (!Layout.Bool(id, "enabled", true))
            return false;
        var item = Document[id];
        return IsClickable(id) || Draggable.Contains(item.TypeName) || Editable.Contains(item.TypeName)
            || item.TypeName is "RadioButton" or "RoundButton" or "ToolButton" or "TabButton" or "DelayButton" or "SpinBox"
                or "ItemDelegate" or "CheckDelegate" or "RadioDelegate" or "SwitchDelegate" or "ComboBox" or "MenuItem";
    }

    private Dictionary<string, object?> MouseEvent(ItemId id, double x, double y)
    {
        var r = Layout.SceneRect(id);
        return new() { ["x"] = x - r.X, ["y"] = y - r.Y, ["button"] = 1.0, ["buttons"] = 1.0, ["modifiers"] = 0.0, ["accepted"] = true, ["wasHeld"] = false };
    }

    /// <summary>The pointer went down at a point in scene coordinates. Returns whether an item took it.</summary>
    public bool Press(double x, double y)
    {
        if (PressPopups(x, y) is { } consumed)
            return consumed;
        ItemId? target = null;
        foreach (var hit in ItemsAt(x, y))
        {
            // A view's delegates are above the view itself.
            if ((Views.IsView(Document[hit].TypeName) || Document[hit].TypeName is "Loader" or "StackView") && PressDelegate(hit, x, y))
            {
                Refresh();
                return true;
            }
            // A component instance's own items are above the instance.
            if (Layout.Instance(hit) is not null)
            {
                var r = Layout.SceneRect(hit);
                if (PressInstance(Layout, hit, x - r.X, y - r.Y))
                {
                    Refresh();
                    return true;
                }
            }
            if (Accepts(hit))
            {
                target = hit;
                break;
            }
        }
        if (target is not { } id)
        {
            Focus = null;
            return PressFlickable(x, y);
        }
        _pressed = id;
        _pressAt = (x, y);
        var item = Document[id];
        Runtime.SetEventGlobal("mouse", MouseEvent(id, x, y));
        Write(id, "pressed", true);
        if (item.TypeName == "MouseArea")
        {
            var r = Layout.SceneRect(id);
            Write(id, "mouseX", x - r.X);
            Write(id, "mouseY", y - r.Y);
        }
        RunHandler(id, "onPressed");
        if (Editable.Contains(item.TypeName))
            Focus = id;
        // A MouseArea with `drag.target` moves its target as the pointer moves.
        if (DragTarget(id) is { } dragged)
            _dragStart = (dragged, Layout.Number(dragged, "x") - x, Layout.Number(dragged, "y") - y);
        if (Draggable.Contains(item.TypeName))
        {
            if (item.TypeName == "RangeSlider")
            {
                var t = SliderFraction(id, x, y);
                var (a, b) = (Fraction(id, "first.value"), Fraction(id, "second.value"));
                _rangeHandle = Math.Abs(t - a) <= Math.Abs(t - b) ? "first.value" : "second.value";
            }
            SlideTo(id, x, y);
        }
        Refresh();
        return true;
    }

    /// <summary>A press on a ListView, GridView or Repeater's delegate, or on what a Loader or StackView shows: the topmost item there with a press or click
    /// handler gets <c>onPressed</c>, <c>onReleased</c> and <c>onClicked</c> at once, with the row's <c>index</c> and
    /// roles in scope and the view's file's ids reachable.</summary>
    private bool PressDelegate(ItemId view, double x, double y)
    {
        var rect = Layout.SceneRect(view);
        var inner = Layout.Loaded(view) is { } loaded
            ? [(new Rect(0, 0, rect.Width, rect.Height), loaded)]
            : Layout.ViewCells(view);
        foreach (var (cell, row) in inner.Reverse())
        {
            var (lx, ly) = (x - rect.X - cell.X, y - rect.Y - cell.Y);
            if (lx < 0 || ly < 0 || lx > cell.Width || ly > cell.Height)
                continue;
            var hit = row.HitTest(lx, ly, item => row.Bool(item.Id, "enabled", true)
                && (Clickable.Contains(item.TypeName) || Handler(item, "onClicked") is not null || Handler(item, "onPressed") is not null));
            if (hit is not { } id)
                return false;
            var item = row.Document[id];
            var r = row.SceneRect(id);
            Runtime.SetEventGlobal("mouse", new Dictionary<string, object?>
            {
                ["x"] = lx - r.X, ["y"] = ly - r.Y, ["button"] = 1.0, ["buttons"] = 1.0, ["modifiers"] = 0.0,
                ["accepted"] = true, ["wasHeld"] = false,
            });
            foreach (var name in new[] { "onPressed", "onReleased", "onClicked" })
                RunCode(id, name, Handler(item, name), "mouse", row);
            return true;
        }
        return false;
    }

    /// <summary>The pointer moved: drags what was pressed, and updates hover.</summary>
    public void Move(double x, double y)
    {
        if (MoveFlickable(x, y))
            return;
        if (_pressed is { } id)
        {
            if (Document[id].TypeName == "MouseArea")
            {
                var r = Layout.SceneRect(id);
                Write(id, "mouseX", x - r.X);
                Write(id, "mouseY", y - r.Y);
                Runtime.SetEventGlobal("mouse", MouseEvent(id, x, y));
                RunHandler(id, "onPositionChanged");
            }
            if (_dragStart is var (target, dx, dy))
            {
                var axis = DragProp(id, "drag.axis") ?? "Drag.XAndYAxis";
                if (axis.Contains("XAxis", StringComparison.Ordinal) || axis.Contains("XAnd", StringComparison.Ordinal))
                    Write(target, "x", Clamp(id, "X", x + dx));
                if (axis.Contains("YAxis", StringComparison.Ordinal))
                    Write(target, "y", Clamp(id, "Y", y + dy));
                Write(id, "drag.active", true);
            }
            if (Draggable.Contains(Document[id].TypeName))
                SlideTo(id, x, y);
            Refresh();
        }
        Hover(x, y);
    }

    /// <summary>The pointer went up: a release over the pressed item clicks it.</summary>
    public void Release(double x, double y)
    {
        if (_dialogButton is var (dialog, button, rect))
        {
            _dialogButton = null;
            if (rect.Contains(x, y))
            {
                if (Popups.Accepts(button))
                    Accept(dialog);
                else
                    Reject(dialog);
                Refresh();
            }
            return;
        }
        if (ReleaseFlickable(x, y))
            return;
        if (_pressed is not { } id)
            return;
        _pressed = null;
        _dragStart = null;
        _rangeHandle = null;
        var item = Document[id];
        Runtime.SetEventGlobal("mouse", MouseEvent(id, x, y));
        Write(id, "pressed", false);
        if (_written.ContainsKey((id, "drag.active")))
            Write(id, "drag.active", false);
        RunHandler(id, "onReleased");
        if (Layout.SceneRect(id).Contains(x, y) && !Draggable.Contains(item.TypeName))
            Activate(id);
        Refresh();
    }

    /// <summary>What a click does to a control, then its <c>onClicked</c>.</summary>
    private void Activate(ItemId id)
    {
        var item = Document[id];
        switch (item.TypeName)
        {
            case "CheckBox" or "Switch" or "CheckDelegate" or "SwitchDelegate":
            case "Button" or "ToolButton" or "RoundButton" when Layout.Bool(id, "checkable"):
                Write(id, "checked", !Layout.Bool(id, "checked"));
                RunHandler(id, "onToggled");
                break;
            case "RadioButton" or "RadioDelegate" or "TabButton":
                if (!Layout.Bool(id, "checked"))
                {
                    // Radio buttons in the same parent are exclusive, as their auto-exclusive default makes them.
                    if (item.Parent is { } parent)
                        foreach (var sibling in Document[parent].Children.Where(c => c != id && Document[c].TypeName == item.TypeName))
                            Write(sibling, "checked", false);
                    Write(id, "checked", true);
                    RunHandler(id, "onToggled");
                }
                // A tab sets its bar's current index.
                if (item.TypeName == "TabButton" && item.Parent is { } bar && Document[bar].TypeName == "TabBar")
                    Write(bar, "currentIndex", (double)Document[bar].Children.IndexOf(id));
                break;
            case "SpinBox":
            {
                var r = Layout.SceneRect(id);
                var step = Layout.Number(id, "stepSize", 1);
                var value = Layout.Number(id, "value");
                var button = Math.Min(r.Height, r.Width / 3);
                var delta = _pressAt.X < r.X + button ? -step : _pressAt.X > r.Right - button ? step : 0;
                if (delta != 0)
                {
                    Write(id, "value", Math.Clamp(value + delta, Layout.Number(id, "from"), Layout.Number(id, "to", 99)));
                    RunHandler(id, "onValueModified");
                }
                break;
            }
            case "MenuItem":
                if (Layout.Bool(id, "checkable"))
                    Write(id, "checked", !Layout.Bool(id, "checked"));
                RunHandler(id, "onTriggered");
                RunHandler(id, "onClicked");
                if (Document.Ancestors(id).FirstOrDefault(a => a.TypeName == "Menu") is { } menu)
                    Close(menu.Id);
                return;
            case "ComboBox":
            {
                // Each click shows the next entry, as picking from the list would.
                var count = Layout.Get(id, "model") switch
                {
                    IEnumerable<object?> list when Layout.Get(id, "model") is not string => list.Count(),
                    double n => (int)n,
                    _ => 0,
                };
                if (count > 0)
                {
                    Write(id, "currentIndex", (double)(((int)Layout.Number(id, "currentIndex") + 1) % count));
                    RunHandler(id, "onActivated");
                }
                break;
            }
        }
        RunHandler(id, "onClicked");
    }

    private string? DragProp(ItemId id, string name) => Handler(Document[id], name)?.Trim();

    private ItemId? DragTarget(ItemId id) =>
        Document[id].TypeName == "MouseArea" && DragProp(id, "drag.target") is { } target
            ? target == "parent" ? Document[id].Parent : Document.FindByName(target)?.Id
            : null;

    private double Clamp(ItemId area, string axis, double value)
    {
        double? Bound(string name) => Layout.Get(area, $"drag.{name}{axis}") is double d ? d : null;
        if (Bound("minimum") is { } min)
            value = Math.Max(min, value);
        if (Bound("maximum") is { } max)
            value = Math.Min(max, value);
        return value;
    }

    private double Fraction(ItemId id, string prop)
    {
        var (from, to) = (Layout.Number(id, "from"), Layout.Number(id, "to", 1));
        return to == from ? 0 : (Layout.Number(id, prop) - from) / (to - from);
    }

    /// <summary>Where along a slider (0 to 1) a point is, or for a dial, its angle.</summary>
    private double SliderFraction(ItemId id, double x, double y)
    {
        var r = Layout.SceneRect(id);
        if (Document[id].TypeName == "Dial")
        {
            // Dials turn from -140° to 140° around 12 o'clock.
            var angle = Math.Atan2(x - (r.X + r.Width / 2), -(y - (r.Y + r.Height / 2))) * 180 / Math.PI;
            return Math.Clamp((angle + 140) / 280, 0, 1);
        }
        const double handle = 28;
        return Layout.Text(id, "orientation").EndsWith("Vertical", StringComparison.Ordinal)
            ? Math.Clamp(1 - (y - r.Y - handle / 2) / Math.Max(1, r.Height - handle), 0, 1)
            : Math.Clamp((x - r.X - handle / 2) / Math.Max(1, r.Width - handle), 0, 1);
    }

    private void SlideTo(ItemId id, double x, double y)
    {
        var (from, to) = (Layout.Number(id, "from"), Layout.Number(id, "to", 1));
        var value = from + (to - from) * SliderFraction(id, x, y);
        var step = Layout.Number(id, "stepSize");
        if (step > 0)
            value = from + Math.Round((value - from) / step) * step;
        var prop = Document[id].TypeName == "RangeSlider" ? _rangeHandle ?? "first.value" : "value";
        if (Document[id].TypeName == "RangeSlider")
            value = prop == "first.value" ? Math.Min(value, Layout.Number(id, "second.value", to)) : Math.Max(value, Layout.Number(id, "first.value", from));
        Write(id, prop, value);
        RunHandler(id, "onMoved");
    }

    // ---- Keys ----

    /// <summary>A key was pressed: typed text goes to the focused text field, and the focused item's
    /// <c>Keys.on…Pressed</c> handlers run. <paramref name="key"/> is Qt's key code.</summary>
    public bool KeyDown(int key, string? text)
    {
        if (key == QtKeys.Escape && OpenPopups().LastOrDefault() is { } top && ClosesOn(top, "CloseOnEscape"))
        {
            Close(top);
            Refresh();
            return true;
        }
        var target = Focus ?? Document.AllItems().Where(i => Layout.Bool(i.Id, "focus")).Select(i => (ItemId?)i.Id).LastOrDefault();
        if (target is not { } id)
            return false;
        var item = Document[id];
        var handled = false;
        if (Editable.Contains(item.TypeName) && !Layout.Bool(id, "readOnly"))
        {
            var value = Layout.Text(id, "text");
            var changed = value;
            if (key == QtKeys.Backspace && value.Length > 0)
                changed = value[..^1];
            else if (key is QtKeys.Return or QtKeys.Enter)
            {
                if (item.TypeName is "TextArea" or "TextEdit")
                    changed = value + "\n";
                else
                    RunHandler(id, "onAccepted");
            }
            else if (!string.IsNullOrEmpty(text) && !char.IsControl(text[0]))
                changed = value + text;
            if (changed != value)
            {
                Write(id, "text", changed);
                RunHandler(id, "onTextEdited");
                RunHandler(id, "onTextChanged");
            }
            handled = true;
        }
        Runtime.SetEventGlobal("event", new Dictionary<string, object?> { ["key"] = (double)key, ["text"] = text ?? "", ["modifiers"] = 0.0, ["accepted"] = false, ["isAutoRepeat"] = false });
        var specific = QtKeys.HandlerName(key);
        foreach (var name in specific is null ? ["Keys.onPressed"] : new[] { $"Keys.on{specific}Pressed", "Keys.onPressed" })
        {
            if (Handler(item, name) is { } body)
            {
                RunCode(id, name, body, "event");
                handled = true;
                if (Runtime.ReadEventGlobal("event", "accepted") is true)
                    break;
            }
        }
        Refresh();
        return handled;
    }

    // ---- Wheel ----

    /// <summary>Pixels a wheel notch (120 eighths of a degree) scrolls.</summary>
    public const double WheelStep = 50;

    /// <summary>A wheel turn at a point in scene coordinates; <paramref name="deltaX"/> and <paramref name="deltaY"/>
    /// are Qt's angle delta, positive away from the user. A MouseArea's <c>onWheel</c> gets it first, unless it
    /// leaves <c>wheel.accepted</c> false; else the topmost Flickable, ScrollView, ListView or GridView that can
    /// still move scrolls.</summary>
    public bool Wheel(double x, double y, double deltaX, double deltaY)
    {
        foreach (var id in ItemsAt(x, y))
        {
            var item = Document[id];
            if (item.TypeName == "MouseArea" && Layout.Bool(id, "enabled", true) && Handler(item, "onWheel") is { } body)
            {
                var r = Layout.SceneRect(id);
                Runtime.SetEventGlobal("wheel", new Dictionary<string, object?>
                {
                    ["angleDelta"] = new Dictionary<string, object?> { ["x"] = deltaX, ["y"] = deltaY },
                    ["pixelDelta"] = new Dictionary<string, object?> { ["x"] = 0.0, ["y"] = 0.0 },
                    ["x"] = x - r.X, ["y"] = y - r.Y, ["modifiers"] = 0.0, ["accepted"] = true,
                });
                RunCode(id, "onWheel", body, "wheel");
                if (Runtime.ReadEventGlobal("wheel", "accepted") is not false)
                {
                    Refresh();
                    return true;
                }
                continue;
            }
            if (SceneLayout.Scrolls(item.TypeName) && Layout.Bool(id, "interactive", true) && Scroll(id, deltaX, deltaY))
            {
                Refresh();
                return true;
            }
        }
        return false;
    }

    /// <summary>Moves a scrolling item's content, within its extent. False when it is already at the end.</summary>
    private bool Scroll(ItemId id, double deltaX, double deltaY)
    {
        var view = Layout.Geometry(id);
        var content = Layout.ScrollExtent(id);
        var horizontal = Layout.Text(id, "orientation") == "ListView.Horizontal";
        // A plain wheel moves a horizontal list sideways.
        if (horizontal && deltaX == 0)
            (deltaX, deltaY) = (deltaY, 0);
        var moved = false;
        foreach (var (prop, delta, extent, size) in new[] { ("contentX", deltaX, content.X, view.Width), ("contentY", deltaY, content.Y, view.Height) })
        {
            if (delta == 0)
                continue;
            var max = Math.Max(0, extent - size);
            var current = Layout.Number(id, prop);
            var next = Math.Clamp(current - delta / 120 * WheelStep, 0, max);
            if (Math.Abs(next - current) < 0.01)
                continue;
            Write(id, prop, next);
            RunHandler(id, $"on{char.ToUpperInvariant(prop[0])}{prop[1..]}Changed");
            moved = true;
        }
        return moved;
    }

    /// <summary>Runs code against the running design, as the Output view's prompt would.</summary>
    public void Execute(ItemId self, string script)
    {
        Runtime.Run(Layout, self, script);
        Refresh();
    }

    /// <summary>Evaluates everything again, after values from outside the design changed, such as simulated data.</summary>
    public void RefreshValues() => Refresh();

    private void Refresh()
    {
        Rebuild();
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
        // Open popups are above everything; below a modal one nothing takes the pointer.
        var found = new List<ItemId>();
        var open = OpenPopups();
        var modal = open.FindLastIndex(p => Layout.Bool(p, "modal"));
        if (modal < 0)
            Visit(Document.RootId, top: true);
        foreach (var popup in open.Skip(Math.Max(modal, 0)))
            Visit(popup, top: true);
        found.Reverse();
        return found;

        void Visit(ItemId id, bool top = false)
        {
            var item = Document[id];
            if (!Layout.IsVisual(item) || !Layout.Bool(id, "visible", true) || (!top && Popups.IsPopup(item.TypeName)))
                return;
            var inside = Layout.SceneRect(id).Contains(x, y);
            if (inside)
                found.Add(id);
            // What a clipping item cuts off takes no pointer.
            if (!inside && (Layout.Bool(id, "clip") || item.TypeName is "ScrollView" or "SwipeView" or "StackView"))
                return;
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
        var argument = name is "onPressed" or "onReleased" or "onClicked" or "onPositionChanged" ? "mouse" : null;
        RunCode(id, name, Handler(Document[id], name), argument);
        // `Connections { target: id; function onClicked() { ... } }` elsewhere in the design.
        _connections ??= SignalConnections.All(Document)
            .SelectMany(c => c.Connection.Handlers.Select(h => (Target: c.Connection.TargetItem(Document, c.Holder), c.Holder, Handler: h)))
            .Where(c => c.Target is not null)
            .ToList();
        foreach (var (_, holder, handler) in _connections.Where(c => c.Target == id && c.Handler.Signal == name))
            RunCode(holder, $"Connections.{name}", SignalConnections.Callable(handler), argument);
    }

    private List<(ItemId? Target, ItemId Holder, ConnectionHandler Handler)>? _connections;

    private void RunCode(ItemId id, string name, string? body, string? argument = null, SceneLayout? layout = null)
    {
        layout ??= Layout;
        if (body is null)
            return;
        try
        {
            // `onClicked: (mouse) => { ... }` and `function (mouse) { ... }` are called with the event; anything else
            // runs as statements, with the event as a global (`mouse`, `event`).
            var called = body.StartsWith('(') && body.Contains("=>") || body.StartsWith("function", StringComparison.Ordinal)
                || System.Text.RegularExpressions.Regex.IsMatch(body, @"^[A-Za-z_]\w*\s*=>");
            var script = called
                ? $"({body})({argument ?? ""})"
                : body.StartsWith('{') ? body[1..^1] : body;
            Runtime.Run(layout, id, script);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Runtime.Output.Add(new ConsoleMessage("error", $"{layout.Document[id].Name}.{name}: {e.Message}"));
        }
    }
}
