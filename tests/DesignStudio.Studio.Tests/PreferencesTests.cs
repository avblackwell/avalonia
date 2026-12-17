using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DesignStudio.Studio.Services;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public class PreferencesTests
{
    [AvaloniaFact]
    public void PreferencesApplyAtOnceAndAreSaved()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ds-settings-{Guid.NewGuid():N}", "settings.json");
        try
        {
            var editor = new EditorViewModel();
            editor.UseSettingsFile(path);
            Assert.Equal(new StudioSettings(), editor.Settings);
            var themes = 0;
            editor.ThemeChanged += (_, _) => themes++;

            var preferences = new PreferencesViewModel(editor)
            {
                SnapPadding = 16,
                SnapSpacing = 4.4,
                WrapQsTr = false,
                Theme = StudioTheme.Light,
            };
            Assert.Equal(16, editor.SnapPadding);
            Assert.Equal(4, editor.SnapSpacing);
            Assert.False(editor.WrapTextForTranslation);
            Assert.Equal(1, themes);
            Assert.Contains("\"snap_padding\": 16", File.ReadAllText(path));
            Assert.Contains("\"theme\": \"light\"", File.ReadAllText(path));

            var window = new PreferencesWindow { DataContext = preferences };
            window.Show();
            Dispatcher.UIThread.RunJobs();
#pragma warning disable CS0618 // The default PNG encoding is what we want.
            window.CaptureRenderedFrame()!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-preferences.png"));
#pragma warning restore CS0618
            window.Close();

            // The main window in the light theme.
            Avalonia.Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
            var main = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
            main.Show();
            Dispatcher.UIThread.RunJobs();
#pragma warning disable CS0618
            main.CaptureRenderedFrame()!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-light.png"));
#pragma warning restore CS0618
            // The interface scale applies to the whole window at once.
            Assert.Null(main.FindControl<Avalonia.Controls.LayoutTransformControl>("ScaleRoot")!.LayoutTransform);
            preferences.UiScale = "125%";
            Assert.Equal(1.25, editor.UiScale);
            var scale = Assert.IsType<Avalonia.Media.ScaleTransform>(main.FindControl<Avalonia.Controls.LayoutTransformControl>("ScaleRoot")!.LayoutTransform);
            Assert.Equal(1.25, scale.ScaleX);
            Assert.Contains("\"ui_scale\": 1.25", File.ReadAllText(path));
            preferences.UiScale = "nonsense";
            Assert.Equal("125%", preferences.UiScale);
            main.Close();
            Avalonia.Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;

            // A new start reads them back; a broken file gives the defaults.
            var again = new EditorViewModel();
            again.UseSettingsFile(path);
            Assert.Equal(16, again.SnapPadding);
            Assert.Equal(StudioTheme.Light, again.Settings.Theme);
            File.WriteAllText(path, "{ not json");
            Assert.Equal(new StudioSettings(), StudioSettings.Load(path));
        }
        finally
        {
            if (Directory.Exists(Path.GetDirectoryName(path)))
                Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }
}
