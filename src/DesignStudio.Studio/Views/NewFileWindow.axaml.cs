using Avalonia.Controls;
using DesignStudio.Studio.ViewModels;

namespace DesignStudio.Studio.Views;

public partial class NewFileWindow : Window
{
    public NewFileWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is NewFileViewModel vm)
            vm.Done += (_, _) => Close(vm.Result);
    }
}
