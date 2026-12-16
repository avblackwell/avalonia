using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;
using DesignStudio.Scene.Projects;

namespace DesignStudio.Studio.ViewModels;

/// <summary>The Design Tokens view: the project's collections of color, number, string and flag tokens with a value
/// per mode. Every change is saved at once to <c>Generated/DesignSystem</c> with its generated QML, and the canvas
/// shows the active modes' values. Properties bind to a token from their ⋯ menu.</summary>
public sealed partial class EditorViewModel
{
    /// <summary>The project's tokens as last saved.</summary>
    public DesignTokens TokenSet { get; private set; } = new();

    /// <summary>The project folder tokens are kept in, once the file is saved in a project.</summary>
    public string? TokenRoot { get; private set; }

    public ObservableCollection<TokenCollectionViewModel> TokenCollections { get; } = [];

    public bool HasTokenRoot => TokenRoot is not null;

    private void LoadTokens()
    {
        // Read again with each file, so tokens changed elsewhere show.
        var root = BaseDirectory is { } dir && !ReferenceEquals(Document.Types, TypeRegistry.Builtin) ? Scene.Components.ProjectRoot(dir) : null;
        TokenRoot = root;
        try
        {
            TokenSet = root is null ? new DesignTokens() : DesignTokens.Load(root);
        }
        catch (InvalidOperationException e)
        {
            TokenSet = new DesignTokens();
            Status = $"Could not read the design tokens: {e.Message}";
        }
        OnPropertyChanged(nameof(HasTokenRoot));
        RefreshTokens();
    }

    private void RefreshTokens()
    {
        TokenCollections.Clear();
        for (var i = 0; i < TokenSet.Collections.Count; i++)
            TokenCollections.Add(new TokenCollectionViewModel(this, i));
    }

    /// <summary>Changes the tokens, saves them and shows them on the canvas. Without a project there is nowhere to
    /// keep them. <paramref name="rebuild"/> lists the view again, for changes to what it holds.</summary>
    public bool EditTokens(Func<DesignTokens, string?> change, bool rebuild = true)
    {
        if (TokenRoot is not { } root)
        {
            Status = "Save the file in a project folder to keep design tokens";
            return false;
        }
        var set = TokenSet.Clone();
        if (change(set) is { } refusal)
        {
            Status = refusal;
            return false;
        }
        if (set.SameAs(TokenSet))
            return false;
        try
        {
            set.Save(root);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"Could not save the design tokens: {e.Message}";
            return false;
        }
        TokenSet = set;
        Document.Types.Tokens = set.Resolve();
        Document.NotifyOutsideChange();
        if (rebuild)
            RefreshTokens();
        RefreshProperties();
        return true;
    }

    /// <summary>What the last token import did, shown in the Design Tokens view.</summary>
    [ObservableProperty]
    public partial string? TokenImportMessage { get; set; }

    /// <summary>Asks for token files exported from Figma and imports them.</summary>
    [RelayCommand]
    private async Task ImportTokens()
    {
        if (Dialogs is not null && await Dialogs.OpenTokenFilesAsync() is { Count: > 0 } paths)
            ImportTokenFiles(paths);
    }

    /// <summary>Imports Figma variables (REST API JSON) or Design Tokens JSON files exported from Figma: a collection
    /// named like one there replaces it.</summary>
    public void ImportTokenFiles(IEnumerable<string> paths)
    {
        List<TokenCollection> collections;
        try
        {
            collections = TokenImport.ReadFiles(paths.Select(p => (Path.GetFileName(p), File.ReadAllText(p))).ToList());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            TokenImportMessage = $"Could not import: {e.Message}";
            return;
        }
        var count = collections.Sum(c => c.Variables.Count);
        if (EditTokens(set => { set.Merge(collections); return null; }))
            TokenImportMessage = $"Imported {count} token{(count == 1 ? "" : "s")} in {string.Join(", ", collections.Select(c => c.Name))}";
        else
            TokenImportMessage = TokenRoot is null ? "Save the file in a project folder to keep design tokens." : "Nothing changed.";
    }

    [RelayCommand]
    private void AddTokenCollection() => EditTokens(set => { set.AddCollection(); return null; });

    /// <summary>The token paths a property of <paramref name="kind"/> can bind to.</summary>
    private IReadOnlyList<string> TokensFor(PropKind? kind) =>
        kind is not null && TokenKinds.ForProp(kind) is { } tokenKind
            ? TokenSet.Paths().Where(p => p.Kind == tokenKind).Select(p => p.Path).ToList()
            : [];

    /// <summary>Binds a property of the selected item to token <paramref name="path"/>, importing the token module
    /// if the file lacks it. One undo step.</summary>
    private void BindToToken(PropertyRowViewModel row, string path)
    {
        if (Selection is not [var id])
            return;
        var ops = new List<Op>();
        var import = $"import {DesignTokens.Module}";
        var lines = Document.Header.Split('\n').ToList();
        if (!lines.Any(l => l.Trim() == import))
        {
            var at = lines.FindLastIndex(l => l.TrimStart().StartsWith("import ", StringComparison.Ordinal)) + 1;
            lines.Insert(at, import);
            ops.Add(new Op.SetHeader(string.Join('\n', lines)));
        }
        ops.Add(new Op.SetProp(id, CurrentState, row.Name, new PropValue.Binding(path)));
        Edit($"Bind {row.Label} to {path}", ops);
    }
}

