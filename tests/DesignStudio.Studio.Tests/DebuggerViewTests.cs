using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DesignStudio.Player;
using DesignStudio.Runtime;
using DesignStudio.Studio.Controls;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class DebuggerViewTests
{
    private const string Design = """
        import QtQuick

        Rectangle {
            id: root
            width: 320
            height: 200
            color: "#1e293b"
            property int count: 0

            function bump(by) {
                var next = count + by
                count = next
            }

            Text {
                id: label
                x: 24
                y: 24
                color: "white"
                text: "Clicked " + root.count + " times"
            }

            MouseArea {
                anchors.fill: parent
                onClicked: {
                    var step = 2
                    root.bump(step)
                    console.log("count", root.count)
                }
            }
        }

        """;


    private static void Save(Window window, string name)
    {
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        window.CaptureRenderedFrame()!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, name));
#pragma warning restore CS0618
    }

    [AvaloniaFact]
    public void TheDebuggerStopsAtBreakpointsAndSteps()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        // As typed in the Code view, applied without waiting.
        editor.CodeText = Design;
        editor.ApplyCode(Design);
        Dispatcher.UIThread.RunJobs();
        var code = editor.CodeText;
        int LineOf(string text) => code.Split('\n').ToList().FindIndex(l => l.Contains(text)) + 1;
        var step = LineOf("var step = 2");
        editor.ToggleBreakpointAt(code.IndexOf("var step = 2", StringComparison.Ordinal) + 3);
        Assert.Equal([step], editor.Breakpoints.Select(b => b.Line));
        Assert.Equal("var step = 2", editor.Breakpoints[0].Code);
        Assert.Contains($"line {step}", editor.BreakpointsText);

        editor.StartDebuggingCommand.Execute(null);
        Assert.True(editor.IsDebugging);
        Assert.NotNull(editor.Session);

        var seen = new List<(int Line, string Status, string[] Stack, string[] Variables, string[] Watches)>();
        editor.DebuggerPaused += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            Assert.True(editor.IsPaused);
            seen.Add((editor.PausedLine, editor.DebugStatus, editor.CallStack.Select(f => f.Function).ToArray(),
                editor.Variables.Select(v => $"{v.Name}={v.Value}").ToArray(), editor.Watches.Select(w => w.Result).ToArray()));
            switch (seen.Count)
            {
                case 1:
                    editor.WatchText = "count + 100";
                    editor.AddWatchCommand.Execute(null);
                    editor.StepOverCommand.Execute(null);
                    break;
                case 2:
                    Dispatcher.UIThread.RunJobs();
                    Save(window, "studio-debugger.png");
                    editor.StepIntoCommand.Execute(null);
                    break;
                case 3:
                    editor.StepOutCommand.Execute(null);
                    break;
                default:
                    editor.ContinueCommand.Execute(null);
                    break;
            }
        });
        editor.Session!.Click(100, 100);
        Dispatcher.UIThread.RunJobs();

        Assert.False(editor.IsPaused);
        Assert.Equal([step, step + 1, LineOf("var next"), step + 2], seen.Select(s => s.Line));
        Assert.Equal($"Paused at line {step} in (handler)", seen[0].Status);
        Assert.Equal(["step=2"], seen[1].Variables);
        Assert.Equal(["100"], seen[1].Watches);
        Assert.Equal(["bump", "(handler)"], seen[2].Stack);
        Assert.Contains("by=2", seen[2].Variables);
        Assert.Equal(["102"], seen[3].Watches);
        Assert.Contains("count 2", editor.Output);

        // Without breakpoints it runs on; Stop ends it.
        editor.RemoveBreakpointCommand.Execute(editor.Breakpoints[0]);
        Assert.Empty(editor.Breakpoints);
        editor.Session!.Click(100, 100);
        Assert.Equal(4, seen.Count);
        Assert.Equal(4.0, editor.Session!.Layout.Get(editor.Document.RootId, "count"));
        editor.StopDebuggingCommand.Execute(null);
        Assert.False(editor.IsDebugging);
        Assert.Null(editor.Session);
        window.Close();
    }

    [AvaloniaFact]
    public void ThePerformanceViewTimesTheCanvasFrames()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var canvas = window.GetVisualDescendants().OfType<DesignCanvas>().First();
        editor.ToggleRecordingCommand.Execute(null);
        Assert.Equal("■ Stop", editor.RecordLabel);
        canvas.Refresh();
        window.CaptureRenderedFrame();
        Assert.NotEmpty(editor.Frames);
        Assert.All(editor.Frames, f => Assert.True(f.Frame.TotalMs >= 0));

        // A steady run with a few slow frames, to show the chart.
        editor.ClearFramesCommand.Execute(null);
        for (var i = 0; i < 180; i++)
        {
            var slow = i % 45 == 30;
            editor.AddFrame(new FrameTiming(i % 3 == 0 ? 0.6 : 0.2, slow ? 14 : 2 + i % 5 * 0.4, slow ? 9 : 4 + i % 7 * 0.3), i * 16.7);
        }
        Assert.Equal(180, editor.FrameStats.Frames);
        Assert.Equal(4, editor.FrameStats.OverBudget);
        Assert.Equal(60, editor.FrameStats.Fps);
        Assert.Equal("23.6 ms", editor.WorstText);
        editor.ToggleRecordingCommand.Execute(null);
        // Not recording, frames are not kept.
        editor.AddFrame(new FrameTiming(0, 1, 1));
        Assert.Equal(180, editor.Frames.Count);

        editor.ShowView("Performance");
        Dispatcher.UIThread.RunJobs();
        Save(window, "studio-performance.png");
        window.Close();
    }
}
