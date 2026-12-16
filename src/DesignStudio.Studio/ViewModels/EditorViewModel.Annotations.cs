using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

public sealed partial class EditorViewModel
{
    /// <summary>Opens the Annotation Editor on the selected item; applying is one undo step.</summary>
    [RelayCommand]
    private async Task EditAnnotation()
    {
        if (Selection is not [var id] || Document.Get(id) is not { } item || Dialogs is null)
            return;
        if (await Dialogs.EditAnnotationAsync(new AnnotationEditorViewModel(item.Name, item.Annotation)) is { } result)
            ApplyAnnotation(id, result.Item);
    }

    /// <summary>Opens the Annotation Editor on the file's annotation and review status.</summary>
    [RelayCommand]
    private async Task EditFileAnnotation()
    {
        if (Dialogs is null)
            return;
        if (await Dialogs.EditAnnotationAsync(new AnnotationEditorViewModel(Document[Document.RootId].FileAnnotation)) is { } result)
            ApplyFileAnnotation(result.File);
    }

    public void ApplyAnnotation(ItemId id, Annotation? annotation)
    {
        if (!Equals(Document[id].Annotation, annotation is { IsEmpty: false } ? annotation : null))
            Edit(annotation is { IsEmpty: false } ? "Edit annotation" : "Remove annotation", [new Op.SetAnnotation(id, annotation)]);
    }

    public void ApplyFileAnnotation(FileAnnotation? annotation)
    {
        if (!Equals(Document[Document.RootId].FileAnnotation, annotation is { IsEmpty: false } ? annotation : null))
            Edit("Edit file annotation", [new Op.SetFileAnnotation(annotation)]);
    }

    /// <summary>Removes the selected item's annotation.</summary>
    [RelayCommand]
    private void RemoveAnnotation()
    {
        if (Selection is [var id] && Document.Get(id)?.Annotation is not null)
            ApplyAnnotation(id, null);
    }
}
