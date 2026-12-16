using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene.Projects;
using DesignStudio.Scene.Qml;
using DesignStudio.Studio.Services;

namespace DesignStudio.Studio.ViewModels;

public sealed record RecentEntry(string Path)
{
    public string Name => RecentProjects.Describe(Path).Name;
    public string Folder => RecentProjects.Describe(Path).Folder;
}

public sealed record ExampleEntry(string Name, string Description, string Qml);

/// <summary>Welcome: create or open a project, reopen a recent one, or start from an example.</summary>
public sealed partial class EditorViewModel
{
    private RecentProjects _recent = new(null);

    /// <summary>Whether the Welcome page covers the editor.</summary>
    [ObservableProperty]
    public partial bool ShowWelcome { get; set; }

    public ObservableCollection<RecentEntry> Recent { get; } = [];

    public IReadOnlyList<PresetEntry> Presets { get; } = Enum.GetValues<ProjectPreset>().Select(p => new PresetEntry(p)).ToList();

    public IReadOnlyList<ExampleEntry> Examples { get; } =
    [
        new("Dashboard card", "A header and a card with a title and text.", SampleQml),
        new("Blank screen", "One 640 × 480 rectangle to start from.", BlankQml),
    ];

    private const string BlankQml = "import QtQuick\n\nRectangle {\n    id: root\n    width: 640\n    height: 480\n    color: \"white\"\n}\n";

    /// <summary>Uses <paramref name="file"/> to remember recent projects (null keeps them in memory only).</summary>
    public void UseRecentFile(string? file)
    {
        _recent = new RecentProjects(file);
        RefreshRecent();
    }

    private void RememberRecent(string path)
    {
        _recent.Record(RecentProjects.EntryFor(path));
        RefreshRecent();
    }

    private void RefreshRecent()
    {
        Recent.Clear();
        foreach (var entry in _recent.Entries)
            Recent.Add(new RecentEntry(entry));
    }

    [RelayCommand]
    private void Welcome() => ShowWelcome = true;

    [RelayCommand]
    private void CloseWelcome() => ShowWelcome = false;

    [RelayCommand]
    public void OpenRecent(RecentEntry entry)
    {
        if (!File.Exists(entry.Path))
        {
            _recent.Remove(entry.Path);
            RefreshRecent();
            Status = $"{entry.Name} is no longer at {entry.Folder}";
            return;
        }
        OpenPath(entry.Path);
    }

    [RelayCommand]
    public void OpenExample(ExampleEntry example)
    {
        LoadDocument(QmlReader.Load(example.Qml), null);
        Status = $"Opened the {example.Name} example";
    }

    /// <summary>New Project with a preset picked on the Welcome page.</summary>
    [RelayCommand]
    private async Task NewProjectFrom(PresetEntry preset)
    {
        if (Dialogs is null || await Dialogs.NewProjectAsync(preset.Preset) is not { } spec)
            return;
        CreateProject(spec);
    }
}
