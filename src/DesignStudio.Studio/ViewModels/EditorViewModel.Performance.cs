using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Player;
using DesignStudio.Studio.Services;

namespace DesignStudio.Studio.ViewModels;

/// <summary>The Performance view: while recording, each frame the canvas draws is timed, split into the running
/// design's clock, bindings and handlers, and drawing, and charted against the 60 fps budget.</summary>
public sealed partial class EditorViewModel
{
    private long _recordingStart;

    public ObservableCollection<FrameSample> Frames { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RecordLabel))]
    public partial bool IsRecording { get; set; }

    public string RecordLabel => IsRecording ? "■ Stop" : "● Record";

    /// <summary>Raised when recording starts or stops, so the canvas times its frames.</summary>
    public event EventHandler? RecordingChanged;

    public FrameStats FrameStats => Profiler.Stats(Frames);

    public string FramesText => FrameStats.Frames.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public string FpsText => FrameStats.Fps.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public string AverageText => $"{FrameStats.AverageMs:0.0} ms";
    public string WorstText => $"{FrameStats.WorstMs:0.0} ms";
    public string OverBudgetText => FrameStats.OverBudget.ToString(System.Globalization.CultureInfo.InvariantCulture);
    public bool HasOverBudget => FrameStats.OverBudget > 0;

    [RelayCommand]
    private void ToggleRecording() => IsRecording = !IsRecording;

    partial void OnIsRecordingChanged(bool value)
    {
        if (value && Frames.Count == 0)
            _recordingStart = System.Diagnostics.Stopwatch.GetTimestamp();
        RecordingChanged?.Invoke(this, EventArgs.Empty);
        Status = value ? "Recording frames: use the canvas or play the design" : $"Recorded {Frames.Count} frames";
    }

    [RelayCommand]
    private void ClearFrames()
    {
        Frames.Clear();
        _recordingStart = System.Diagnostics.Stopwatch.GetTimestamp();
        NotifyFrameStats();
    }

    /// <summary>A frame the canvas drew while recording.</summary>
    public void AddFrame(FrameTiming frame) =>
        AddFrame(frame, System.Diagnostics.Stopwatch.GetElapsedTime(_recordingStart).TotalMilliseconds);

    public void AddFrame(FrameTiming frame, double at)
    {
        if (!IsRecording)
            return;
        if (Frames.Count >= Profiler.Capacity)
            Frames.RemoveAt(0);
        Frames.Add(new FrameSample(frame, at));
        NotifyFrameStats();
    }

    private void NotifyFrameStats()
    {
        foreach (var name in new[] { nameof(FrameStats), nameof(FramesText), nameof(FpsText), nameof(AverageText), nameof(WorstText), nameof(OverBudgetText), nameof(HasOverBudget) })
            OnPropertyChanged(name);
    }
}
