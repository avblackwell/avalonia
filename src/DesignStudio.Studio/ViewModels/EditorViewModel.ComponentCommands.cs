using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

/// <summary>Project components from the editor: Move to Component puts the selected item in a file of its own and
/// an instance in its place; Go into Component opens an instance's file, with a way back; Extract Component puts a
/// component's contents back in place of an instance.</summary>
public sealed partial class EditorViewModel
{
    private readonly Stack<string> _componentTrail = new();

    /// <summary>Whether Go Back returns to the file a component was opened from.</summary>
    public bool CanGoBack => _componentTrail.Count > 0;

    private Item? SelectedInstance => Selection is [var id] && Document.Get(id) is { } item && Document.Types.Source(item.TypeName) is not null ? item : null;

    /// <summary>Moves the selected item into a new component file next to the open file, named after its id, and
    /// puts an instance in its place. One undo step; undo leaves the file on disk, as Qt Design Studio does.</summary>
    [RelayCommand]
    private void MoveToComponent()
    {
        if (Selection is not [var id] || Document.Get(id) is not { } item)
        {
            Status = "Select one item to move into a component";
            return;
        }
        if (BaseDirectory is not { } dir || ReferenceEquals(Document.Types, TypeRegistry.Builtin))
        {
            Status = "Save the file first: a component is written next to it";
            return;
        }
        var name = Scene.Components.SuggestName(item, Document.Types);
        Extraction extraction;
        try
        {
            extraction = Scene.Components.Extract(Document, id, name);
        }
        catch (InvalidOperationException e)
        {
            Status = e.Message;
            return;
        }
        var path = Path.Combine(dir, name + ".qml");
        if (File.Exists(path))
        {
            Status = $"{name}.qml is already in the folder";
            return;
        }
        try
        {
            File.WriteAllText(path, extraction.Text);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"Could not write {name}.qml: {e.Message}";
            return;
        }
        Document.Types.RegisterComponent(extraction.Info, extraction.Text, path);
        if (!Edit($"Move to Component {name}", extraction.Ops, [extraction.Instance]))
        {
            File.Delete(path);
            return;
        }
        RefreshComponents();
        Status = $"Moved {(item.Name.Length > 0 ? item.Name : item.TypeName)} to {name}.qml";
    }

    /// <summary>Replaces the selected instance with the contents of its component's file, which stays in the
    /// project. One undo step.</summary>
    [RelayCommand]
    private void ExtractComponent()
    {
        if (SelectedInstance is not { } instance)
        {
            Status = "Select an instance of a component from this project";
            return;
        }
        try
        {
            var (ops, root) = Scene.Components.Inline(Document, instance.Id);
            Edit($"Extract Component {instance.TypeName}", ops, [root]);
        }
        catch (InvalidOperationException e)
        {
            Status = e.Message;
        }
    }

    /// <summary>Opens the selected instance's component file; Go Back returns. The open file is saved first.</summary>
    [RelayCommand]
    private void GoIntoComponent()
    {
        if (SelectedInstance is not { } instance || Document.Types.Source(instance.TypeName)?.Path is not { } path)
        {
            Status = "Select an instance of a component from this project";
            return;
        }
        if (FilePath is not { } current)
            return;
        if (History.IsDirty)
            WriteTo(current);
        _componentTrail.Push(current);
        OpenPath(path);
        OnPropertyChanged(nameof(CanGoBack));
    }

    /// <summary>Returns to the file a component was opened from, saving the component first.</summary>
    [RelayCommand]
    private void GoBack()
    {
        if (!_componentTrail.TryPop(out var previous))
            return;
        if (FilePath is { } current && History.IsDirty)
            WriteTo(current);
        OpenPath(previous);
        OnPropertyChanged(nameof(CanGoBack));
    }
}
