using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

public sealed partial class EditorViewModel
{
    /// <summary>The list model the selected view shows, or a ListModel the selected item keeps; null when there is
    /// none the editor can edit.</summary>
    public ListModelTarget? SelectedListModel =>
        Selection is [var id] && Document.Get(id) is { } item ? ListModels.For(Document, item) : null;

    public bool CanEditListModel => SelectedListModel is not null;

    /// <summary>Opens the List Model editor on the selected view's model; applying is one undo step.</summary>
    [RelayCommand]
    private async Task EditListModel()
    {
        if (Selection is not [var id] || Document.Get(id) is not { } item)
            return;
        if (ListModels.For(Document, item) is not { } target)
        {
            Status = $"The model of {item.Name} is not a list model the editor can show";
            return;
        }
        if (Dialogs is not null && await Dialogs.EditListModelAsync(target) is { } elements)
            ApplyListModel(target, elements);
    }

    public void ApplyListModel(ListModelTarget target, IReadOnlyList<ListElement> elements) =>
        Edit("Edit List Model", ListModels.Apply(Document, target, elements));
}
