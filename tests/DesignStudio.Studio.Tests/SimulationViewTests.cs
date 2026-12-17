using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DesignStudio.Studio.Controls;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class SimulationViewTests
{
    private static string Example => Path.Combine(AppContext.BaseDirectory, "examples", "simulation", "Speed.qmlproject");

    [AvaloniaFact]
    public void SimulatedDataMovesTheDesignWhileItIsEdited()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        editor.OpenPath(Example);
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.HasSimulation);
        Assert.False(editor.SimulationRunning);
        var button = window.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.Name == "SimulateButton");
        Assert.True(button.IsVisible);
        Assert.Equal("▶ Data", button.Content);

        var canvas = window.GetVisualDescendants().OfType<DesignCanvas>().First();
        string Readout() => canvas.Layout!.Text(editor.Document.FindByName("readout")!.Id, "text");
        Assert.Equal("0 km/h", Readout());
        Assert.Equal("Speed · lap 1", canvas.Layout!.Text(editor.Document.FindByName("title")!.Id, "text"));

        // The clock moves it on, here by hand: 130 steps of the 20 ms timer, past the warning zone.
        editor.AdvanceSimulation(2600);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("130 km/h", Readout());
        Assert.Equal(416 * 130 / 200.0, canvas.Layout!.Geometry(editor.Document.FindByName("bar")!.Id).Width, 3);
        // Editing still works, and keeps the values.
        editor.Select([editor.Document.FindByName("bar")!.Id]);
        Assert.Equal("130 km/h", Readout());
        Assert.DoesNotContain(editor.Output, line => line.StartsWith("Simulated data", StringComparison.Ordinal));

        // Play mode sees them too.
        editor.TogglePlayCommand.Execute(null);
        editor.AdvanceSimulation(200);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("140 km/h", editor.Session!.Layout.Text(editor.Document.FindByName("readout")!.Id, "text"));
        editor.TogglePlayCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

#pragma warning disable CS0618 // The default PNG encoding is what we want.
        window.CaptureRenderedFrame()!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-simulation.png"));
#pragma warning restore CS0618
        // ▶ Data runs it on a real clock.
        editor.ToggleSimulationCommand.Execute(null);
        Assert.Equal("❚❚ Data", button.Content);
        editor.ToggleSimulationCommand.Execute(null);
        Assert.False(editor.SimulationRunning);
        window.Close();
    }
}
