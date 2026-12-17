using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

/// <summary>The Curves view: the number properties of the current timeline as curves, frames across and values
/// up. The list picks the curves shown and locks curves against edits; in the graph a keyframe drags to another
/// frame and value, the selected one shows the handles of the spline into it, and a double-click on a curve adds
/// a keyframe. It shares the selected keyframe with the Timeline view.</summary>
public sealed partial class EditorViewModel
{
    public static readonly IReadOnlyList<string> CurveColors = ["#2d9cdb", "#f2994a", "#6fcf97", "#bb6bd9", "#eb5757", "#f2c94c", "#56ccf2"];

    public ObservableCollection<CurveTrackViewModel> CurveTracks { get; } = [];

    /// <summary>The timeline the Curves view draws.</summary>
    public Timeline? CurvesTimeline => ActiveTimeline?.Timeline;

    /// <summary>Raised when what the graph draws changed.</summary>
    public event EventHandler? CurvesChanged;

    private readonly HashSet<string> _hiddenCurves = [];
    private readonly HashSet<string> _lockedCurves = [];

    private static double? Number(PropValue value) => value switch
    {
        PropValue.Number n => n.Value,
        PropValue.Int i => i.Value,
        _ => null,
    };

    private void RefreshCurves()
    {
        var groups = CurvesTimeline?.Groups.Where(g => g.Keyframes.All(k => Number(k.Value) is not null)).ToList() ?? [];
        var labels = groups.Select(g => $"{g.Target}.{g.Property}").ToList();
        if (!labels.SequenceEqual(CurveTracks.Select(t => t.Label)))
        {
            CurveTracks.Clear();
            for (var i = 0; i < groups.Count; i++)
                CurveTracks.Add(new CurveTrackViewModel(this, groups[i].Target, groups[i].Property, CurveColors[i % CurveColors.Count],
                    !_hiddenCurves.Contains(labels[i]), _lockedCurves.Contains(labels[i])));
        }
        CurvesChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void CurveShownChanged(CurveTrackViewModel track)
    {
        if (track.IsShown)
            _hiddenCurves.Remove(track.Label);
        else
            _hiddenCurves.Add(track.Label);
        CurvesChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void CurveLockedChanged(CurveTrackViewModel track)
    {
        if (track.IsLocked)
            _lockedCurves.Add(track.Label);
        else
            _lockedCurves.Remove(track.Label);
    }

    private bool IsLocked(string target, string property) => _lockedCurves.Contains($"{target}.{property}");

    /// <summary>The curves drawn: each shown number track with its color.</summary>
    public IEnumerable<(KeyframeGroup Group, string Color)> ShownCurves()
    {
        if (CurvesTimeline is not { } timeline)
            yield break;
        foreach (var track in CurveTracks.Where(t => t.IsShown))
            if (timeline.Group(track.Target, track.Property) is { } group)
                yield return (group, track.Color);
    }

    /// <summary>The range of values the shown curves take, with some room around it.</summary>
    public (double Min, double Max) CurveValueRange()
    {
        var values = new List<double>();
        foreach (var (group, _) in ShownCurves())
        {
            values.AddRange(group.Keyframes.Select(k => Number(k.Value) ?? 0));
            // Curves that overshoot their keyframes, such as OutBack, are sampled too.
            for (var f = StartFrame; f <= EndFrame; f += Math.Max(1, (EndFrame - StartFrame) / 100))
                if (group.ValueAt(f) is { } v && Number(v) is { } n)
                    values.Add(n);
        }
        if (values.Count == 0)
            return (0, 100);
        var (min, max) = (values.Min(), values.Max());
        if (max - min < 1e-9)
            (min, max) = (min - 1, max + 1);
        var pad = (max - min) * 0.1;
        return (min - pad, max + pad);
    }

    public static double? CurveValue(KeyframeGroup group, double frame) => group.ValueAt(frame) is { } v ? Number(v) : null;

    public bool IsSelectedKeyframe(string target, string property, double frame) =>
        SelectedKeyframe is { } k && k.Track.Target == target && k.Track.Property == property && Timelines.SameFrame(k.Frame, frame);

    /// <summary>Selects the keyframe of a curve at a frame, as the Timeline view would.</summary>
    public void SelectCurveKeyframe(string target, string property, double frame) =>
        SelectedKeyframe = Tracks.SelectMany(t => t.Keys)
            .FirstOrDefault(k => k.Track.Target == target && k.Track.Property == property && Timelines.SameFrame(k.Frame, frame));

    /// <summary>Moves a keyframe to a frame and value, as one undo step. Locked curves stay as they are.</summary>
    public void MoveCurveKeyframe(string target, string property, double frame, double toFrame, double toValue)
    {
        if (IsLocked(target, property) || CurvesTimeline?.Group(target, property)?.At(frame) is not { } key)
            return;
        toFrame = Math.Clamp(Math.Round(toFrame), StartFrame, EndFrame);
        var value = key.Value is PropValue.Int ? (PropValue)new PropValue.Int((long)Math.Round(toValue)) : new PropValue.Number(Math.Round(toValue, 2));
        if (Timelines.SameFrame(toFrame, frame) && Equals(value, key.Value))
            return;
        EditTimeline($"Move keyframe of {target}.{property}",
            t => t.WithKeyframeMoved(target, property, frame, toFrame).WithKeyframe(target, property, toFrame, value));
        SelectCurveKeyframe(target, property, toFrame);
    }

    /// <summary>Adds a keyframe on a curve at a frame, at the value the curve has there.</summary>
    public void AddCurveKeyframe(string target, string property, double frame)
    {
        if (IsLocked(target, property) || CurvesTimeline?.Group(target, property) is not { } group)
            return;
        frame = Math.Clamp(Math.Round(frame), StartFrame, EndFrame);
        if (group.At(frame) is not null || group.ValueAt(frame) is not { } value)
            return;
        // Keep the shape: the keyframe gets the easing of the segment it splits.
        var next = group.Keyframes.FirstOrDefault(k => k.Frame > frame);
        EditTimeline($"Keyframe {target}.{property} at {Timelines.Format(frame)}", t =>
        {
            var added = t.WithKeyframe(target, property, frame, value is PropValue.Int i ? i : new PropValue.Number(Math.Round(Number(value) ?? 0, 2)));
            return next is null || next.Bezier is not null ? added : added.WithEasing(target, property, frame, next.Easing);
        });
        SelectCurveKeyframe(target, property, frame);
    }

    /// <summary>The handles of the spline into a keyframe, in the segment's 0..1 box, or null when it has no
    /// previous keyframe.</summary>
    public static (double X1, double Y1, double X2, double Y2)? SplineInto(KeyframeGroup group, double frame)
    {
        var i = group.Keyframes.ToList().FindIndex(k => Timelines.SameFrame(k.Frame, frame));
        if (i <= 0)
            return null;
        var key = group.Keyframes[i];
        var c = key.Bezier is { Count: 6 } curve ? curve : Easing.ApproximateBezier(key.Easing);
        return (c[0], c[1], c[2], c[3]);
    }

    /// <summary>Sets the spline into a keyframe from its handles in the segment's box.</summary>
    public void SetSplineInto(string target, string property, double frame, double x1, double y1, double x2, double y2)
    {
        if (IsLocked(target, property))
            return;
        double[] curve = [Math.Clamp(x1, 0, 1), Math.Round(y1, 4), Math.Clamp(x2, 0, 1), Math.Round(y2, 4), 1, 1];
        curve[0] = Math.Round(curve[0], 4);
        curve[2] = Math.Round(curve[2], 4);
        EditTimeline($"Shape curve into {target}.{property}", t => t.WithEasing(target, property, frame, "Linear", curve));
        SelectCurveKeyframe(target, property, frame);
    }

    private bool SelectedUnlocked => SelectedKeyframe is { } k && !IsLocked(k.Track.Target, k.Track.Property);

    /// <summary>Makes the segment into the selected keyframe a straight line.</summary>
    [RelayCommand]
    private void LinearIntoKeyframe()
    {
        if (SelectedUnlocked)
            SetKeyframeEasing("Linear");
    }

    /// <summary>Makes the segment into the selected keyframe an ease in and out, whose handles can be dragged.</summary>
    [RelayCommand]
    private void SplineIntoKeyframe()
    {
        if (SelectedUnlocked)
            SetKeyframeEasing(Easing.BezierName([0.42, 0, 0.58, 1, 1, 1]));
    }

    [RelayCommand]
    private void DeleteCurveKeyframe()
    {
        if (SelectedUnlocked)
            RemoveKeyframeCommand.Execute(null);
    }
}

/// <summary>A number track in the Curves view's list: shown or hidden, locked or not.</summary>
public sealed partial class CurveTrackViewModel(EditorViewModel editor, string target, string property, string color, bool shown, bool locked)
    : ObservableObject
{
    public string Target { get; } = target;
    public string Property { get; } = property;
    public string Label => $"{Target}.{Property}";
    public string Color { get; } = color;

    [ObservableProperty]
    public partial bool IsShown { get; set; } = shown;

    [ObservableProperty]
    public partial bool IsLocked { get; set; } = locked;

    partial void OnIsShownChanged(bool value) => editor.CurveShownChanged(this);

    partial void OnIsLockedChanged(bool value) => editor.CurveLockedChanged(this);
}
