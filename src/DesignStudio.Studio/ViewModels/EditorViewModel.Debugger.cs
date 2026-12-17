using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Runtime;

namespace DesignStudio.Studio.ViewModels;

/// <summary>A breakpoint in the Debugger view: its line and the code on it.</summary>
public sealed record BreakpointViewModel(int Line, string Code)
{
    public string LineText => $"Line {Line}";
}

/// <summary>An expression the Debugger view evaluates at each pause.</summary>
public sealed partial class WatchViewModel(string expression) : ObservableObject
{
    public string Expression { get; } = expression;

    [ObservableProperty]
    public partial string Result { get; set; } = "—";
}

/// <summary>
/// The QML debugger, ported from the Rust editor's Debugger view: ▶ Debug runs the design in Play mode under
/// <see cref="ScriptDebugger"/>, which stops at the breakpoints set in the Code view (F9) and shows the call stack,
/// the variables in scope and the watched expressions. While paused the editor runs its own message loop, so the
/// window keeps working until Continue or a step.
/// </summary>
public sealed partial class EditorViewModel
{
    private readonly SortedSet<int> _breakpointLines = [];
    private ScriptDebugger? _debugger;
    private CancellationTokenSource? _resume;
    private DebugAction _nextAction;
    private DebugPause? _pause;

    public ObservableCollection<BreakpointViewModel> Breakpoints { get; } = [];
    public ObservableCollection<DebugFrame> CallStack { get; } = [];
    public ObservableCollection<DebugVariable> Variables { get; } = [];
    public ObservableCollection<WatchViewModel> Watches { get; } = [];

    /// <summary>Raised when the debugger pauses, so the window shows the Debugger view and the line.</summary>
    public event EventHandler? DebuggerPaused;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DebugStatus))]
    [NotifyCanExecuteChangedFor(nameof(ContinueCommand), nameof(StepOverCommand), nameof(StepIntoCommand), nameof(StepOutCommand))]
    public partial bool IsPaused { get; set; }

    /// <summary>The line (from 1) the design's code is paused at, or 0.</summary>
    [ObservableProperty]
    public partial int PausedLine { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DebugStatus))]
    public partial bool IsDebugging { get; set; }

    [ObservableProperty]
    public partial string WatchText { get; set; } = "";

    public string DebugStatus => IsPaused && _pause is { } pause
        ? $"Paused at line {pause.Line} in {pause.Function}"
        : IsDebugging ? "Running. Interact with the design to reach a breakpoint." : "Set breakpoints in the Code view (F9), then ▶ Debug.";

    /// <summary>Sets or clears a breakpoint on a line (from 1) of the Code view.</summary>
    public void ToggleBreakpoint(int line)
    {
        if (line < 1)
            return;
        if (!_breakpointLines.Remove(line))
            _breakpointLines.Add(line);
        _debugger?.SetBreakpoint(line, _breakpointLines.Contains(line));
        RefreshBreakpoints();
    }

    [RelayCommand]
    private void RemoveBreakpoint(BreakpointViewModel breakpoint) => ToggleBreakpoint(breakpoint.Line);

    /// <summary>The breakpoints, under the Code view.</summary>
    public string BreakpointsText => _breakpointLines.Count == 0
        ? "F9 sets a breakpoint on the caret's line."
        : $"● Breakpoints on line{(_breakpointLines.Count == 1 ? "" : "s")} {string.Join(", ", _breakpointLines)} · F9 at the caret toggles one";

    /// <summary>Sets or clears a breakpoint on the line the Code view's caret is on.</summary>
    public void ToggleBreakpointAt(int caretIndex) =>
        ToggleBreakpoint(1 + CodeText.AsSpan(0, Math.Clamp(caretIndex, 0, CodeText.Length)).Count('\n'));

    private void RefreshBreakpoints()
    {
        OnPropertyChanged(nameof(BreakpointsText));
        var lines = CodeText.Split('\n');
        Breakpoints.Clear();
        foreach (var line in _breakpointLines)
            Breakpoints.Add(new BreakpointViewModel(line, line <= lines.Length ? lines[line - 1].Trim() : ""));
    }

    /// <summary>Runs the design under the debugger, from the start.</summary>
    [RelayCommand]
    private void StartDebugging()
    {
        if (IsPaused)
            return;
        StopPlay();
        var debugger = new ScriptDebugger { Text = CodeText, Paused = OnPaused };
        foreach (var line in _breakpointLines)
            debugger.SetBreakpoint(line, true);
        _debugger = debugger;
        IsDebugging = true;
        Output.Add($"--- {DateTime.Now:T} Debugging {(FilePath is null ? "Untitled.qml" : Path.GetFileName(FilePath))}");
        StartPlay(new ScriptRuntime(debugger));
    }

    [RelayCommand(CanExecute = nameof(IsPaused))]
    private void Continue() => Resume(DebugAction.Continue);

    [RelayCommand(CanExecute = nameof(IsPaused))]
    private void StepOver() => Resume(DebugAction.StepOver);

    [RelayCommand(CanExecute = nameof(IsPaused))]
    private void StepInto() => Resume(DebugAction.StepInto);

    [RelayCommand(CanExecute = nameof(IsPaused))]
    private void StepOut() => Resume(DebugAction.StepOut);

    /// <summary>Stops debugging: paused code runs on without stopping, then the design stops.</summary>
    [RelayCommand]
    private void StopDebugging()
    {
        StopPlay();
        EndDebugging();
    }

    private void EndDebugging()
    {
        _debugger = null;
        IsDebugging = false;
        PausedLine = 0;
        CallStack.Clear();
        Variables.Clear();
        foreach (var watch in Watches)
            watch.Result = "—";
    }

    [RelayCommand]
    private void AddWatch()
    {
        var expression = WatchText.Trim();
        if (expression.Length == 0)
            return;
        var watch = new WatchViewModel(expression);
        if (_pause is { } pause && IsPaused)
            watch.Result = pause.Evaluate(expression);
        Watches.Add(watch);
        WatchText = "";
    }

    [RelayCommand]
    private void RemoveWatch(WatchViewModel watch) => Watches.Remove(watch);

    private void Resume(DebugAction action)
    {
        if (!IsPaused)
            return;
        _nextAction = action;
        _resume?.Cancel();
    }

    /// <summary>The debugger paused: show where, then wait in a nested message loop for Continue or a step.</summary>
    private DebugAction OnPaused(DebugPause pause)
    {
        _pause = pause;
        CallStack.Clear();
        foreach (var frame in pause.Stack)
            CallStack.Add(frame);
        Variables.Clear();
        foreach (var variable in pause.Locals)
            Variables.Add(variable);
        foreach (var watch in Watches)
            watch.Result = pause.Evaluate(watch.Expression);
        PausedLine = pause.Line;
        IsPaused = true;
        Status = DebugStatus;
        DebuggerPaused?.Invoke(this, EventArgs.Empty);
        _nextAction = DebugAction.Continue;
        using var resume = _resume = new CancellationTokenSource();
        try
        {
            Avalonia.Threading.Dispatcher.UIThread.MainLoop(resume.Token);
        }
        finally
        {
            _resume = null;
            IsPaused = false;
            PausedLine = 0;
            _pause = null;
            OnPropertyChanged(nameof(DebugStatus));
        }
        return _nextAction;
    }
}
