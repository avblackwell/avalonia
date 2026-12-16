using CommunityToolkit.Mvvm.ComponentModel;
using DesignStudio.Studio.Services;

namespace DesignStudio.Studio.ViewModels;

/// <summary>The Preferences dialog: each change applies at once and is saved. Port of <c>preferences.rs</c>.</summary>
public sealed partial class PreferencesViewModel(EditorViewModel editor) : ObservableObject
{
    public static IReadOnlyList<StudioTheme> Themes { get; } = Enum.GetValues<StudioTheme>();

    private void Update(Func<StudioSettings, StudioSettings> change, string property)
    {
        editor.ApplySettings(change(editor.Settings));
        OnPropertyChanged(property);
    }

    public StudioTheme Theme
    {
        get => editor.Settings.Theme;
        set => Update(s => s with { Theme = value }, nameof(Theme));
    }

    /// <summary>The gap kept from the parent's edges when snapping.</summary>
    public double SnapPadding
    {
        get => editor.Settings.SnapPadding;
        set => Update(s => s with { SnapPadding = Math.Clamp(Math.Round(value), 0, 100) }, nameof(SnapPadding));
    }

    /// <summary>The gap kept between siblings when snapping.</summary>
    public double SnapSpacing
    {
        get => editor.Settings.SnapSpacing;
        set => Update(s => s with { SnapSpacing = Math.Clamp(Math.Round(value), 0, 100) }, nameof(SnapSpacing));
    }

    public bool ShowWelcome
    {
        get => editor.Settings.ShowWelcome;
        set => Update(s => s with { ShowWelcome = value }, nameof(ShowWelcome));
    }

    public bool WrapQsTr
    {
        get => editor.Settings.WrapQsTr;
        set => Update(s => s with { WrapQsTr = value }, nameof(WrapQsTr));
    }
}
