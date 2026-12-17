using Avalonia.Controls;
using DesignStudio.Studio.ViewModels;

namespace DesignStudio.Studio.Views;

public partial class AnnotationEditorWindow : Window
{
    public AnnotationEditorWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is AnnotationEditorViewModel vm)
            vm.Done += (_, _) => Close(vm.Result);
    }
}
