using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DesignStudio.Studio.ViewModels;

namespace DesignStudio.Studio.Views;

public partial class MainWindow : Window, IFileDialogs
{
    private static readonly FilePickerFileType Qml = new("QML") { Patterns = ["*.qml", "*.ui.qml"] };

    public MainWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is EditorViewModel editor)
        {
            editor.Dialogs = this;
            Canvas.Editor = editor;
            editor.SessionFactory = Canvas.StartSession;
            editor.LayoutProvider = () => Canvas.Layout;
            Canvas.LayoutChanged += (_, _) => editor.RefreshPropertiesSoon();
        }
    }

    private void OnExit(object? sender, RoutedEventArgs e) => Close();

    public async Task<string?> OpenAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a design",
            FileTypeFilter = [Qml],
        });
        return files is [var file, ..] ? file.TryGetLocalPath() : null;
    }

    public async Task<string?> SaveAsync(string suggestedName)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save the design",
            SuggestedFileName = suggestedName,
            DefaultExtension = "qml",
            FileTypeChoices = [Qml],
        });
        return file?.TryGetLocalPath();
    }
}
