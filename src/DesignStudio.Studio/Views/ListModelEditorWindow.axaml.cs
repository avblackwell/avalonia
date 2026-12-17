using Avalonia.Controls;
using Avalonia.Input;
using DesignStudio.Studio.ViewModels;

namespace DesignStudio.Studio.Views;

public partial class ListModelEditorWindow : Window
{
    public ListModelEditorWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is ListModelEditorViewModel vm)
            vm.Done += (_, _) => Close(vm.Result);
    }

    /// <summary>A focused cell selects its row and column, for the row and column buttons.</summary>
    private void OnCellFocused(object? sender, FocusChangedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ListModelCell cell)
            cell.Focus();
    }
}
