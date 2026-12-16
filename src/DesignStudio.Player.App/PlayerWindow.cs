using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Player.App;

/// <summary>Shows one design. Started with a path, it opens that file; otherwise it asks for one.</summary>
public sealed class PlayerWindow : Window
{
    private readonly SceneView _view = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _message = new() { Margin = new Thickness(24), TextWrapping = TextWrapping.Wrap };

    public PlayerWindow(string? path)
    {
        Title = "Design Player";
        Width = 800;
        Height = 600;
        var open = new Button { Content = "Open…", Margin = new Thickness(8) };
        open.Click += async (_, _) => await PickFile();
        var panel = new DockPanel();
        DockPanel.SetDock(open, Dock.Top);
        panel.Children.Add(open);
        panel.Children.Add(new Grid { Children = { new ScrollViewer { Content = _view, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto }, _message } });
        Content = panel;
        if (path is not null)
            Load(path);
    }

    private async Task PickFile()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a design",
            FileTypeFilter = [new FilePickerFileType("QML") { Patterns = ["*.qml"] }],
        });
        if (files is [var file, ..] && file.TryGetLocalPath() is { } local)
            Load(local);
    }

    private int _printed;

    /// <summary>Prints what the design's code logged since last time, as the Rust player does.</summary>
    private void PrintOutput()
    {
        if (_view.Session is not { } session)
            return;
        foreach (var line in session.Runtime.Output.Skip(_printed))
            (line.Level == "error" ? Console.Error : Console.Out).WriteLine(line.Text);
        _printed = session.Runtime.Output.Count;
    }

    private void Load(string path)
    {
        try
        {
            // A project opens on its main screen.
            if (path.EndsWith(".qmlproject", StringComparison.OrdinalIgnoreCase)
                && DesignStudio.Scene.Projects.Templates.ProjectMainFile(path) is { } main)
                path = main;
            var doc = QmlReader.Load(File.ReadAllText(path), DesignStudio.Scene.Projects.Modules.FileTypes(path, DesignStudio.Scene.TypeRegistry.Builtin));
            _view.BaseDirectory = Path.GetDirectoryName(Path.GetFullPath(path));
            _view.ControlStyle = DesignStudio.Scene.Projects.ControlStyles.StyleFor(_view.BaseDirectory);
            _view.Document = doc;
            _view.Session = _view.StartSession(doc);
            _printed = 0;
            _message.Text = "";
            Title = $"{Path.GetFileName(path)} - Design Player";
            PrintOutput();
            _view.Session.Changed += (_, _) => PrintOutput();
        }
        catch (Exception e) when (e is QmlSyntaxException or QmlLoadException or IOException)
        {
            _view.Document = null;
            _message.Text = $"{Path.GetFileName(path)}: {e.Message}";
        }
    }
}
