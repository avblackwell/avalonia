using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DesignStudio.Studio.ViewModels;

namespace DesignStudio.Studio.Views;

public partial class NewProjectWindow : Window
{
    public NewProjectWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is NewProjectViewModel vm)
            vm.Done += (_, _) => Close(vm.Result);
    }

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not NewProjectViewModel vm)
            return;
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Create the project in" });
        if (folders is [var folder, ..] && folder.TryGetLocalPath() is { } path)
            vm.Location = path;
    }
}