public sealed partial class TokenCollectionViewModel(EditorViewModel editor, int index) : ObservableObject
{
    private TokenCollection Collection => editor.TokenSet.Collections[index];

    public string Name
    {
        get => Collection.Name;
        set => editor.EditTokens(set =>
        {
            value = value.Trim();
            if (!DesignStudio.Scene.Projects.Templates.ValidName(value))
                return $"\"{value}\" cannot name a collection";
            if (set.Collections.Where((_, i) => i != index).Any(c => c.Name == value))
                return $"There is already a collection named {value}";
            set.Collections[index].Name = value;
            return null;
        });
    }

    public IReadOnlyList<string> ModeNames => Collection.Modes;

    /// <summary>The mode the canvas shows and the app starts in.</summary>
    public int ActiveMode
    {
        get => Collection.Active;
        set
        {
            if (value >= 0)
                editor.EditTokens(set => { set.Collections[index].Active = value; return null; }, rebuild: false);
        }
    }

    public IReadOnlyList<TokenModeViewModel> Modes =>
        Collection.Modes.Select((_, m) => new TokenModeViewModel(editor, index, m)).ToList();

    public IReadOnlyList<TokenVariableViewModel> Variables =>
        Collection.Variables.Select((_, v) => new TokenVariableViewModel(editor, index, v)).ToList();

    [RelayCommand]
    private void AddToken(TokenKind kind) => editor.EditTokens(set => { set.Collections[index].AddVariable(kind); return null; });

    [RelayCommand]
    private void AddMode() => editor.EditTokens(set => { set.Collections[index].AddMode(); return null; });

    [RelayCommand]
    private void Delete() => editor.EditTokens(set => { set.Collections.RemoveAt(index); return null; });
}

public sealed partial class TokenModeViewModel(EditorViewModel editor, int collection, int index) : ObservableObject
{
    public string Name
    {
        get => editor.TokenSet.Collections[collection].Modes[index];
        set => editor.EditTokens(set =>
        {
            value = value.Trim();
            var modes = set.Collections[collection].Modes;
            if (value.Length == 0 || modes.Where((_, i) => i != index).Contains(value))
                return $"\"{value}\" cannot name another mode";
            modes[index] = value;
            return null;
        });
    }

    public bool CanRemove => editor.TokenSet.Collections[collection].Modes.Count > 1;

    [RelayCommand]
    private void Remove() => editor.EditTokens(set => { set.Collections[collection].RemoveMode(index); return null; });
}

public sealed partial class TokenVariableViewModel(EditorViewModel editor, int collection, int index) : ObservableObject
{
    private TokenVariable Variable => editor.TokenSet.Collections[collection].Variables[index];

    public string Name
    {
        get => Variable.Name;
        set => editor.EditTokens(set =>
        {
            value = value.Trim();
            var variables = set.Collections[collection].Variables;
            if (!DesignStudio.Scene.Projects.Templates.ValidName(value) || !char.IsAsciiLetterLower(value[0]))
                return $"\"{value}\" cannot name a token: start it with a small letter";
            if (variables.Where((_, i) => i != index).Any(v => v.Name == value && v.Kind == variables[index].Kind))
                return $"There is already a token named {value}";
            variables[index].Name = value;
            return null;
        }, rebuild: false);
    }

    public string Kind => Variable.Kind.ToString();

    /// <summary>Where code reads it, such as <c>Brand.colors.primary</c>.</summary>
    public string Path => $"{editor.TokenSet.Collections[collection].Name}.{Variable.Kind.Category()}.{Variable.Name}";

    public IReadOnlyList<TokenValueViewModel> Values =>
        editor.TokenSet.Collections[collection].Modes.Select((_, m) => new TokenValueViewModel(editor, collection, index, m)).ToList();

    [RelayCommand]
    private void Delete() => editor.EditTokens(set => { set.Collections[collection].Variables.RemoveAt(index); return null; });
}

public sealed partial class TokenValueViewModel(EditorViewModel editor, int collection, int variable, int mode) : ObservableObject
{
    private TokenVariable Variable => editor.TokenSet.Collections[collection].Variables[variable];

    public string Text
    {
        get => Variable.Values.ElementAtOrDefault(mode) ?? "";
        set
        {
            var kind = Variable.Kind;
            if (editor.EditTokens(set =>
                {
                    if (set.CheckValue(kind, value) is { } problem)
                        return problem;
                    var values = set.Collections[collection].Variables[variable].Values;
                    while (values.Count <= mode)
                        values.Add(kind.DefaultValue());
                    values[mode] = value.Trim();
                    return null;
                }, rebuild: false))
                OnPropertyChanged(nameof(Swatch));
            else
                OnPropertyChanged();
        }
    }

    public bool IsColor => Variable.Kind == TokenKind.Color;

    /// <summary>The color it resolves to in this mode, following references.</summary>
    public IBrush Swatch
    {
        get
        {
            var set = editor.TokenSet.Clone();
            set.Collections[collection].Active = mode;
            var path = $"{set.Collections[collection].Name}.colors.{Variable.Name}";
            return set.Resolve().GetValueOrDefault(path) is PropValue.Color c ? new SolidColorBrush(Player.Painter.ToColor(c.Value)) : Brushes.Transparent;
        }
    }
}
