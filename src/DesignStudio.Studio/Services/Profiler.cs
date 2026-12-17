using DesignStudio.Player;

namespace DesignStudio.Studio.Services;

/// <summary>A timed frame and when it was drawn, in milliseconds since recording started.</summary>
public sealed record FrameSample(FrameTiming Frame, double At);

/// <summary>What the Performance view shows above its chart.</summary>
public sealed record FrameStats(int Frames, int Fps, double AverageMs, double WorstMs, int OverBudget);

/// <summary>The Performance view's numbers, ported from the Rust editor's <c>profiler.rs</c>: that one reads Qt's
/// scene graph timing; here the canvas times its own frames.</summary>
public static class Profiler
{
    /// <summary>A frame's budget at 60 frames a second, in milliseconds.</summary>
    public const double BudgetMs = 1000.0 / 60;

    /// <summary>The most frames kept.</summary>
    public const int Capacity = 600;

    public static FrameStats Stats(IReadOnlyList<FrameSample> samples)
    {
        if (samples.Count == 0)
            return new FrameStats(0, 0, 0, 0, 0);
        var last = samples[^1].At;
        return new FrameStats(
            samples.Count,
            samples.Count(s => s.At > last - 1000),
            samples.Average(s => s.Frame.TotalMs),
            samples.Max(s => s.Frame.TotalMs),
            samples.Count(s => s.Frame.TotalMs > BudgetMs));
    }
}
