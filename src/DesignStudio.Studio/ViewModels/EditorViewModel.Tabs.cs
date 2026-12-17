using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

/// <summary>An open design file, as a tab above the canvas: its document, undo history, selection, state and
/// which Navigator rows are open, kept while another tab is in front.</summary>
public sealed partial class FileTab : ObservableObject
{
    internal FileTab(SceneDocument document, string? path)
    {
        Document = document;
        FilePath = path;
    }

    internal SceneDocument Document { get; set; }
    internal History<EditorSelection> History { get; set; } = new();
    internal IReadOnlyList<ItemId> Selection { get; set; } = [];
    internal StateId? CurrentState { get; set; }
    internal Dictionary<ItemId, bool> Expanded { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name), nameof(ToolTip))]
    public partial string? FilePath { get; internal set; }

    [ObservableProperty]
    public partial bool IsActive { get; internal set; }

    [ObservableProperty]
    public partial bool IsDirty { get; private set; }

    public string Name => FilePath is null ? "Untitled.qml" : Path.GetFileName(FilePath);
    public string ToolTip => FilePath ?? "Not saved yet";

    internal void Refresh() => IsDirty = History.IsDirty;

    /// <summary>An untitled file nobody changed: opening another file takes its place.</summary>
    internal bool Replaceable => FilePath is null && !History.IsDirty && History.UndoLabel is null;
}

/// <summary>Open files as tabs, as in Figma: opening a file adds a tab (or brings its tab to the front), and each
/// tab keeps its own undo history, selection and state.</summary>
public sealed partial class EditorViewModel
{
    public ObservableCollection<FileTab> Tabs { get; } = [];

    [ObservableProperty]
    public partial FileTab? ActiveTab { get; private set; }

    /// <summary>Where a loaded document goes: the tab already showing that file, the current tab when it is an
    /// untitled file nobody changed or the same file reloaded, else a new tab.</summary>
    private FileTab TabFor(SceneDocument doc, string? path)
    {
        var full = path is null ? null : Path.GetFullPath(path);
        if (full is not null && Tabs.FirstOrDefault(t => t.FilePath is { } p && Path.GetFullPath(p) == full) is { } open)
        {
            // A file open in another tab with changes comes to the front as it is; one without changes is read
            // again, so components made since then are known.
            if (!ReferenceEquals(open, ActiveTab) && open.History.IsDirty)
                return open;
            open.Document = doc;
            open.History = new History<EditorSelection>();
            open.Selection = [];
            open.CurrentState = null;
            open.Expanded.Clear();
            return open;
        }
        if (ActiveTab is { Replaceable: true } blank)
        {
            blank.Document = doc;
            blank.FilePath = path;
            blank.History = new History<EditorSelection>();
            blank.Selection = [];
            blank.CurrentState = null;
            blank.Expanded.Clear();
            return blank;
        }
        var tab = new FileTab(doc, path);
        Tabs.Add(tab);
        return tab;
    }

    /// <summary>Keeps what the front tab shows in it, before another comes to the front.</summary>
    private void StashActiveTab()
    {
        if (ActiveTab is not { } tab)
            return;
        tab.Document = Document;
        tab.History = History;
        tab.FilePath = FilePath;
        tab.Selection = Selection;
        tab.CurrentState = CurrentState;
        tab.Refresh();
    }

    /// <summary>Brings <paramref name="tab"/> to the front: the canvas, Navigator, Properties and every view show
    /// its file.</summary>
    private void ShowTab(FileTab tab)
    {
        Session = null;
        ShowWelcome = false;
        if (Document is { } old)
            old.Changed -= OnDocumentChanged;
        History.Changed -= OnHistoryChanged;
        foreach (var t in Tabs)
            t.IsActive = ReferenceEquals(t, tab);
        ActiveTab = tab;
        Document = tab.Document;
        Document.Changed += OnDocumentChanged;
        History = tab.History;
        History.Changed += OnHistoryChanged;
        FilePath = tab.FilePath;
        CurrentState = tab.CurrentState;
        _expanded = tab.Expanded;
        Selection = tab.Selection.Where(Document.Contains).ToList();
        RefreshComponents();
        RefreshAssets();
        RefreshControlStyle();
        LoadTokens();
        LoadTranslations();
        StartSimulation();
        RefreshAll();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnHistoryChanged(object? sender, EventArgs e)
    {
        ActiveTab?.Refresh();
        OnPropertyChanged(nameof(Title));
    }

    [RelayCommand]
    private void SwitchTab(FileTab? tab)
    {
        if (tab is null || ReferenceEquals(tab, ActiveTab) || !Tabs.Contains(tab))
            return;
        StashActiveTab();
        ShowTab(tab);
        Status = tab.Name;
    }

    /// <summary>Closes a tab, asking first whether to save changes. The last tab closed leaves the Welcome page.</summary>
    [RelayCommand]
    private async Task CloseTab(FileTab? tab)
    {
        tab ??= ActiveTab;
        if (tab is null)
            return;
        if (ReferenceEquals(tab, ActiveTab))
            StashActiveTab();
        if (tab.History.IsDirty)
        {
            var answer = Dialogs is null ? null : await Dialogs.AskSaveAsync(tab.Name);
            if (answer is null)
                return;
            if (answer == true)
            {
                if (!ReferenceEquals(tab, ActiveTab))
                    SwitchTab(tab);
                await Save();
                if (History.IsDirty)
                    return;
            }
        }
        var index = Tabs.IndexOf(tab);
        Tabs.Remove(tab);
        if (!ReferenceEquals(tab, ActiveTab))
            return;
        if (Tabs.Count == 0)
        {
            ActiveTab = null;
            New();
            ShowWelcome = true;
            return;
        }
        ShowTab(Tabs[Math.Clamp(index, 0, Tabs.Count - 1)]);
    }

    [RelayCommand]
    private void NextTab() => StepTab(1);

    [RelayCommand]
    private void PreviousTab() => StepTab(-1);

    private void StepTab(int step)
    {
        if (ActiveTab is not { } tab || Tabs.Count < 2)
            return;
        SwitchTab(Tabs[((Tabs.IndexOf(tab) + step) % Tabs.Count + Tabs.Count) % Tabs.Count]);
    }
}
