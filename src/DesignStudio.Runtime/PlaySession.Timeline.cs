using DesignStudio.Scene;

namespace DesignStudio.Runtime;

/// <summary>The running design's keyframe timeline: the first enabled one shows its current frame, which a
/// running <c>TimelineAnimation</c> moves, a state's <c>PropertyChanges</c> hold or play, a
/// <c>currentFrame</c> binding follows, and code sets (<c>timeline.currentFrame = 500</c>, <c>intro.start()</c>).</summary>
public sealed partial class PlaySession
{
    private Timeline? _timeline;
    private double _frame;
    private bool _frameWritten;
    private (TimelineAnimation Animation, double Start)? _playing;

    /// <summary>The timeline shown, if any.</summary>
    public Timeline? Timeline => _timeline;

    /// <summary>The frame the timeline shows now.</summary>
    public double CurrentFrame => _frame;

    private bool TimelinePlaying => _playing is not null;

    private void StartTimeline()
    {
        _timeline = Timelines.All(Document).FirstOrDefault(t => t.Enabled);
        if (_timeline is not { } timeline)
            return;
        _frame = timeline.StartFrame;
        if (timeline.Animations.FirstOrDefault(a => a.Running) is { } running)
            Play(running);
        Runtime.DefineHostObject(timeline.Name,
            name => name switch
            {
                "currentFrame" => _frame,
                "startFrame" => timeline.StartFrame,
                "endFrame" => timeline.EndFrame,
                "enabled" => true,
                _ => null,
            },
            (name, value) =>
            {
                if (name == "currentFrame" && value is double frame)
                {
                    _frame = frame;
                    _frameWritten = true;
                    _playing = null;
                }
            },
            new Dictionary<string, Action>());
        foreach (var animation in timeline.Animations)
        {
            var a = animation;
            Runtime.DefineHostObject(a.Name,
                name => name switch
                {
                    "running" => _playing?.Animation == a,
                    "from" => a.From,
                    "to" => a.To,
                    "duration" => a.Duration,
                    _ => null,
                },
                (name, value) =>
                {
                    if (name == "running")
                    {
                        if (value is true)
                            Play(a);
                        else if (_playing?.Animation == a)
                            _playing = null;
                    }
                },
                new Dictionary<string, Action>
                {
                    ["start"] = () => Play(a),
                    ["restart"] = () => Play(a),
                    ["stop"] = () => _playing = _playing?.Animation == a ? null : _playing,
                });
        }
    }

    private void Play(TimelineAnimation animation)
    {
        _playing = (animation, _clock);
        _frame = animation.From;
    }

    /// <summary>Moves a playing animation to the clock; when it ends it may switch the root's state.</summary>
    private void StepTimeline()
    {
        if (_playing is not var (animation, start))
            return;
        var (frame, finished) = animation.FrameAt(_clock - start);
        _frame = frame;
        if (!finished)
            return;
        _playing = null;
        if (animation.FinishedState is { } state)
            Write(Document.RootId, "state", state);
    }

    /// <summary>What a state does with the timeline on entering it: hold a frame or play an animation.</summary>
    private void EnterTimelineState(StateId? state)
    {
        if (_timeline is not { } timeline || state is not { } sid || Document.GetState(sid) is not { } s)
            return;
        foreach (var change in s.Kept)
        {
            if (change.Target == timeline.Name && change.Prop == "currentFrame" && double.TryParse(change.Value,
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var frame))
            {
                _playing = null;
                _frame = frame;
            }
            else if (change.Prop == "running" && change.Value == "true"
                     && timeline.Animations.FirstOrDefault(a => a.Name == change.Target) is { } animation)
                Play(animation);
        }
    }

    /// <summary>The frame to show: a <c>currentFrame</c> binding's value, unless code or an animation set it.</summary>
    private double FrameFor(Scene.Eval.SceneLayout probe)
    {
        if (_timeline is { FrameBinding: { } binding } && !_frameWritten && _playing is null
            && Runtime.Evaluate(probe, Document.RootId, binding) is double frame)
            _frame = frame;
        return _frame;
    }
}
