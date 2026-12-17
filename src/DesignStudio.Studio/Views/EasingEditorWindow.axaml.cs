using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DesignStudio.Studio.ViewModels;

namespace DesignStudio.Studio.Views;

public partial class EasingEditorWindow : Window
{
    private DispatcherTimer? _preview;

    public EasingEditorWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is EasingEditorViewModel vm)
            vm.Done += (_, _) => Close(vm.Result);
    }

    /// <summary>Plays the curve once over the preview duration: a dot runs along it.</summary>
    private void OnPreview(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not EasingEditorViewModel vm)
            return;
        _preview?.Stop();
        var started = DateTime.UtcNow;
        _preview = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) =>
        {
            var t = (DateTime.UtcNow - started).TotalMilliseconds / Math.Max(1, vm.PreviewDuration);
            if (t >= 1)
            {
                vm.PreviewProgress = null;
                _preview?.Stop();
                return;
            }
            vm.PreviewProgress = t;
        });
        _preview.Start();
    }

    protected override void OnClosed(EventArgs e)
    {
        _preview?.Stop();
        base.OnClosed(e);
    }
}
