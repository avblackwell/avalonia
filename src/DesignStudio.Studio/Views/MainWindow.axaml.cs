using Avalonia.VisualTree;
using Avalonia.Input.Platform;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DesignStudio.Studio.ViewModels;

namespace DesignStudio.Studio.Views;

public partial class MainWindow : Window, IFileDialogs, IWorkspaceHost
{
    private static readonly FilePickerFileType Qml = new("QML") { Patterns = ["*.qml", "*.ui.qml"] };
    private static readonly FilePickerFileType QmlProject = new("Qt Design Studio project") { Patterns = ["*.qmlproject"] };

    public MainWindow()
    {
        InitializeComponent();
        // The title bar is drawn here, as Figma's desktop app does. macOS keeps its own window buttons on the left;
        // elsewhere (Linux, Windows) the window's buttons are the round ones at the title bar's right.
        if (OperatingSystem.IsMacOS())
        {
            WindowButtons.IsVisible = false;
            TitleBar.Padding = new Avalonia.Thickness(78, 0, 0, 0);
        }
        else
        {
            Avalonia.Controls.Chrome.WindowDrawnDecorations.SetTitleBarDecorations(this, Avalonia.Controls.Chrome.TitleBarDecorations.None);
        }
    }

    // ---- Title bar ----

    private void OnTitleBarPressed(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        // Only the empty part of the bar moves the window: tabs and buttons handle their own presses.
        if (e.Source is Avalonia.Visual source && source.FindAncestorOfType<Button>(includeSelf: true) is null
            && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.ClickCount == 1)
            BeginMoveDrag(e);
    }

