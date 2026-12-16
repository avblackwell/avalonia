using DesignStudio.Scene;

namespace DesignStudio.Runtime;

/// <summary>Standalone animations: <c>NumberAnimation on x { loops: Animation.Infinite }</c> runs from the start,
/// and one with an id runs when code calls <c>start()</c> or sets <c>running</c>, or when its <c>running</c>
/// binding turns true. Each frame sets the values its steps reach, as Qt's animations do.</summary>
public sealed partial class PlaySession
{
    private sealed class AnimationRun(StandaloneAnimation spec)
    {
        public StandaloneAnimation Spec { get; } = spec;
        public bool Running;
        public bool Paused;
        public double Start;
        public double PausedAt;
        public int Loop = -1;
        public readonly HashSet<int> Begun = [];
        public readonly Dictionary<int, (object? From, object? To)> Ends = [];
        public bool? LastBinding;
    }

    private readonly List<AnimationRun> _runs = [];

    private bool AnimationsRunning => _runs.Any(r => r.Running && !r.Paused);

    /// <summary>Reads the animations and names those with an id for code.</summary>
    private void DefineAnimations()
    {
        foreach (var spec in Animations.All(Document))
        {
            var run = new AnimationRun(spec);
            _runs.Add(run);
            if (spec.Name is not { Length: > 0 } name)
                continue;
            Runtime.DefineHostObject(name,
                prop => prop switch
                {
                    "running" => run.Running,
                    "paused" => run.Paused,
                    "loops" => (double)run.Spec.Loops,
                    "duration" => run.Spec.Length,
                    _ => null,
                },
                (prop, value) =>
                {
                    if (prop == "running" && value is bool on && on != run.Running)
                    {
                        if (on)
                            StartRun(run);
                        else
                            StopRun(run);
                    }
                },
                new Dictionary<string, Action>
                {
                    ["start"] = () => { if (!run.Running) StartRun(run); },
                    ["restart"] = () => { StopRun(run, quiet: true); StartRun(run); },
                    ["stop"] = () => StopRun(run),
                    ["pause"] = () => PauseRun(run, true),
                    ["resume"] = () => PauseRun(run, false),
                    ["complete"] = () => { if (run.Running) FinishRun(run); },
                });
        }
    }

    /// <summary>After <c>Component.onCompleted</c>: animations whose <c>running</c> holds start.</summary>
    private void StartAnimations()
    {
        foreach (var run in _runs)
            if (!run.Running && RunningBinding(run) is true)
                StartRun(run);
    }

