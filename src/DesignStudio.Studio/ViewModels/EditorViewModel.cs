using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Runtime;
using DesignStudio.Scene;
using DesignStudio.Scene.Projects;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Studio.ViewModels;

/// <summary>What undo restores along with the content: the selection and the state being edited.</summary>
public sealed record EditorSelection(IReadOnlyList<ItemId> Items, StateId? State);

/// <summary>Asks the user for files. The main window implements it with Avalonia's storage provider.</summary>
public interface IFileDialogs
{
    Task<string?> OpenAsync();
    Task<string?> SaveAsync(string suggestedName);

    /// <summary>Asks whether to save a file's changes before closing it: true to save, false to discard, null to
    /// keep it open.</summary>
    Task<bool?> AskSaveAsync(string name) => Task.FromResult<bool?>(null);

    /// <summary>Asks for a new project's settings; null if cancelled.</summary>
    Task<DesignStudio.Scene.Projects.ProjectSpec?> NewProjectAsync(DesignStudio.Scene.Projects.ProjectPreset preset = default);

    /// <summary>Asks for a template and a name for a new file; null if cancelled.</summary>
    Task<(DesignStudio.Scene.Projects.FileTemplate Template, string Name)?> NewFileAsync();

    /// <summary>Asks for files to add to the project.</summary>
    Task<IReadOnlyList<string>> PickFilesAsync();

    /// <summary>Opens the easing curve editor on <paramref name="easing"/>; the curve chosen, or null if cancelled.</summary>
    Task<string?> EditEasingAsync(string easing, string title);

    /// <summary>Shows Preferences until it is closed.</summary>
    Task ShowPreferencesAsync(PreferencesViewModel preferences) => Task.CompletedTask;

    /// <summary>Asks for design token files exported from Figma.</summary>
    Task<IReadOnlyList<string>> OpenTokenFilesAsync() => Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>Shows the Workspace Manager until it is closed.</summary>
    Task ShowWorkspaceManagerAsync(WorkspaceManagerViewModel manager) => Task.CompletedTask;

    /// <summary>Opens the Annotation Editor; what was applied, or null if cancelled.</summary>
    Task<AnnotationResult?> EditAnnotationAsync(AnnotationEditorViewModel editor) => Task.FromResult<AnnotationResult?>(null);

    /// <summary>Opens the List Model editor; the elements applied, or null if cancelled.</summary>
    Task<IReadOnlyList<DesignStudio.Scene.ListElement>?> EditListModelAsync(DesignStudio.Scene.ListModelTarget target) =>
        Task.FromResult<IReadOnlyList<DesignStudio.Scene.ListElement>?>(null);

    /// <summary>Puts text on the system clipboard.</summary>
    Task SetClipboardTextAsync(string text) => Task.CompletedTask;

    /// <summary>The system clipboard's text, or null.</summary>
    Task<string?> GetClipboardTextAsync() => Task.FromResult<string?>(null);

    /// <summary>Asks for a JSON file to read, such as translations to import; null if cancelled.</summary>
    Task<string?> OpenJsonAsync(string title) => Task.FromResult<string?>(null);

    /// <summary>Asks where to write a JSON file; null if cancelled.</summary>
    Task<string?> SaveJsonAsync(string title, string suggestedName) => Task.FromResult<string?>(null);
}

/// <summary>
/// The open file and everything the views show about it. All edits go through <see cref="Edit"/>,
/// so each is one undo step that also restores the selection.
/// </summary>
public sealed partial class EditorViewModel : ObservableObject
{
    public const string SampleQml = """
        import QtQuick
        import QtQuick.Controls

        Rectangle {
            id: root
            width: 640
            height: 420
            color: "#f4f5f7"
            property string userName: "Ada"

            Rectangle {
                id: header
                height: 56
                anchors.left: parent.left
                anchors.right: parent.right
                anchors.top: parent.top
                color: "#2d9cdb"
                Text {
                    id: title
                    anchors.left: parent.left
                    anchors.leftMargin: 16
                    anchors.verticalCenter: parent.verticalCenter
                    text: qsTr("Welcome back, %1").arg(root.userName)
                    color: "white"
                    font.pixelSize: 20
                    font.bold: true
                }
            }

            Rectangle {
                id: card
                x: 24
                y: 80
                width: 180
                height: 120
                radius: 8
                color: "white"
                border.color: "#dde1e6"
                border.width: 1
                Text {
                    id: cardLabel
                    x: 16
                    y: 16
                    text: qsTr("Orders")
                    color: "#6b7280"
                }
                Text {
                    id: cardValue
                    x: 16
                    y: 44
                    text: 1200 + 34
                    font.pixelSize: 32
                    font.bold: true
                }
            }

            Button {
                id: refresh
                x: 24
                y: 220
                text: qsTr("Refresh")
            }
        }
        """;