    private void OnTitleBarDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (e.Source is Avalonia.Visual source && source.FindAncestorOfType<Button>(includeSelf: true) is null)
            ToggleMaximized();
    }

    private void OnMinimize(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object? sender, RoutedEventArgs e) => ToggleMaximized();

    private void ToggleMaximized() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    // ---- Navigation bar ----

    private Services.WorkspaceLayout? _beforeHidingPanels;

    /// <summary>A navigation bar button brings its view to the front, showing the panels again if they were hidden.</summary>
    private void OnRailClick(object? sender, RoutedEventArgs e)
    {
        if (_beforeHidingPanels is not null)
            OnToggleLeftPanel(sender, e);
        if (sender is Control { Tag: string view })
            ShowView(view);
    }

    /// <summary>Hides the left panels, giving the canvas their room, as Figma's panel button does; again shows them.</summary>
    private void OnToggleLeftPanel(object? sender, RoutedEventArgs e)
    {
        if (_docks is null)
            return;
        if (_beforeHidingPanels is { } saved)
        {
            _beforeHidingPanels = null;
            _docks.Apply(saved);
            return;
        }
        _beforeHidingPanels = _docks.Capture();
        _docks.Apply(_beforeHidingPanels with { LeftWidth = 0 });
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is EditorViewModel editor)
        {
            editor.Dialogs = this;
            editor.DebuggerPaused += (_, _) => ShowPausedLine(editor);
            ApplyScale(editor.UiScale);
            editor.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(EditorViewModel.UiScale))
                    ApplyScale(editor.UiScale);
            };
        }
    }

    private DockLayouts? _docks;

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _docks = DockLayouts.Attach(Docking);
        if (DataContext is EditorViewModel editor && _docks is not null)
            editor.AttachWorkspaces(this);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        (DataContext as EditorViewModel)?.KeepWorkspaceLayout();
        base.OnClosing(e);
    }

    public Services.WorkspaceLayout CaptureLayout() => _docks?.Capture() ?? Services.WorkspaceLayout.Preset("Design");

    public void ApplyLayout(Services.WorkspaceLayout layout) => _docks?.Apply(layout);

    public void ShowView(string id) => _docks?.Show(id);

    public void SetLocked(bool locked) => _docks?.SetLocked(locked);

    /// <summary>The window's docks, for tests.</summary>
    internal DockLayouts? Docks => _docks;

    private void OnExit(object? sender, RoutedEventArgs e) => Close();

    /// <summary>Scales the whole interface, as Preferences' Interface scale says.</summary>
    private void ApplyScale(double scale) =>
        ScaleRoot.LayoutTransform = Math.Abs(scale - 1) < 0.001 ? null : new Avalonia.Media.ScaleTransform(scale, scale);

    /// <summary>F9 in the Code view sets or clears a breakpoint on the caret's line.</summary>
    private void OnCodeKeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (e.Key == Avalonia.Input.Key.F9 && sender is TextBox box && DataContext is EditorViewModel editor)
        {
            editor.ToggleBreakpointAt(box.CaretIndex);
            e.Handled = true;
        }
    }

    /// <summary>The debugger paused: bring the Debugger view forward and select the line in the Code view.</summary>
    private void ShowPausedLine(EditorViewModel editor)
    {
        _docks?.Show("Debugger");
        if (this.FindControl<TextBox>("CodeBox") is not { } box || box.Text is not { } text)
            return;
        var lines = text.Split('\n');
        if (editor.PausedLine < 1 || editor.PausedLine > lines.Length)
            return;
        var start = lines.Take(editor.PausedLine - 1).Sum(l => l.Length + 1);
        box.SelectionStart = start;
        box.SelectionEnd = start + lines[editor.PausedLine - 1].Length;
        box.CaretIndex = box.SelectionEnd;
    }

    private void OnIssueSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is EditorViewModel editor && e.AddedItems is [IssueViewModel { Item: { } item }, ..] && editor.Document.Contains(item))
            editor.Select([item]);
    }

    private void OnAssetDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is EditorViewModel editor && sender is Control { DataContext: AssetViewModel asset })
            editor.AddAsset(asset);
    }

    // ---- Dragging keyframes and transition bars ----

    private void OnKeyframeDragStarted(object? sender, Avalonia.Input.VectorEventArgs e)
    {
        if (DataContext is EditorViewModel editor && sender is Control { DataContext: KeyframeViewModel key })
            editor.SelectKeyframeCommand.Execute(key);
    }

    private void OnKeyframeDrag(object? sender, Avalonia.Input.VectorEventArgs e)
    {
        if (sender is Control { DataContext: KeyframeViewModel key })
            key.Left = Math.Clamp(key.Left + e.Vector.X, 0, EditorViewModel.TrackWidth);
    }

    private void OnKeyframeDragCompleted(object? sender, Avalonia.Input.VectorEventArgs e)
    {
        if (DataContext is EditorViewModel editor && sender is Control { DataContext: KeyframeViewModel key })
            editor.MoveKeyframe(key, editor.FrameAtTrack(key.Left));
    }

    private void OnBarDrag(object? sender, Avalonia.Input.VectorEventArgs e)
    {
        if (sender is Control { DataContext: TransitionBarViewModel bar })
            bar.DragBy(e.Vector.X, end: false);
    }

    private void OnBarEndDrag(object? sender, Avalonia.Input.VectorEventArgs e)
    {
        if (sender is Control { DataContext: TransitionBarViewModel bar })
            bar.DragBy(e.Vector.X, end: true);
    }

    private void OnBarDragCompleted(object? sender, Avalonia.Input.VectorEventArgs e)
    {
        if (sender is Control { DataContext: TransitionBarViewModel bar })
            bar.EndDrag();
    }

    public async Task<string?> OpenAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open a design",
            FileTypeFilter = [Qml, QmlProject],
        });
        return files is [var file, ..] ? file.TryGetLocalPath() : null;
    }

    public Task<DesignStudio.Scene.Projects.ProjectSpec?> NewProjectAsync(DesignStudio.Scene.Projects.ProjectPreset preset = default)
    {
        var location = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrEmpty(location))
            location = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dialog = new NewProjectWindow { DataContext = new NewProjectViewModel(location, preset) };
        return dialog.ShowDialog<DesignStudio.Scene.Projects.ProjectSpec?>(this);
    }

    public Task<(DesignStudio.Scene.Projects.FileTemplate Template, string Name)?> NewFileAsync()
    {
        var dialog = new NewFileWindow { DataContext = new NewFileViewModel() };
        return dialog.ShowDialog<(DesignStudio.Scene.Projects.FileTemplate, string)?>(this);
    }

    public Task<string?> EditEasingAsync(string easing, string title)
    {
        var dialog = new EasingEditorWindow { DataContext = new EasingEditorViewModel(easing, title, EasingEditorViewModel.DefaultLibraryFile) };
        return dialog.ShowDialog<string?>(this);
    }

    public Task ShowWorkspaceManagerAsync(WorkspaceManagerViewModel manager) =>
        new WorkspaceManagerWindow { DataContext = manager }.ShowDialog(this);

    public Task ShowPreferencesAsync(PreferencesViewModel preferences) =>
        new PreferencesWindow { DataContext = preferences }.ShowDialog(this);

    public Task<AnnotationResult?> EditAnnotationAsync(AnnotationEditorViewModel editor)
    {
        var dialog = new AnnotationEditorWindow { DataContext = editor };
        return dialog.ShowDialog<AnnotationResult?>(this);
    }

    public Task<IReadOnlyList<DesignStudio.Scene.ListElement>?> EditListModelAsync(DesignStudio.Scene.ListModelTarget target)
    {
        var dialog = new ListModelEditorWindow { DataContext = new ListModelEditorViewModel(target) };
        return dialog.ShowDialog<IReadOnlyList<DesignStudio.Scene.ListElement>?>(this);
    }

    public async Task<IReadOnlyList<string>> PickFilesAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add assets",
            AllowMultiple = true,
        });
        return files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
    }

    private static readonly FilePickerFileType Json = new("JSON") { Patterns = ["*.json"] };

    /// <summary>Closing a color picker ends its edit as one undo step.</summary>
    private void OnColorFlyoutClosed(object? sender, EventArgs e)
    {
        (DataContext as ViewModels.EditorViewModel)?.FinishColorEdit();
    }

    public async Task SetClipboardTextAsync(string text)
    {
        if (Clipboard is { } clipboard)
            await clipboard.SetTextAsync(text);
    }

    public async Task<string?> GetClipboardTextAsync() =>
        Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null;

    public async Task<IReadOnlyList<string>> OpenTokenFilesAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import design tokens from Figma",
            AllowMultiple = true,
            FileTypeFilter = [Json],
        });
        return files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
    }

    public async Task<string?> OpenJsonAsync(string title)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, FileTypeFilter = [Json] });
        return files is [var file, ..] ? file.TryGetLocalPath() : null;
    }

    public async Task<string?> SaveJsonAsync(string title, string suggestedName)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = "json",
            FileTypeChoices = [Json],
        });
        return file?.TryGetLocalPath();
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

    /// <summary>Save, Don't Save or Cancel, before a file with changes is closed.</summary>
    public async Task<bool?> AskSaveAsync(string name)
    {
        bool? answer = null;
        var dialog = new Window
        {
            Title = "Design Studio",
            Width = 380,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
        };
        Button Choice(string text, bool? value, bool isDefault = false)
        {
            var button = new Button { Content = text, IsDefault = isDefault, IsCancel = value is null, MinWidth = 84 };
            if (isDefault)
                button.Classes.Add("accent");
            button.Click += (_, _) =>
            {
                answer = value;
                dialog.Close();
            };
            return button;
        }
        dialog.Content = new StackPanel
        {
            Margin = new Avalonia.Thickness(18),
            Spacing = 14,
            Children =
            {
                new TextBlock { Text = $"Save changes to {name} before closing?", FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                new TextBlock { Text = "Your changes are lost if you don't save them.", Classes = { "dim" } },
                new StackPanel
                {
                    Orientation = Avalonia.Layout.Orientation.Horizontal,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { Choice("Don't Save", false), Choice("Cancel", null), Choice("Save", true, isDefault: true) },
                },
            },
        };
        await dialog.ShowDialog(this);
        return answer;
    }
}