    /// <summary>The value of an animation's <c>running</c> expression now, if it has one.</summary>
    private bool? RunningBinding(AnimationRun run)
    {
        if (run.Spec.Running is not { } source)
            return null;
        try
        {
            return Runtime.Evaluate(Layout, run.Spec.Holder, source) is true;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>Animations bound to a condition (<c>running: area.pressed</c>) start and stop as it changes.</summary>
    private void FollowRunningBindings()
    {
        foreach (var run in _runs)
        {
            if (run.Spec.Running is null or "true" or "false")
                continue;
            var now = RunningBinding(run);
            if (now == run.LastBinding)
                continue;
            run.LastBinding = now;
            if (now is true && !run.Running)
                StartRun(run);
            else if (now is false && run.Running)
                StopRun(run);
        }
    }

    private void StartRun(AnimationRun run)
    {
        run.Running = true;
        run.Paused = false;
        run.Start = _clock;
        run.Loop = -1;
        run.Begun.Clear();
        run.Ends.Clear();
        RunAnimationHandler(run, "onStarted");
        StepRun(run);
    }

    private void StopRun(AnimationRun run, bool quiet = false)
    {
        if (!run.Running)
            return;
        run.Running = false;
        run.Paused = false;
        if (!quiet)
            RunAnimationHandler(run, "onStopped");
    }

    private void PauseRun(AnimationRun run, bool pause)
    {
        if (!run.Running || run.Paused == pause)
            return;
        run.Paused = pause;
        if (pause)
            run.PausedAt = _clock;
        else
            run.Start += _clock - run.PausedAt;
    }

    /// <summary>Plays the rest of the current loop at once and stops, running <c>onFinished</c>.</summary>
    private void FinishRun(AnimationRun run)
    {
        Apply(run, double.PositiveInfinity);
        run.Running = false;
        run.Paused = false;
        RunAnimationHandler(run, "onStopped");
        RunAnimationHandler(run, "onFinished");
    }

    private void RunAnimationHandler(AnimationRun run, string name)
    {
        if (run.Spec.Handlers.TryGetValue(name, out var body))
            RunCode(run.Spec.Holder, $"{run.Spec.Name ?? run.Spec.Kind}.{name}", body);
    }

    private void StepAnimations()
    {
        foreach (var run in _runs.Where(r => r.Running && !r.Paused).ToList())
            StepRun(run);
    }

    /// <summary>Sets what the animation shows at the clock's time, finishing loops passed on the way.</summary>
    private void StepRun(AnimationRun run)
    {
        var length = run.Spec.Length;
        var local = _clock - run.Start;
        if (length <= 0)
        {
            FinishRun(run);
            return;
        }
        var loop = (int)Math.Floor(local / length);
        var loops = run.Spec.Loops;
        if (loops >= 0 && loop >= loops)
        {
            if (run.Loop < loops - 1 || run.Loop < 0)
                NextLoop(run, Math.Max(loops - 1, 0));
            FinishRun(run);
            return;
        }
        if (loop != run.Loop)
            NextLoop(run, loop);
        Apply(run, local - loop * length);
    }

    /// <summary>Ends the loop being shown and begins <paramref name="loop"/>.</summary>
    private void NextLoop(AnimationRun run, int loop)
    {
        if (run.Loop >= 0)
            Apply(run, double.PositiveInfinity);
        run.Loop = loop;
        run.Begun.Clear();
        run.Ends.Clear();
    }

    /// <summary>Sets each step that has begun by <paramref name="t"/> within the loop, in time order.</summary>
    private void Apply(AnimationRun run, double t)
    {
        var steps = run.Spec.Steps;
        foreach (var i in Enumerable.Range(0, steps.Count).OrderBy(i => steps[i].Start))
        {
            var step = steps[i];
            if (step.Start > t)
                continue;
            var target = step.Target is { } name ? Document.FindByName(name)?.Id : run.Spec.Holder;
            if (run.Begun.Add(i))
            {
                if (step.Script is { } script)
                {
                    RunCode(run.Spec.Holder, "ScriptAction", script);
                    continue;
                }
                if (target is not { } tid)
                    continue;
                var current = TryGet(tid, step.Property, out var shown) ? shown : Layout.Get(tid, step.Property);
                var from = step.From is { } f ? Value(run, f) : current;
                var to = step.To is { } e ? Value(run, e) : current;
                run.Ends[i] = Comparable(from ?? Unset(step.Property, to), to);
            }
            if (step.Script is not null || target is not { } id || !run.Ends.TryGetValue(i, out var ends))
                continue;
            var progress = step.Duration <= 0 ? 1 : Math.Clamp((t - step.Start) / step.Duration, 0, 1);
            _written[(id, step.Property)] = Mix(ends.From, ends.To, progress, step.Easing);
        }
    }

    private object? Value(AnimationRun run, string source)
    {
        try
        {
            return Runtime.Evaluate(Layout, run.Spec.Holder, source);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Runtime.Output.Add(new ConsoleMessage("error", $"{run.Spec.Name ?? run.Spec.Kind}: {source}: {e.Message}"));
            return null;
        }
    }

    /// <summary>What a property no one set starts from: Qt's default for <c>scale</c> and <c>opacity</c>, else zero.</summary>
    private static object? Unset(string prop, object? to) => to switch
    {
        double or int => prop is "scale" or "opacity" ? 1.0 : 0.0,
        _ => null,
    };

    /// <summary>Colors written as names or <c>#rrggbb</c> become colors when the other end is one, and whole numbers
    /// doubles, so the two ends can be mixed.</summary>
    private static (object? From, object? To) Comparable(object? from, object? to)
    {
        static object? Num(object? v) => v is int i ? (double)i : v;
        (from, to) = (Num(from), Num(to));
        if (from is Rgba && to is string ts && Rgba.Parse(ts) is { } tc)
            to = tc;
        if (to is Rgba && from is string fs && Rgba.Parse(fs) is { } fc)
            from = fc;
        if (from is string a && to is string b && Rgba.Parse(a) is { } ac && Rgba.Parse(b) is { } bc)
            (from, to) = (ac, bc);
        return (from, to);
    }
}
