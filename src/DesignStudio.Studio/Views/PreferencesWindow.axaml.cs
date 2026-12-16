using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DesignStudio.Studio.Views;

public partial class PreferencesWindow : Window
{
    public PreferencesWindow()
    {
        InitializeComponent();
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
