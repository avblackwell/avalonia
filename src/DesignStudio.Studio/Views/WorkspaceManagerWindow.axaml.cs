using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DesignStudio.Studio.Views;

public partial class WorkspaceManagerWindow : Window
{
    public WorkspaceManagerWindow()
    {
        InitializeComponent();
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
