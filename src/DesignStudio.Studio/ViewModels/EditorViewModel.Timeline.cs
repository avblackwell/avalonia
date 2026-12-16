using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

/// <summary>The Timeline view: keyframe timelines kept in the file as <c>Timeline</c> objects. The canvas
/// shows the current timeline at the current frame; with Record on, edits in the base state become
/// keyframes at that frame.</summary>
public sealed partial class EditorViewModel
{
    /// <summary>Pixels the track area is wide, from the start frame to the end frame.</summary>
    public const double TrackWidth = 600;

    public ObservableCollection<string> TimelineNames { get; } = [];

    public ObservableCollection<KeyframeTrackViewModel> Tracks { get; } = [];

    public IReadOnlyList<string> KeyframeEasings { get; } = Easing.NamedTypes().ToList();

    /// <summary>Properties of the selected item that can take keyframes.</summary>
    public ObservableCollection<string> KeyableProperties { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTimeline), nameof(CanvasTimeline))]
    public partial string? CurrentTimeline { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanvasTimeline), nameof(FrameText))]
    public partial double CurrentFrame { get; set; }

    [ObservableProperty]
    public partial bool Recording { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartFrameText))]
    public partial double StartFrame { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EndFrameText))]
    public partial double EndFrame { get; private set; } = 1000;

    [ObservableProperty]
    public partial string? PropertyToKey { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedKeyframe), nameof(SelectedEasing))]
    public partial KeyframeViewModel? SelectedKeyframe { get; set; }

    /// <summary>The selected keyframe's easing; setting it edits the keyframe.</summary>
    public string? SelectedEasing
    {
        get => SelectedKeyframe?.Easing;
        set
        {
            if (value is not null)
                SetKeyframeEasing(value);
        }
    }

    /// <summary>The frame range as typed; setting either edits the timeline.</summary>
    public string StartFrameText
    {
        get => Timelines.Format(StartFrame);
        set => SetFrameRange(value, Timelines.Format(EndFrame));
    }

    public string EndFrameText
    {
        get => Timelines.Format(EndFrame);
        set => SetFrameRange(Timelines.Format(StartFrame), value);
    }

    public bool HasTimeline => CurrentTimeline is not null;
    public bool HasSelectedKeyframe => SelectedKeyframe is not null;
    public string FrameText => Timelines.Format(Math.Round(CurrentFrame, 2));

    private Timelines.Kept? ActiveTimeline => CurrentTimeline is { } name ? Timelines.Find(Document, name) : null;

    /// <summary>What the canvas shows: the current timeline at the current frame, while designing.</summary>
    public TimelinePosition? CanvasTimeline =>
        Session is null && ActiveTimeline is { Timeline: { Enabled: true } timeline } ? new TimelinePosition(timeline, CurrentFrame) : null;

    partial void OnCurrentTimelineChanged(string? value) => RefreshTracks();

    partial void OnCurrentFrameChanged(double value)
    {
        RefreshPropertiesSoon();
        CurvesChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnSelectedKeyframeChanged(KeyframeViewModel? value)
    {
        foreach (var key in Tracks.SelectMany(t => t.Keys))
            key.IsSelected = key == value;
        if (value is not null)
            CurrentFrame = value.Frame;
        CurvesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RefreshTimelines()
    {
        var names = Timelines.All(Document).Select(t => t.Name).ToList();
        if (!names.SequenceEqual(TimelineNames))
        {
            TimelineNames.Clear();
            foreach (var name in names)
                TimelineNames.Add(name);
        }
        if (CurrentTimeline is null || !names.Contains(CurrentTimeline))
            CurrentTimeline = names.FirstOrDefault();
        else
            RefreshTracks();
        RefreshKeyable();
    }

    private void RefreshTracks()
    {
        var selected = SelectedKeyframe is { } s ? (s.Track.Target, s.Track.Property, s.Frame) : default;
        Tracks.Clear();
        SelectedKeyframe = null;
        if (ActiveTimeline?.Timeline is { } timeline)
        {
            StartFrame = timeline.StartFrame;
            EndFrame = timeline.EndFrame;
            var scale = TrackWidth / Math.Max(1, timeline.EndFrame - timeline.StartFrame);
            foreach (var group in timeline.Groups)
            {
                var track = new KeyframeTrackViewModel(group.Target, group.Property);
                foreach (var key in group.Keyframes)
                    track.Keys.Add(new KeyframeViewModel(track, key.Frame, key.Bezier is null ? key.Easing : Easing.BezierName(key.Bezier),
                        (key.Frame - timeline.StartFrame) * scale, key.Value.Display()));
                Tracks.Add(track);
            }
            SelectedKeyframe = Tracks.SelectMany(t => t.Keys)
                .FirstOrDefault(k => (k.Track.Target, k.Track.Property) == (selected.Target, selected.Property) && Timelines.SameFrame(k.Frame, selected.Frame));
        }
        OnPropertyChanged(nameof(CanvasTimeline));
        RefreshCurves();
    }

    private void RefreshKeyable()
    {
        KeyableProperties.Clear();
        if (Selection is not [var id] || Document.TypeOf(id) is not { } type)
            return;
        foreach (var spec in type.Props.Where(p => p.Kind is PropKind.NumberKind or PropKind.IntKind or PropKind.ColorKind or PropKind.BoolKind))
            KeyableProperties.Add(spec.Name);
        if (PropertyToKey is null || !KeyableProperties.Contains(PropertyToKey))
            PropertyToKey = KeyableProperties.FirstOrDefault();
    }

    /// <summary>Replaces the current timeline with <paramref name="edit"/>'s result as one undo step.</summary>
    private bool EditTimeline(string label, Func<Timeline, Timeline> edit)
    {
        if (ActiveTimeline is not { } kept)
            return false;
        var text = Timelines.Write(Document, edit(kept.Timeline));
        return text == kept.Text || Edit(label, [new Op.ReplacePreserved(kept.Holder, kept.Text, text)]);
    }

    [RelayCommand]
    private void AddTimeline()
    {
        var taken = Timelines.All(Document).Select(t => t.Name).ToHashSet();
        var name = "timeline";
        for (var n = 1; taken.Contains(name) || Document.FindByName(name) is not null; n++)
            name = $"timeline{n}";
        var timeline = Timeline.New(name) with
        {
            Animations = [new TimelineAnimation($"{name}Animation", 0, 1000, Duration: 1000)],
        };
        var ops = new List<Op>();
        var header = Timelines.WithImport(Document.Header);
        if (header != Document.Header)
            ops.Add(new Op.SetHeader(header));
        ops.Add(new Op.SetPreserved(Document.RootId, [.. Document.Root.Preserved, Timelines.Write(Document, timeline)]));
        if (Edit($"Add {name}", ops))
        {
            CurrentTimeline = name;
            CurrentFrame = 0;
        }
    }

    [RelayCommand]
    private void RemoveTimeline()
    {
        if (ActiveTimeline is not { } kept)
            return;
        var members = Document[kept.Holder].Preserved.Where(p => p != kept.Text).ToList();
        Edit($"Remove {kept.Timeline.Name}", [new Op.SetPreserved(kept.Holder, members)]);
    }

    /// <summary>Keys the chosen property of the selected item at the current frame, with the value it shows now.</summary>
    [RelayCommand]
    private void AddKeyframe()
    {
        if (Selection is not [var id] || PropertyToKey is not { } prop || LayoutProvider?.Invoke() is not { } layout)
            return;
        var value = layout.Get(id, prop) switch
        {
            double d => new PropValue.Number(Math.Round(d, 2)),
            Rgba c => new PropValue.Color(c),
            bool b => new PropValue.Bool(b),
            string s => (PropValue)new PropValue.String(s),
            _ => null,
        };
        if (value is null)
            return;
        var name = Document[id].Name;
        EditTimeline($"Keyframe {name}.{prop} at {FrameText}", t => t.WithKeyframe(name, prop, Math.Round(CurrentFrame), value));
    }

    [RelayCommand]
    private void RemoveKeyframe()
    {
        if (SelectedKeyframe is not { } key)
            return;
        EditTimeline($"Remove keyframe of {key.Track.Label}", t => t.WithoutKeyframe(key.Track.Target, key.Track.Property, key.Frame));
    }

    /// <summary>Sets how the selected keyframe's value moves from the one before it.</summary>
    public void SetKeyframeEasing(string easing)
    {
        if (SelectedKeyframe is not { } key || key.Easing == easing)
            return;
        var curve = Easing.BezierOf(easing);
        EditTimeline($"Ease {key.Track.Label}", t => t.WithEasing(key.Track.Target, key.Track.Property, key.Frame, curve is null ? easing : "Linear", curve));
    }

    /// <summary>Opens the easing curve editor on the selected keyframe's easing.</summary>
    [RelayCommand]
    private async Task EditKeyframeCurve()
    {
        if (SelectedKeyframe is not { } key || Dialogs is null)
            return;
        if (await Dialogs.EditEasingAsync(key.Easing, $"Easing into {key.Track.Label} at frame {Timelines.Format(key.Frame)}") is { } easing)
            SetKeyframeEasing(easing);
    }

    /// <summary>Opens the easing curve editor on a transition bar's easing.</summary>
    [RelayCommand]
    private async Task EditBarCurve(TransitionBarViewModel bar)
    {
        if (Dialogs is null || !bar.Editable)
            return;
        if (await Dialogs.EditEasingAsync(bar.Easing, $"Easing of {bar.Label}") is { } easing)
            bar.Easing = easing;
    }

    [RelayCommand]
    private void SelectKeyframe(KeyframeViewModel key) => SelectedKeyframe = key;

    /// <summary>The frame at a distance along the track, in whole frames within the range.</summary>
    public double FrameAtTrack(double left) =>
        Math.Clamp(Math.Round(StartFrame + left / TrackWidth * Math.Max(1, EndFrame - StartFrame)), StartFrame, EndFrame);

    /// <summary>Moves a keyframe to another frame, as one undo step; one already there is replaced.</summary>
    public void MoveKeyframe(KeyframeViewModel key, double frame)
    {
        frame = Math.Clamp(Math.Round(frame), StartFrame, EndFrame);
        if (Timelines.SameFrame(frame, key.Frame))
        {
            RefreshTracks();
            return;
        }
        var (target, prop) = (key.Track.Target, key.Track.Property);
        EditTimeline($"Move keyframe of {key.Track.Label}", t => t.WithKeyframeMoved(target, prop, key.Frame, frame));
        SelectedKeyframe = Tracks.SelectMany(t => t.Keys)
            .FirstOrDefault(k => k.Track.Target == target && k.Track.Property == prop && Timelines.SameFrame(k.Frame, frame));
    }

    [RelayCommand]
    private void PreviousKeyframe()
    {
        var frames = Tracks.SelectMany(t => t.Keys).Select(k => k.Frame).Where(f => f < CurrentFrame - 1e-6).ToList();
        if (frames.Count > 0)
            CurrentFrame = frames.Max();
    }

    [RelayCommand]
    private void NextKeyframe()
    {
        var frames = Tracks.SelectMany(t => t.Keys).Select(k => k.Frame).Where(f => f > CurrentFrame + 1e-6).ToList();
        if (frames.Count > 0)
            CurrentFrame = frames.Min();
    }

    /// <summary>Sets the timeline's frame range from typed text.</summary>
    public void SetFrameRange(string start, string end)
    {
        if (!double.TryParse(start, NumberStyles.Float, CultureInfo.InvariantCulture, out var s)
            || !double.TryParse(end, NumberStyles.Float, CultureInfo.InvariantCulture, out var e) || e <= s)
        {
            RefreshTracks();
            return;
        }
        EditTimeline("Set frame range", t => t with { StartFrame = s, EndFrame = e });
        CurrentFrame = Math.Clamp(CurrentFrame, s, e);
    }

    /// <summary>With Record on and the base state shown, an edit of these values becomes keyframes at the
    /// current frame. Returns false when it should edit the design as usual.</summary>
    private bool RecordKeyframes(string label, IReadOnlyList<(ItemId Id, string Prop, PropValue Value)> changes) =>
        Recording && CurrentState is null && ActiveTimeline is not null
        && EditTimeline(label, t => changes.Aggregate(t, (acc, c) => acc.WithKeyframe(Document[c.Id].Name, c.Prop, Math.Round(CurrentFrame), c.Value)));

    /// <summary>The ops that record a drag's values as keyframes on the timeline as it was when the drag began.</summary>
    private IReadOnlyList<Op>? RecordGesture(Timelines.Kept? before, IReadOnlyList<(ItemId Id, string Prop, double Value)> changes)
    {
        if (!Recording || CurrentState is not null || before is null)
            return null;
        var timeline = changes.Aggregate(before.Timeline,
            (acc, c) => acc.WithKeyframe(Document[c.Id].Name, c.Prop, Math.Round(CurrentFrame), new PropValue.Number(Math.Round(c.Value))));
        return [new Op.ReplacePreserved(before.Holder, before.Text, Timelines.Write(Document, timeline))];
    }
}

/// <summary>One property's keyframes in the Timeline view.</summary>
public sealed class KeyframeTrackViewModel(string target, string property)
{
    public string Target { get; } = target;
    public string Property { get; } = property;
    public string Label => $"{Target}.{Property}";
    public ObservableCollection<KeyframeViewModel> Keys { get; } = [];
}

/// <summary>A keyframe as a diamond on its track, <see cref="Left"/> pixels from the start frame.</summary>
public sealed partial class KeyframeViewModel(KeyframeTrackViewModel track, double frame, string easing, double left, string value) : ObservableObject
{
    public KeyframeTrackViewModel Track { get; } = track;
    public double Frame { get; } = frame;
    public string Easing { get; } = easing;
    /// <summary>Where the keyframe sits on its track; a drag moves it before the move is made.</summary>
    [ObservableProperty]
    public partial double Left { get; set; } = left;
    public string Tip => $"{Track.Label} = {value} at frame {Timelines.Format(Frame)} ({Easing})";

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}
