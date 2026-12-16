using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DesignStudio.Scene;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class ColorPickerTests
{
    [AvaloniaFact]
    public void PickingAColorPreviewsLiveAndIsOneUndoStep()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        editor.AddItem("Rectangle");
        var id = editor.Selection.Single();
        Dispatcher.UIThread.RunJobs();
        var undoBefore = editor.History.UndoLabel;
        var row = editor.PropertyGroups.SelectMany(g => g.Rows).First(r => r.Name == "color");

        // Open the picker beside the Color row, as a click on its swatch does.
        var swatch = window.GetVisualDescendants().OfType<Button>().First(b => b.DataContext == row && b.Flyout is not null && ToolTip.GetTip(b) as string == "Pick a color");
        swatch.Flyout!.ShowAt(swatch);
        Dispatcher.UIThread.RunJobs();
        row.PickerColor = Color.Parse("#ff336699");
        Assert.Equal(Rgba.Parse("#336699"), editor.Document.BaseValue(id, "color")?.AsColor());
        row.PickerColor = Color.Parse("#80e91e63");
        Assert.Equal(Rgba.Parse("#80e91e63"), editor.Document.BaseValue(id, "color")?.AsColor());
        // The picker as the flyout shows it (headless popups draw in windows of their own).
        var picker = new Window { Width = 360, Height = 420, Content = new ColorView { Color = row.PickerColor, IsColorComponentsVisible = false, IsAccentColorsVisible = false } };
        picker.Show();
        Dispatcher.UIThread.RunJobs();
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        picker.CaptureRenderedFrame()!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-color.png"));
#pragma warning restore CS0618
        picker.Close();
        swatch.Flyout.Hide();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Set Color", editor.History.UndoLabel);
        editor.UndoCommand.Execute(null);
        Assert.Equal(undoBefore, editor.History.UndoLabel);
        Assert.NotEqual(Rgba.Parse("#80e91e63"), editor.Document.BaseValue(id, "color")?.AsColor());
        window.Close();
    }
}
