using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var editor = new EditorViewModel();
            editor.UseRecentFile(Services.RecentProjects.DefaultPath());
            editor.UseWorkspaceFile(Services.Workspaces.DefaultPath());
            if (desktop.Args is [var path, ..])
                editor.OpenPath(path);
            else
                editor.ShowWelcome = true;
            desktop.MainWindow = new MainWindow { DataContext = editor };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
