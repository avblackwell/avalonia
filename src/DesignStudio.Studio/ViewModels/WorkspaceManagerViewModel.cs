using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Studio.Services;

namespace DesignStudio.Studio.ViewModels;

/// <summary>A workspace's row in the Workspace Manager.</summary>
public sealed record WorkspaceRow(int Index, string Name, bool Builtin, bool Current)
{
    public string Detail => (Builtin, Current) switch
    {
        (true, true) => "built-in · current",
        (true, false) => "built-in",
        (false, true) => "current",
        _ => "",
    };
}

/// <summary>
/// The Workspace Manager (View > Workspace > Manage...), ported from the Rust editor's dock host: lists the
/// workspaces and makes new ones, duplicates, renames, deletes, resets, switches to, exports and imports them.
/// Built-in workspaces keep their names and can't be deleted.
/// </summary>
public sealed partial class WorkspaceManagerViewModel : ObservableObject
{
    private readonly EditorViewModel _editor;

    public WorkspaceManagerViewModel(EditorViewModel editor)
    {
        _editor = editor;
        Refresh(Store.CurrentIndex);
    }

    private Workspaces Store => _editor.WorkspaceStore;

    public ObservableCollection<WorkspaceRow> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand), nameof(DeleteCommand))]
    public partial WorkspaceRow? Selected { get; set; }

    /// <summary>The selected workspace's name, to rename it.</summary>
    [ObservableProperty]
    public partial string Name { get; set; } = "";

    /// <summary>What the last action did, or why it could not.</summary>
    [ObservableProperty]
    public partial string? Message { get; set; }

    public bool CanEdit => Selected is { Builtin: false };

    partial void OnSelectedChanged(WorkspaceRow? value) => Name = value?.Name ?? "";

    private int Index => Selected?.Index ?? Store.CurrentIndex;

    private void Refresh(int select)
    {
        Rows.Clear();
        for (var i = 0; i < Store.List.Count; i++)
            Rows.Add(new WorkspaceRow(i, Store.List[i].Name, Store.List[i].Builtin, i == Store.CurrentIndex));
        Selected = Rows.ElementAtOrDefault(Math.Clamp(select, 0, Rows.Count - 1));
    }

    private void Changed(int select, string message, bool apply = false)
    {
        _editor.WorkspacesChanged(apply);
        Refresh(select);
        Message = message;
    }

    /// <summary>A new workspace with the Design layout.</summary>
    [RelayCommand]
    private void New()
    {
        var index = Store.Add(Store.UniqueName("Workspace"), WorkspaceLayout.Preset("Design"));
        Changed(index, $"Added {Store.List[index].Name}");
    }

    [RelayCommand]
    private void Duplicate()
    {
        var index = Store.Duplicate(Index);
        Changed(index, $"Added {Store.List[index].Name}");
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Rename()
    {
        var index = Index;
        if (Store.List[index].Builtin)
            Message = "Built-in workspaces keep their names.";
        else if (!Store.Rename(index, Name))
            Message = "That name is empty or already used.";
        else
            Changed(index, $"Renamed to {Store.List[index].Name}");
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Delete()
    {
        var index = Index;
        var name = Store.List[index].Name;
        var current = index == Store.CurrentIndex;
        if (!Store.Delete(index))
        {
            Message = "Built-in workspaces cannot be deleted.";
            return;
        }
        Changed(index, $"Deleted {name}", apply: current);
    }

    /// <summary>Returns the selected workspace to how it was made.</summary>
    [RelayCommand]
    private void Reset()
    {
        var index = Index;
        Store.Reset(index);
        Changed(index, $"Reset {Store.List[index].Name}", apply: index == Store.CurrentIndex);
    }

    [RelayCommand]
    private void Switch()
    {
        var index = Index;
        Store.Switch(index);
        Changed(index, $"Switched to {Store.List[index].Name}", apply: true);
    }

    [RelayCommand]
    private async Task Export()
    {
        var index = Index;
        if (_editor.Dialogs is not { } dialogs || await dialogs.SaveJsonAsync("Export the workspace", $"{Store.List[index].Name}.json") is not { } path)
            return;
        ExportTo(path);
    }

    [RelayCommand]
    private async Task Import()
    {
        if (_editor.Dialogs is not { } dialogs || await dialogs.OpenJsonAsync("Import a workspace") is not { } path)
            return;
        ImportFrom(path);
    }

    /// <summary>Writes the selected workspace to <paramref name="path"/>.</summary>
    public void ExportTo(string path)
    {
        try
        {
            Store.Export(Index, path);
            Message = $"Exported to {path}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Message = $"Could not export: {e.Message}";
        }
    }

    /// <summary>Adds the workspace exported to <paramref name="path"/>.</summary>
    public void ImportFrom(string path)
    {
        try
        {
            var index = Store.Import(path);
            Changed(index, $"Imported {Store.List[index].Name}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Message = $"Could not import: {e.Message}";
        }
    }
}

/// <summary>The current workspace's name is bold in the Workspace Manager.</summary>
public static class WorkspaceRowConverters
{
    public static readonly Avalonia.Data.Converters.IValueConverter Weight =
        new Avalonia.Data.Converters.FuncValueConverter<bool, Avalonia.Media.FontWeight>(current =>
            current ? Avalonia.Media.FontWeight.SemiBold : Avalonia.Media.FontWeight.Normal);
}
