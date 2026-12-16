using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene.Projects;

namespace DesignStudio.Studio.ViewModels;

public sealed record PresetEntry(ProjectPreset Preset)
{
    public string Name => Preset.Name();
    public string Description => Preset.Description();
    public string SizeText => $"{Preset.Size().Width} × {Preset.Size().Height}";
}

/// <summary>New Project: a name, a folder, a preset and a screen size.</summary>
public sealed partial class NewProjectViewModel : ObservableObject
{
    public NewProjectViewModel(string location, ProjectPreset preset = ProjectPreset.Empty)
    {
        Location = location;
        SelectedPreset = Presets.First(p => p.Preset == preset);
    }

    public IReadOnlyList<PresetEntry> Presets { get; } = Enum.GetValues<ProjectPreset>().Select(p => new PresetEntry(p)).ToList();
    public IReadOnlyList<string> Styles => Templates.Styles;
    public IReadOnlyList<string> QtVersions => Templates.QtVersions;

    [ObservableProperty]
    public partial string Name { get; set; } = "UntitledProject";

    [ObservableProperty]
    public partial string Location { get; set; }

    [ObservableProperty]
    public partial PresetEntry SelectedPreset { get; set; }

    [ObservableProperty]
    public partial string WidthText { get; set; } = "";

    [ObservableProperty]
    public partial string HeightText { get; set; } = "";

    [ObservableProperty]
    public partial string Style { get; set; } = "Basic";

    [ObservableProperty]
    public partial string QtVersion { get; set; } = "6.8";

    [ObservableProperty]
    public partial string? Error { get; private set; }

    /// <summary>The settings once Create is pressed and they are valid.</summary>
    public ProjectSpec? Result { get; private set; }

    /// <summary>Raised when the dialog should close.</summary>
    public event EventHandler? Done;

    partial void OnSelectedPresetChanged(PresetEntry value)
    {
        var (w, h) = value.Preset.Size();
        WidthText = w.ToString(CultureInfo.InvariantCulture);
        HeightText = h.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Checks the settings, and on success sets <see cref="Result"/> and closes.</summary>
    [RelayCommand]
    public void Create()
    {
        Error = null;
        if (!Templates.ValidName(Name))
            Error = "Start the name with a letter and use letters, digits or _.";
        else if (!int.TryParse(WidthText, CultureInfo.InvariantCulture, out var w) || !int.TryParse(HeightText, CultureInfo.InvariantCulture, out var h) || w <= 0 || h <= 0)
            Error = "The screen size must be whole numbers larger than 0.";
        else if (string.IsNullOrWhiteSpace(Location) || !Directory.Exists(Location))
            Error = "Choose a folder that exists.";
        else if (Path.Exists(Path.Combine(Location, Name)))
            Error = $"{Name} already exists in that folder.";
        else
        {
            Result = new ProjectSpec(Name, Location, w, h, SelectedPreset.Preset, Style, QtVersion);
            Done?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand]
    private void Cancel() => Done?.Invoke(this, EventArgs.Empty);
}

public sealed record FileTemplateEntry(FileTemplate Template)
{
    public string Name => Template.Name();
    public string Description => Template.Description();
}

/// <summary>New File: a template and a name.</summary>
public sealed partial class NewFileViewModel : ObservableObject
{
    public NewFileViewModel() => SelectedTemplate = Templates[0];

    public IReadOnlyList<FileTemplateEntry> Templates { get; } = Enum.GetValues<FileTemplate>().Select(t => new FileTemplateEntry(t)).ToList();

    [ObservableProperty]
    public partial FileTemplateEntry SelectedTemplate { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial string? Error { get; private set; }

    public (FileTemplate Template, string Name)? Result { get; private set; }

    public event EventHandler? Done;

    partial void OnSelectedTemplateChanged(FileTemplateEntry value) => Name = value.Template.DefaultName();

    [RelayCommand]
    public void Create()
    {
        if (!Scene.Projects.Templates.ValidName(Name))
        {
            Error = "Start the name with a letter and use letters, digits or _.";
            return;
        }
        Result = (SelectedTemplate.Template, Name);
        Done?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel() => Done?.Invoke(this, EventArgs.Empty);
}
