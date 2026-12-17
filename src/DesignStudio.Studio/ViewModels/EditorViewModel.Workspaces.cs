using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Studio.Services;

namespace DesignStudio.Studio.ViewModels;

/// <summary>Reads and sets where the window's views sit. The main window implements it with its docks.</summary>
public interface IWorkspaceHost
{
    WorkspaceLayout CaptureLayout();
    void ApplyLayout(WorkspaceLayout layout);

    /// <summary>Brings a view, such as <c>Debugger</c>, to the front of its group.</summary>
    void ShowView(string id)
    {
    }

    /// <summary>Locks or unlocks the layout: locked views can't be moved, floated, resized or closed.</summary>
    void SetLocked(bool locked)
    {
    }
}

/// <summary>A workspace in the View > Workspace menu.</summary>
public sealed partial class WorkspaceChoice(string name, bool builtin) : ObservableObject
{
    public string Name { get; } = name;
    public bool Builtin { get; } = builtin;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }
}

/// <summary>Workspaces: named layouts of the views (Design, Animation, Code, Basic and the user's own). The layout
/// is kept in the current workspace when switching away and when the window closes.</summary>
public sealed partial class EditorViewModel
{
    private Workspaces _workspaces = new(null);
    private IWorkspaceHost? _workspaceHost;

    public ObservableCollection<WorkspaceChoice> WorkspaceChoices { get; } = [];

    public string CurrentWorkspace => _workspaces.Current.Name;

    /// <summary>Keeps workspaces in <paramref name="file"/> (null keeps them for this run only).</summary>
    public void UseWorkspaceFile(string? file)
    {
        _workspaces = new Workspaces(file);
        _workspaceHost?.SetLocked(_workspaces.Locked);
        RefreshWorkspaces();
    }

    /// <summary>Brings a view, such as <c>Performance</c>, to the front of its group.</summary>
    public void ShowView(string id) => _workspaceHost?.ShowView(id);

    /// <summary>The saved workspaces, for the Workspace Manager.</summary>
    internal Workspaces WorkspaceStore => _workspaces;

    /// <summary>Opens the Workspace Manager.</summary>
    [RelayCommand]
    private async Task ManageWorkspaces()
    {
        KeepWorkspaceLayout();
        if (Dialogs is not null)
            await Dialogs.ShowWorkspaceManagerAsync(new WorkspaceManagerViewModel(this));
    }

    /// <summary>The workspaces changed in the Workspace Manager: show the current one and list them again.</summary>
    internal void WorkspacesChanged(bool apply)
    {
        if (apply)
            _workspaceHost?.ApplyLayout(_workspaces.Current.Layout);
        RefreshWorkspaces();
    }

    /// <summary>Connects the window's docks and shows the current workspace.</summary>
    public void AttachWorkspaces(IWorkspaceHost host)
    {
        _workspaceHost = host;
        host.ApplyLayout(_workspaces.Current.Layout);
        host.SetLocked(_workspaces.Locked);
        RefreshWorkspaces();
    }

    /// <summary>Whether the layout is locked, as View > Workspace > Lock Layout shows it. Kept with the workspaces.</summary>
    public bool LayoutLocked
    {
        get => _workspaces.Locked;
        set
        {
            if (value == _workspaces.Locked)
                return;
            _workspaces.SetLocked(value);
            _workspaceHost?.SetLocked(value);
            OnPropertyChanged();
            Status = value ? "Layout locked" : "Layout unlocked";
        }
    }

    [RelayCommand]
    private void ToggleLayoutLock() => LayoutLocked = !LayoutLocked;

    /// <summary>Keeps the layout shown in the current workspace, as when the window closes.</summary>
    public void KeepWorkspaceLayout()
    {
        if (_workspaceHost is { } host)
            _workspaces.Update(host.CaptureLayout());
    }

    private void RefreshWorkspaces()
    {
        WorkspaceChoices.Clear();
        foreach (var w in _workspaces.List)
            WorkspaceChoices.Add(new WorkspaceChoice(w.Name, w.Builtin) { IsCurrent = w.Name == _workspaces.Current.Name });
        OnPropertyChanged(nameof(CurrentWorkspace));
        OnPropertyChanged(nameof(LayoutLocked));
        DeleteWorkspaceCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void SwitchWorkspace(string? name)
    {
        var index = _workspaces.List.ToList().FindIndex(w => w.Name == name);
        if (index < 0)
            return;
        KeepWorkspaceLayout();
        _workspaces.Switch(index);
        _workspaceHost?.ApplyLayout(_workspaces.Current.Layout);
        RefreshWorkspaces();
        Status = $"Workspace: {name}";
    }

    /// <summary>Saves the layout shown as a new workspace of the user's.</summary>
    [RelayCommand]
    private void SaveWorkspaceAs(string? name)
    {
        var layout = _workspaceHost?.CaptureLayout() ?? _workspaces.Current.Layout;
        KeepWorkspaceLayout();
        _workspaces.Create(string.IsNullOrWhiteSpace(name) ? "My Workspace" : name, layout);
        RefreshWorkspaces();
        Status = $"Saved workspace {_workspaces.Current.Name}";
    }

    /// <summary>Returns the current workspace to how it was made.</summary>
    [RelayCommand]
    private void ResetWorkspace()
    {
        _workspaces.Reset(_workspaces.CurrentIndex);
        _workspaceHost?.ApplyLayout(_workspaces.Current.Layout);
        Status = $"Reset workspace {_workspaces.Current.Name}";
    }

    private bool CanDeleteWorkspace() => !_workspaces.Current.Builtin;

    [RelayCommand(CanExecute = nameof(CanDeleteWorkspace))]
    private void DeleteWorkspace()
    {
        var name = _workspaces.Current.Name;
        if (!_workspaces.Delete(_workspaces.CurrentIndex))
            return;
        _workspaceHost?.ApplyLayout(_workspaces.Current.Layout);
        RefreshWorkspaces();
        Status = $"Deleted workspace {name}";
    }
}
