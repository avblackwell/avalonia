using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Runtime;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

/// <summary>Simulated data: the singletons and placeholder objects with timers and code run against a clock, so the
/// design shows their values moving. The canvas header's ▶ Data button runs and pauses them.</summary>
public sealed partial class EditorViewModel
{
    private Simulation? _simulation;
    private Avalonia.Threading.DispatcherTimer? _simulationClock;
    private long _simulationLast;

    /// <summary>Raised when simulated values change, so the canvas evaluates the design again.</summary>
    public event EventHandler? SimulatedValuesChanged;

    /// <summary>The running simulation, if the file sees data with code.</summary>
    public Simulation? Simulation => _simulation;

    /// <summary>Whether the file sees simulated data with timers, so the ▶ Data button shows.</summary>
    public bool HasSimulation => _simulation is { HasTimers: true };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SimulationLabel))]
    public partial bool SimulationRunning { get; set; }

    public string SimulationLabel => SimulationRunning ? "❚❚ Data" : "▶ Data";

    [RelayCommand]
    private void ToggleSimulation() => SimulationRunning = !SimulationRunning;

    partial void OnSimulationRunningChanged(bool value)
    {
        _simulationClock?.Stop();
        _simulationClock = null;
        if (!value || _simulation is null)
            return;
        _simulationLast = System.Diagnostics.Stopwatch.GetTimestamp();
        _simulationClock = new Avalonia.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(33), Avalonia.Threading.DispatcherPriority.Background, (_, _) =>
        {
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(_simulationLast, now).TotalMilliseconds;
            _simulationLast = now;
            AdvanceSimulation(Math.Min(elapsed, 250));
        });
        _simulationClock.Start();
    }

    /// <summary>Reads the file's data again and starts it from the beginning, paused.</summary>
    private void StartSimulation()
    {
        SimulationRunning = false;
        _simulation = ReferenceEquals(Document.Types, TypeRegistry.Builtin) ? null : Simulation.For(Document.Types);
        OnPropertyChanged(nameof(HasSimulation));
        OnPropertyChanged(nameof(Simulation));
        if (_simulation is null)
            return;
        foreach (var error in _simulation.Errors)
            Output.Add($"Simulated data: {error}");
        PublishSimulation();
    }

    /// <summary>Moves the simulated data's clock on, as the ▶ Data button does once a frame.</summary>
    public void AdvanceSimulation(double milliseconds)
    {
        if (_simulation is not { } simulation)
            return;
        var errors = simulation.Errors.Count;
        var changed = simulation.Advance(milliseconds);
        foreach (var error in simulation.Errors.Skip(errors))
            Output.Add($"Simulated data: {error}");
        if (changed)
            PublishSimulation();
    }

    private void PublishSimulation()
    {
        if (_simulation is not { } simulation)
            return;
        Document.Types.Singletons = simulation.Singletons;
        Document.Types.Placeholders = simulation.Placeholders;
        if (!IsPaused)
            Session?.RefreshValues();
        // The canvas evaluates again, and its new layout refreshes Properties.
        SimulatedValuesChanged?.Invoke(this, EventArgs.Empty);
    }
}
