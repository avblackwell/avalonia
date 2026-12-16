using CommunityToolkit.Mvvm.Input;
using DesignStudio.Studio.Services;

namespace DesignStudio.Studio.ViewModels;

public sealed partial class EditorViewModel
{
    private string? _settingsPath;

    public StudioSettings Settings { get; private set; } = new();

    /// <summary>Raised when the theme in Preferences changes, so the app can switch.</summary>
    public event EventHandler? ThemeChanged;

    /// <summary>Reads the preferences from <paramref name="path"/> and applies them; changes are saved there.</summary>
    public void UseSettingsFile(string? path)
    {
        _settingsPath = path;
        ApplySettings(StudioSettings.Load(path), save: false);
    }

    /// <summary>Applies preferences at once, and saves them.</summary>
    public void ApplySettings(StudioSettings settings, bool save = true)
    {
        var themeChanged = settings.Theme != Settings.Theme;
        var scaleChanged = Math.Abs(settings.UiScale - Settings.UiScale) > 0.001;
        Settings = settings;
        if (scaleChanged)
            OnPropertyChanged(nameof(UiScale));
        SnapPadding = settings.SnapPadding;
        SnapSpacing = settings.SnapSpacing;
        WrapTextForTranslation = settings.WrapQsTr;
        if (save)
            settings.Save(_settingsPath);
        if (themeChanged)
            ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The interface's scale from Preferences, 1 for 100%.</summary>
    public double UiScale => Settings.UiScale;

    /// <summary>Opens Preferences.</summary>
    [RelayCommand]
    private async Task Preferences()
    {
        if (Dialogs is not null)
            await Dialogs.ShowPreferencesAsync(new PreferencesViewModel(this));
    }
}