    private Dictionary<ItemId, bool> _expanded = new();
    private Gesture<EditorSelection>? _gesture;
    private Scene.Timelines.Kept? _gestureTimeline;
    private bool _applyingCode;
    private CancellationTokenSource? _codeDebounce;

    public EditorViewModel()
    {
        LoadDocument(QmlReader.Load(SampleQml), null);
    }

    public IFileDialogs? Dialogs { get; set; }

    /// <summary>The Components library: built-in types by category, then the project's own components.</summary>
    public ObservableCollection<ComponentGroup> Components { get; } = [];

    [ObservableProperty]
    public partial SceneDocument Document { get; private set; } = null!;

    public History<EditorSelection> History { get; private set; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(BaseDirectory), nameof(FileName), nameof(FolderName))]
    public partial string? FilePath { get; private set; }

    public string? BaseDirectory => FilePath is null ? null : Path.GetDirectoryName(Path.GetFullPath(FilePath));

    /// <summary>The file's name, as the left panel's header shows it.</summary>
    public string FileName => FilePath is null ? "Untitled.qml" : Path.GetFileName(FilePath);

    /// <summary>The folder the file is in, under its name in the left panel; "Not saved" before it has one.</summary>
    public string FolderName => BaseDirectory is { } folder ? Path.GetFileName(folder) : "Not saved";

    public string Title => $"{(History.IsDirty ? "● " : "")}{(FilePath is null ? "Untitled.qml" : Path.GetFileName(FilePath))} - Design Studio";

    public ObservableCollection<NavigatorNode> Tree { get; } = [];
    public ObservableCollection<PropertyGroupViewModel> PropertyGroups { get; } = [];
    public ObservableCollection<StateChipViewModel> States { get; } = [];
    public ObservableCollection<TransitionRowViewModel> Transitions { get; } = [];

    /// <summary>The selected items, first one primary.</summary>
    public IReadOnlyList<ItemId> Selection { get; private set; } = [];

    [ObservableProperty]
    public partial NavigatorNode? SelectedNode { get; set; }

    /// <summary>The state edits go to. Null is the base state.</summary>
    [ObservableProperty]
    public partial StateId? CurrentState { get; private set; }

    [ObservableProperty]
    public partial string CodeText { get; set; } = "";

    [ObservableProperty]
    public partial string? CodeError { get; private set; }

    [ObservableProperty]
    public partial string Status { get; set; } = "Ready";

    [ObservableProperty]
    public partial double Zoom { get; set; } = 1.0;

    public string ZoomText => $"{Zoom * 100:0}%";

    public string SelectionText => Selection switch
    {
        [] => "Nothing selected",
        [var one] => $"{Document[one].Name} ({Document[one].TypeName})",
        _ => $"{Selection.Count} items",
    };

    /// <summary>Raised when the canvas needs drawing again without a document change, such as a new selection.</summary>
    public event EventHandler? SelectionChanged;

    partial void OnZoomChanged(double value) => OnPropertyChanged(nameof(ZoomText));

    // ---- Loading and saving ----

    private void LoadDocument(SceneDocument doc, string? path)
    {
        StashActiveTab();
        ShowTab(TabFor(doc, path));
    }

    public void OpenPath(string path)
    {
        // A project opens on its main screen.
        if (path.EndsWith(".qmlproject", StringComparison.OrdinalIgnoreCase))
        {
            if (DesignStudio.Scene.Projects.Templates.ProjectMainFile(path) is not { } main)
            {
                Status = $"{Path.GetFileName(path)} names no main file";
                return;
            }
            path = main;
        }
        try
        {
            LoadDocument(QmlReader.Load(File.ReadAllText(path), TypesFor(path)), path);
            RememberRecent(path);
            Status = $"Opened {Path.GetFileName(path)}";
        }
        catch (Exception e) when (e is QmlSyntaxException or QmlLoadException or IOException or UnauthorizedAccessException)
        {
            Status = $"Could not open {Path.GetFileName(path)}: {e.Message}";
        }
    }

    [RelayCommand]
    private void New()
    {
        var doc = QmlReader.Load("import QtQuick\n\nRectangle {\n    id: root\n    width: 640\n    height: 480\n    color: \"white\"\n}\n");
        LoadDocument(doc, null);
        Status = "New file";
    }

    [RelayCommand]
    private async Task Open()
    {
        if (Dialogs is not null && await Dialogs.OpenAsync() is { } path)
            OpenPath(path);
    }

    [RelayCommand]
    private async Task Save()
    {
        if (FilePath is null)
        {
            await SaveAs();
            return;
        }
        WriteTo(FilePath);
    }

    [RelayCommand]
    private async Task SaveAs()
    {
        if (Dialogs is not null && await Dialogs.SaveAsync(FilePath is null ? "Untitled.qml" : Path.GetFileName(FilePath)) is { } path)
            WriteTo(path);
    }

    public void WriteTo(string path)
    {
        try
        {
            File.WriteAllText(path, QmlWriter.Write(Document));
            History.MarkSaved();
            FilePath = path;
            if (ActiveTab is { } tab)
            {
                tab.FilePath = path;
                tab.Refresh();
            }
            OnPropertyChanged(nameof(Title));
            Status = $"Saved {Path.GetFileName(path)}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"Could not save: {e.Message}";
        }
    }

    // ---- Editing ----

    private EditorSelection Snapshot() => new(Selection, CurrentState);

    /// <summary>Applies <paramref name="ops"/> as one undo step, selecting <paramref name="select"/> afterwards if given.</summary>
    public bool Edit(string label, IReadOnlyList<Op> ops, IReadOnlyList<ItemId>? select = null)
    {
        var before = Snapshot();
        try
        {
            History.Commit(Document, label, ops, before, new EditorSelection(select ?? Selection, CurrentState));
        }
        catch (OpException e)
        {
            Status = $"{label}: {e.Message}";
            RefreshAll();
            return false;
        }
        if (select is not null)
            Select(select);
        Status = label;
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (History.Undo(Document) is { } restored)
            Restore(restored, "Undo");
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        if (History.Redo(Document) is { } restored)
            Restore(restored, "Redo");
    }

    private bool CanUndo() => History.CanUndo;
    private bool CanRedo() => History.CanRedo;

    private void Restore(Restored<EditorSelection> restored, string verb)
    {
        CurrentState = restored.Meta.State is { } s && Document.GetState(s) is not null ? s : null;
        Select(restored.Meta.Items.Where(Document.Contains).ToList());
        RefreshStates();
        Status = $"{verb} {restored.Label}";
    }

    private void OnDocumentChanged(object? sender, EventArgs e)
    {
        if (_gesture is not null)
        {
            // While dragging, only the canvas and the values shown change; a color picker shows its own value, and
            // its row stays so the picker stays open.
            if (!_colorEditing)
                RefreshProperties();
            return;
        }
        RefreshAll();
        if (Session is not null && !IsPaused)
        {
            // Under the debugger it starts again under it, at the new lines.
            var debugger = _debugger;
            StopPlay();
            if (debugger is not null)
            {
                debugger.Text = CodeText;
                _debugger = debugger;
                IsDebugging = true;
                StartPlay(new ScriptRuntime(debugger));
            }
            else
                StartPlay();
        }
    }

    /// <summary>The Issues view: the document's problems, errors first.</summary>
    public ObservableCollection<IssueViewModel> Issues { get; } = [];

    public string IssuesText
    {
        get
        {
            var errors = Issues.Count(i => i.Severity == Severity.Error);
            var warnings = Issues.Count - errors;
            return (errors, warnings) switch
            {
                (0, 0) => "",
                _ => string.Join(", ", new[] { errors > 0 ? $"{errors} error{(errors == 1 ? "" : "s")}" : null, warnings > 0 ? $"{warnings} warning{(warnings == 1 ? "" : "s")}" : null }.OfType<string>()),
            };
        }
    }

    private void RefreshIssues()
    {
        Issues.Clear();
        foreach (var issue in Diagnostics.Check(Document))
            Issues.Add(new IssueViewModel(issue.Severity, issue.Item, issue.Message));
        OnPropertyChanged(nameof(IssuesText));
    }

    private void RefreshAll()
    {
        Selection = Selection.Where(Document.Contains).ToList();
        RefreshTree();
        RefreshProperties();
        RefreshStates();
        RefreshTransitions();
        RefreshTimelines();
        RefreshIssues();
        RefreshTranslations();
        if (!_applyingCode)
        {
            CodeText = QmlWriter.Write(Document);
            CodeError = null;
        }
        OnPropertyChanged(nameof(Title));
        ActiveTab?.Refresh();
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(CanArrange));
        OnPropertyChanged(nameof(CanEditListModel));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
    }

    // ---- Selection ----

    public void Select(IReadOnlyList<ItemId> items)
    {
        Selection = items.Distinct().Where(Document.Contains).ToList();
        _syncingNode = true;
        SelectedNode = Selection.Count > 0 ? Find(Tree, Selection[0]) : null;
        _syncingNode = false;
        if (Selection.Count > 0)
            foreach (var ancestor in Document.Ancestors(Selection[0]))
                if (Find(Tree, ancestor.Id) is { } node)
                    node.IsExpanded = true;
        RefreshProperties();
        RefreshKeyable();
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(CanArrange));
        OnPropertyChanged(nameof(CanEditListModel));
        DeleteCommand.NotifyCanExecuteChanged();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Selects from a click: replaces the selection, or with <paramref name="additive"/> toggles the item.</summary>
    public void Click(ItemId? id, bool additive)
    {
        if (id is not { } hit)
        {
            if (!additive)
                Select([]);
            return;
        }
        if (!additive)
            Select([hit]);
        else if (Selection.Contains(hit))
            Select(Selection.Where(s => s != hit).ToList());
        else
            Select([.. Selection, hit]);
    }

    private bool _syncingNode;

    partial void OnSelectedNodeChanged(NavigatorNode? value)
    {
        if (_syncingNode)
            return;
        Select(value is null ? [] : [value.Id]);
    }

    private static NavigatorNode? Find(IEnumerable<NavigatorNode> nodes, ItemId id)
    {
        foreach (var node in nodes)
        {
            if (node.Id == id)
                return node;
            if (Find(node.Children, id) is { } found)
                return found;
        }
        return null;
    }

    private void RefreshTree()
    {
        foreach (var node in Flatten(Tree))
            _expanded[node.Id] = node.IsExpanded;
        // The tree view clears its selection while its items are replaced: that is not the user's choice.
        _syncingNode = true;
        try
        {
            Tree.Clear();
            Tree.Add(Build(Document.RootId));
            SelectedNode = Selection.Count > 0 ? Find(Tree, Selection[0]) : null;
        }
        finally
        {
            _syncingNode = false;
        }

        NavigatorNode Build(ItemId id)
        {
            var item = Document[id];
            var node = new NavigatorNode(id)
            {
                Name = item.Name,
                TypeName = item.TypeName,
                IsHidden = item.Editor.Hidden,
                IsLocked = item.Editor.Locked,
                IsComponent = Document.Types.IsComponent(item.TypeName),
                Annotation = item.Annotation is { } a ? (a.Name.Length > 0 ? a.Name : "") + (a.Comments.Count > 0 ? $" ({a.Comments.Count} comment{(a.Comments.Count == 1 ? "" : "s")})" : "") : null,
                IsExpanded = _expanded.GetValueOrDefault(id, true),
            };
            foreach (var child in item.Children)
                node.Children.Add(Build(child));
            return node;
        }
    }

    private static IEnumerable<NavigatorNode> Flatten(IEnumerable<NavigatorNode> nodes) =>
        nodes.SelectMany(n => Flatten(n.Children).Prepend(n));

    // ---- Properties ----

    private bool _propertiesQueued;

    /// <summary>Shows the latest laid-out values once the canvas has a new layout.</summary>
    public void RefreshPropertiesSoon()
    {
        if (_propertiesQueued)
            return;
        _propertiesQueued = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _propertiesQueued = false;
            if (_gesture is null && !PropertyGroups.SelectMany(g => g.Rows).Any(r => r.Text != r.InitialText))
                RefreshProperties(connections: false);
        });
    }

    private void RefreshProperties(bool connections = true)
    {
        if (_gesture is null && connections)
            RefreshConnections();
        PropertyGroups.Clear();
        RefreshGradientEditor();
        RefreshAnchorEditor();
        if (Selection is not [var id] || Document.Get(id) is not { } item)
            return;
        var type = Document.Types.Get(item.TypeName);
        var identity = new List<PropertyRowViewModel>
        {
            new("id", "Id", PropKind.String, item.Name, true, false, CommitName, _ => { }),
        };
        PropertyGroups.Add(new PropertyGroupViewModel($"{item.TypeName}", identity));
        if (type is not null)
        {
            foreach (var group in type.Groups())
            {
                var rows = type.Props.Where(p => p.Group == group).Select(spec => Row(item, spec.Name, spec.Label, spec.Kind)).ToList();
                PropertyGroups.Add(new PropertyGroupViewModel(group, rows));
            }
        }
        var known = type?.Props.Select(p => p.Name).ToHashSet() ?? [];
        // Anchors have their own section, except on the root, which cannot use it.
        var other = item.Props.Keys.Where(k => !known.Contains(k) && (id == Document.RootId || !k.StartsWith("anchors.", StringComparison.Ordinal)))
            .Select(k => Row(item, k, k, null)).ToList();
        if (other.Count > 0)
            PropertyGroups.Add(new PropertyGroupViewModel("Other (layout, ...)", other));
    }

    private PropertyRowViewModel Row(Item item, string prop, string label, PropKind? kind)
    {
        var value = Document.Value(item.Id, prop, CurrentState);
        var isSet = CurrentState is { } s ? Document.StateValue(item.Id, prop, s) is not null : Document.BaseValue(item.Id, prop) is not null;
        var text = value?.Display() ?? "";
        // Text marked for translation shows as the text itself, and stays marked when changed.
        var translated = kind is PropKind.StringKind && value is PropValue.Binding { Source: var source }
            && Translations.ParseTranslatable(source) is (var key, false) && Translations.Wrap(key) == source.Trim();
        if (translated)
            text = Translations.ParseTranslatable(((PropValue.Binding)value!).Source)!.Value.Key;
        // Where anchors, a layout or a binding decide geometry, show where the item actually is.
        if (prop is "x" or "y" or "width" or "height" && (!isSet || value is PropValue.Binding) && LayoutProvider?.Invoke() is { } layout && Document.Contains(item.Id))
            text = value is PropValue.Binding ? text : PropValue.FormatNumber(Math.Round(layout.Number(item.Id, prop), 2));
        return new PropertyRowViewModel(prop, label, kind, text, isSet, value is PropValue.Binding && !translated, CommitValue, ResetValue)
        {
            IsTranslated = translated,
            Tokens = TokensFor(kind),
            BindToken = BindToToken,
            PreviewColor = PreviewColor,
            FinishColor = () => EndColorGesture(),
            Resolved = kind is PropKind.ColorKind && value is PropValue.Binding && Document.Contains(item.Id) && LayoutProvider?.Invoke() is { } shown
                ? shown.Color(item.Id, prop) : null,
        };
    }

    private void CommitName(PropertyRowViewModel row, string text)
    {
        if (Selection is [var id] && Document[id].Name != text.Trim())
            Edit("Rename", [new Op.RenameItem(id, text.Trim())]);
    }

    /// <summary>The canvas's current layout, so Properties can show where items actually are.</summary>
    public Func<Scene.Eval.SceneLayout?>? LayoutProvider { get; set; }

    private void CommitValue(PropertyRowViewModel row, string text)
    {
        if (Selection is not [var id] || (!row.IsSet && text == row.InitialText))
            return;
        var trimmed = text.Trim();
        PropValue? value = row.Kind is { } kind ? kind.Parse(trimmed) : null;
        // Text people read is saved wrapped in qsTr(), so it can be translated; typed qsTr(...) is kept as written.
        if (row.Kind is PropKind.StringKind)
        {
            if (trimmed.StartsWith("qsTr", StringComparison.Ordinal))
                value = new PropValue.Binding(trimmed);
            else if (text.Length > 0 && Translations.IsDisplayText(row.Name) && (WrapTextForTranslation || row.IsTranslated))
                value = new PropValue.Binding(Translations.Wrap(text));
        }
        if (value is null)
        {
            if (trimmed.Length == 0)
            {
                ResetValue(row);
                return;
            }
            // Anything that is not a plain value is a binding, as when typing in Qt Design Studio.
            value = row.Kind is null ? QmlReader.ParseValue(trimmed, null) : new PropValue.Binding(trimmed);
        }
        if (Document.Value(id, row.Name, CurrentState) == value)
            return;
        if (value is not PropValue.Binding && RecordKeyframes($"Keyframe {row.Label} at {FrameText}", [(id, row.Name, value)]))
            return;
        Edit($"Set {row.Label}", [new Op.SetProp(id, CurrentState, row.Name, value)]);
    }

    private void ResetValue(PropertyRowViewModel row)
    {
        if (Selection is [var id])
            Edit($"Reset {row.Label}", [new Op.SetProp(id, CurrentState, row.Name, null)]);
    }

    // ---- Items ----

    /// <summary>Adds an item of <paramref name="typeName"/> inside the selected container (or beside the selected item).</summary>
    [RelayCommand]
    public void AddItem(string typeName)
    {
        if (Document.Types.Get(typeName) is not { } type)
            return;
        var target = Selection.Count > 0 ? Document[Selection[0]] : Document.Root;
        var parent = Document.Types.Get(target.TypeName)?.Container == true ? target : Document[target.Parent ?? Document.RootId];
        var name = Document.UniqueName(char.ToLowerInvariant(typeName[0]) + typeName[1..]);
        var item = new Item(typeName, name);
        if (StudioShapes.InitialSize(typeName) is var (sw, sh))
            item.With("width", new PropValue.Number(sw)).With("height", new PropValue.Number(sh));
        else if (typeName is "Rectangle" or "Item" or "MouseArea" or "Image")
        {
            item.With("width", new PropValue.Number(100)).With("height", new PropValue.Number(100));
            if (typeName == "Rectangle")
                item.With("color", new PropValue.Color(Rgba.Rgb(0xc4c4c4)));
        }
        var ops = new List<Op> { new Op.InsertItem(Subtree.Single(item), parent.Id, parent.Children.Count) };
        if (ImportFor(type.Module) is { } header)
            ops.Add(new Op.SetHeader(header));
        Edit($"Add {typeName}", ops, [item.Id]);
    }

    /// <summary>The header with <paramref name="module"/> imported, or null if it already is.</summary>
    private string? ImportFor(string module)
    {
        // Project components need no import.
        if (module.Length == 0)
            return null;
        var header = Document.Header;
        var lines = header.Split('\n');
        if (lines.Any(l => l.Trim().StartsWith($"import {module}", StringComparison.Ordinal)
                           && (l.Trim().Length == $"import {module}".Length || l.Trim()[$"import {module}".Length] is ' ' or ';')))
            return null;
        var last = Array.FindLastIndex(lines, l => l.TrimStart().StartsWith("import ", StringComparison.Ordinal));
        var list = lines.ToList();
        list.Insert(last + 1, $"import {module}");
        return string.Join('\n', list);
    }

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void Delete()
    {
        // Removing a parent removes its children: skip those.
        var removable = Fragments.Copyable(Document, Selection);
        if (removable.Count == 0)
            return;
        var parent = Document[removable[0]].Parent;
        Edit(removable.Count == 1 ? $"Delete {Document[removable[0]].Name}" : $"Delete {removable.Count} items",
            removable.Select(id => (Op)new Op.RemoveItem(id)).ToList(), parent is { } p ? [p] : []);
    }

    private bool CanDelete() => Selection.Any(id => id != Document.RootId);

    [RelayCommand]
    public void ToggleHidden(NavigatorNode node)
    {
        var flags = Document[node.Id].Editor;
        Edit(flags.Hidden ? "Show item" : "Hide item", [new Op.SetEditorFlags(node.Id, flags with { Hidden = !flags.Hidden })]);
    }

    [RelayCommand]
    public void ToggleLocked(NavigatorNode node)
    {
        var flags = Document[node.Id].Editor;
        Edit(flags.Locked ? "Unlock item" : "Lock item", [new Op.SetEditorFlags(node.Id, flags with { Locked = !flags.Locked })]);
    }

    /// <summary>Moves an item up or down among its siblings.</summary>
    public void Reorder(ItemId id, int delta)
    {
        if (Document[id].Parent is not { } parent)
            return;
        var index = Document[parent].Children.IndexOf(id) + delta;
        if (index < 0 || index >= Document[parent].Children.Count)
            return;
        Edit("Reorder", [new Op.MoveItem(id, parent, index)]);
    }

    [RelayCommand]
    private void MoveUp()
    {
        if (Selection is [var id])
            Reorder(id, -1);
    }

    [RelayCommand]
    private void MoveDown()
    {
        if (Selection is [var id])
            Reorder(id, 1);
    }

    // ---- Canvas gestures ----

    /// <summary>Starts a drag that moves or resizes the selection; finish it with <see cref="EndGesture"/>.</summary>
    public void BeginGesture(string label)
    {
        _gesture?.Cancel();
        _gesture = new Gesture<EditorSelection>(Document, label, Snapshot());
        _gestureTimeline = Recording ? ActiveTimeline : null;
    }

    /// <summary>Shows the drag's current effect: <paramref name="changes"/> are the values for each item.</summary>
    public void UpdateGesture(IReadOnlyList<(ItemId Id, string Prop, double Value)> changes, bool round = true)
    {
        if (_gesture is null)
            return;
        try
        {
            _gesture.Update(RecordGesture(_gestureTimeline, changes)
                ?? changes.Select(c => (Op)new Op.SetProp(c.Id, CurrentState, c.Prop, new PropValue.Number(round ? Math.Round(c.Value) : c.Value))).ToList());
        }
        catch (OpException e)
        {
            Status = e.Message;
        }
    }

    /// <summary>Shows a color the picker is on, as part of one undo step that closing the picker ends.</summary>
    private void PreviewColor(PropertyRowViewModel row, Rgba color)
    {
        if (Selection is not [var id])
            return;
        if (_gesture is null)
        {
            BeginGesture($"Set {row.Label}");
            _colorEditing = true;
        }
        try
        {
            _gesture!.Update([new Op.SetProp(id, CurrentState, row.Name, new PropValue.Color(color))]);
        }
        catch (OpException e)
        {
            Status = e.Message;
        }
    }

    /// <summary>Ends a color picker's edit as one undo step.</summary>
    public void FinishColorEdit() => EndColorGesture();

    private bool _colorEditing;

    private void EndColorGesture()
    {
        if (_gesture is not null && _colorEditing)
        {
            _colorEditing = false;
            EndGesture(commit: true);
        }
    }

    public void EndGesture(bool commit)
    {
        if (_gesture is not { } gesture)
            return;
        _gesture = null;
        if (commit)
        {
            gesture.Commit(History, Snapshot());
            Status = gesture.Label;
        }
        else
            gesture.Cancel();
        RefreshAll();
    }

    // ---- States ----

    private void RefreshStates()
    {
        States.Clear();
        States.Add(new StateChipViewModel(null, "Base", Document.DefaultState is null) { IsCurrent = CurrentState is null });
        foreach (var state in Document.States)
            States.Add(new StateChipViewModel(state.Id, state.Name, Document.DefaultState == state.Id) { IsCurrent = CurrentState == state.Id });
    }

    [RelayCommand]
    private void SelectState(StateChipViewModel? chip)
    {
        CurrentState = chip?.Id;
        RefreshStates();
        RefreshProperties();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void AddState()
    {
        var n = 1;
        while (Document.FindState($"State{n}") is not null)
            n++;
        var state = new State($"State{n}");
        if (Edit("Add state", [new Op.AddState(state, Document.States.Count)]))
            SelectState(States.FirstOrDefault(s => s.Id == state.Id));
    }

    [RelayCommand]
    private void DeleteState(StateChipViewModel? chip)
    {
        if (chip?.Id is not { } id)
            return;
        var ops = new List<Op>();
        if (Document.DefaultState == id)
            ops.Add(new Op.SetDefaultState(null));
        ops.Add(new Op.RemoveState(id));
        if (CurrentState == id)
            CurrentState = null;
        Edit("Delete state", ops);
    }

    // ---- Code ----

    partial void OnCodeTextChanged(string value)
    {
        if (_applyingCode || value == QmlWriter.Write(Document))
            return;
        _codeDebounce?.Cancel();
        var cts = _codeDebounce = new CancellationTokenSource();
        _ = ApplyCodeLater(value, cts.Token);
    }

    private async Task ApplyCodeLater(string text, CancellationToken token)
    {
        try
        {
            await Task.Delay(400, token);
        }
        catch (TaskCanceledException)
        {
            return;
        }
        ApplyCode(text);
    }

    /// <summary>Applies typed code to the design once it parses, as one undoable step. A syntax error
    /// is shown and the design stays as it was until the code is fixed.</summary>
    public void ApplyCode(string text)
    {
        // Applied now, a pending apply of what was typed is not needed.
        _codeDebounce?.Cancel();
        SceneDocument parsed;
        try
        {
            parsed = QmlReader.Load(text, Document.Types);
        }
        catch (QmlSyntaxException e)
        {
            CodeError = $"Line {e.Error.Line}, column {e.Error.Column}: {e.Error.Message}";
            return;
        }
        catch (QmlLoadException e)
        {
            CodeError = e.Message;
            return;
        }
        CodeError = null;
        _applyingCode = true;
        try
        {
            Edit("Edit code", [new Op.ReplaceContent(parsed.Snapshot())], Selection.Where(parsed.Contains).ToList());
        }
        finally
        {
            _applyingCode = false;
        }
    }

    /// <summary>Drops code edits that do not parse and shows the design's code again.</summary>
    [RelayCommand]
    private void UseDesign()
    {
        _codeDebounce?.Cancel();
        CodeText = QmlWriter.Write(Document);
        CodeError = null;
    }

    // ---- Play ----

    /// <summary>Builds a running session; the canvas supplies one that measures text and images as it draws.</summary>
    public Func<SceneDocument, ScriptRuntime?, PlaySession>? SessionFactory { get; set; }

    /// <summary>The running design while Play is on.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPlaying), nameof(PlayLabel))]
    public partial PlaySession? Session { get; private set; }

    public bool IsPlaying => Session is not null;

    partial void OnSessionChanged(PlaySession? value) => OnPropertyChanged(nameof(CanvasTimeline));
    public string PlayLabel => IsPlaying ? "■ Design" : "▶ Play";

    /// <summary>What the running design printed, and the editor's own messages.</summary>
    public ObservableCollection<string> Output { get; } = [];

    private int _printed;

    [RelayCommand]
    private void TogglePlay()
    {
        if (Session is not null)
        {
            StopPlay();
            Status = "Back to design";
            return;
        }
        StartPlay();
        Status = "Playing: clicks go to the design; editing it starts it again";
    }

    private void StartPlay(ScriptRuntime? runtime = null)
    {
        var session = SessionFactory?.Invoke(Document, runtime) ?? new PlaySession(Document, runtime: runtime);
        _printed = 0;
        Output.Add($"--- {DateTime.Now:T} Playing {(FilePath is null ? "Untitled.qml" : Path.GetFileName(FilePath))}");
        session.Changed += (_, _) => CollectOutput();
        Session = session;
        CollectOutput();
    }

    private void StopPlay()
    {
        if (IsPaused)
        {
            // Paused code runs on first; the design stops once it returns.
            Resume(DebugAction.Detach);
            Avalonia.Threading.Dispatcher.UIThread.Post(StopPlay);
            return;
        }
        if (IsDebugging)
            EndDebugging();
        if (Session is null)
            return;
        CollectOutput();
        Session = null;
    }

    private void CollectOutput()
    {
        if (Session is not { } session)
            return;
        foreach (var line in session.Runtime.Output.Skip(_printed))
            Output.Add(line.Level is "log" or "info" or "debug" ? line.Text : $"{line.Level}: {line.Text}");
        _printed = session.Runtime.Output.Count;
    }

    // ---- Zoom ----

    [RelayCommand]
    private void ZoomIn() => Zoom = Math.Min(16, Zoom * 1.25);

    [RelayCommand]
    private void ZoomOut() => Zoom = Math.Max(0.1, Zoom / 1.25);

    [RelayCommand]
    private void ZoomReset() => Zoom = 1;
}
