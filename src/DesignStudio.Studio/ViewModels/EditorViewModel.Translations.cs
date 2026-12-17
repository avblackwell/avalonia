using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;
using DesignStudio.Scene.Projects;

namespace DesignStudio.Studio.ViewModels;

/// <summary>The Translations view: the project's languages, a preview of any language on the canvas, and a table of
/// the open file's strings marked for translation with a field per language. It imports and exports translation
/// JSON, writes Qt <c>.ts</c> and <c>.qm</c> files, and tests the file for missing translations and text that no
/// longer fits. Translations are kept in the project's <c>i18n/translations.json</c>.</summary>
public sealed partial class EditorViewModel
{
    public const string SourceLanguage = "Source text";

    public Translations TranslationSet { get; private set; } = new();

    public ObservableCollection<TranslationRowViewModel> TranslationRows { get; } = [];

    /// <summary>The languages, for the table's columns.</summary>
    public ObservableCollection<string> TranslationLanguages { get; } = [];

    /// <summary>The source text, then each language, for the preview picker.</summary>
    public ObservableCollection<string> PreviewChoices { get; } = [SourceLanguage];

    /// <summary>Whether text typed into text properties is saved wrapped in <c>qsTr()</c>, as in Qt Design Studio.</summary>
    [ObservableProperty]
    public partial bool WrapTextForTranslation { get; set; } = true;

    [ObservableProperty]
    public partial string NewLanguage { get; set; } = "";

    /// <summary>The language the canvas shows; the source text when <see cref="SourceLanguage"/>.</summary>
    [ObservableProperty]
    public partial string PreviewLanguage { get; set; } = SourceLanguage;

    /// <summary>The last test's summary, such as "3 fine, 1 missing".</summary>
    [ObservableProperty]
    public partial string? TranslationTestSummary { get; set; }

    private Dictionary<(ItemId, string), TranslationResult> _testResults = new();

    partial void OnPreviewLanguageChanged(string value) => PublishTranslation();

    private void PublishTranslation()
    {
        if (ReferenceEquals(Document.Types, TypeRegistry.Builtin))
            return;
        Document.Types.Translation = TranslationSet.Preview(PreviewLanguage == SourceLanguage ? null : PreviewLanguage);
        Document.NotifyOutsideChange();
    }

    private void LoadTranslations()
    {
        try
        {
            TranslationSet = TokenRoot is { } root ? Translations.Load(root) : new Translations();
        }
        catch (InvalidOperationException e)
        {
            TranslationSet = new Translations();
            Status = $"Could not read the translations: {e.Message}";
        }
        _testResults.Clear();
        TranslationTestSummary = null;
        if (!TranslationSet.Languages.Contains(PreviewLanguage))
            PreviewLanguage = SourceLanguage;
        RefreshTranslations();
        if (!ReferenceEquals(Document.Types, TypeRegistry.Builtin))
            Document.Types.Translation = TranslationSet.Preview(PreviewLanguage == SourceLanguage ? null : PreviewLanguage);
    }

    /// <summary>Lists the file's strings again, one row per key, and the languages.</summary>
    private void RefreshTranslations()
    {
        if (!TranslationLanguages.SequenceEqual(TranslationSet.Languages))
        {
            TranslationLanguages.Clear();
            foreach (var language in TranslationSet.Languages)
                TranslationLanguages.Add(language);
            var preview = PreviewLanguage;
            PreviewChoices.Clear();
            PreviewChoices.Add(SourceLanguage);
            foreach (var language in TranslationSet.Languages)
                PreviewChoices.Add(language);
            PreviewLanguage = PreviewChoices.Contains(preview) ? preview : SourceLanguage;
        }
        var strings = Translations.Translatables(Document);
        var rows = strings.GroupBy(t => (t.Key, t.ById)).Select(g =>
        {
            var results = g.Select(t => _testResults.TryGetValue((t.Item, t.Prop), out var r) ? r : (TranslationResult?)null).ToList();
            var worst = results.Contains(TranslationResult.Missing) ? TranslationResult.Missing
                : results.Contains(TranslationResult.Exceeds) ? TranslationResult.Exceeds
                : results.Contains(TranslationResult.Success) ? TranslationResult.Success : (TranslationResult?)null;
            var where = string.Join(", ", g.Select(t => $"{Label(t.Item)}.{t.Prop}").Distinct());
            return new TranslationRowViewModel(this, g.Key.Key, g.Key.ById, where, g.First().Item, worst);
        }).ToList();
        if (rows.Select(r => (r.Key, r.Result)).SequenceEqual(TranslationRows.Select(r => (r.Key, r.Result))))
            return;
        TranslationRows.Clear();
        foreach (var row in rows)
            TranslationRows.Add(row);

        string Label(ItemId id) => Document.Get(id) is { } item ? item.Name.Length > 0 ? item.Name : item.TypeName : "?";
    }

    /// <summary>Changes the translations and saves them. Without a project there is nowhere to keep them.</summary>
    public bool EditTranslations(Func<Translations, string?> change)
    {
        if (TokenRoot is not { } root)
        {
            Status = "Save the file in a project folder to keep translations";
            return false;
        }
        var set = TranslationSet.Clone();
        if (change(set) is { } refusal)
        {
            Status = refusal;
            return false;
        }
        if (set.SameAs(TranslationSet))
            return false;
        try
        {
            set.Save(root);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"Could not save the translations: {e.Message}";
            return false;
        }
        TranslationSet = set;
        RefreshTranslations();
        PublishTranslation();
        return true;
    }

    [RelayCommand]
    private void AddLanguage()
    {
        var language = NewLanguage.Trim();
        if (EditTranslations(set => set.AddLanguage(language) ? null : $"\"{language}\" cannot be added: use a locale code such as fi or pt_BR that is not there yet"))
            NewLanguage = "";
    }

    [RelayCommand]
    private void RemoveLanguage(string language) => EditTranslations(set => { set.RemoveLanguage(language); return null; });

    /// <summary>Reads translation JSON, such as one exported from Qt Design Studio, into the project's.</summary>
    public void ImportTranslations(string path)
    {
        Translations imported;
        try
        {
            imported = Translations.FromJson(File.ReadAllText(path));
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Status = $"Could not import {Path.GetFileName(path)}: {e.Message}";
            return;
        }
        if (EditTranslations(set => { set.Merge(imported); return null; }))
            Status = $"Imported {imported.Entries.Count} strings from {Path.GetFileName(path)}";
    }

    /// <summary>Writes the open file's strings and their translations as JSON.</summary>
    public void ExportTranslations(string path)
    {
        var keys = Translations.Translatables(Document).Select(t => t.Key).ToHashSet();
        try
        {
            File.WriteAllText(path, TranslationSet.ToJson(keys));
            Status = $"Exported {keys.Count} strings to {Path.GetFileName(path)}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"Could not export: {e.Message}";
        }
    }

    [RelayCommand]
    private async Task ImportTranslationsAsk()
    {
        if (Dialogs is not null && await Dialogs.OpenJsonAsync("Import translations") is { } path)
            ImportTranslations(path);
    }

    [RelayCommand]
    private async Task ExportTranslationsAsk()
    {
        if (Dialogs is not null && await Dialogs.SaveJsonAsync("Export translations", "translations.json") is { } path)
            ExportTranslations(path);
    }

    /// <summary>The strings of every scene file in the project, by file name, for Qt's files.</summary>
    private List<(string Context, IReadOnlyList<Translatable> Strings)> ProjectStrings(string root)
    {
        var output = new List<(string, IReadOnlyList<Translatable>)>();
        foreach (var file in Translations.ProjectSceneFiles(root))
        {
            SceneDocument doc;
            try
            {
                doc = file == FilePath ? Document : Scene.Qml.QmlReader.Load(File.ReadAllText(file), Document.Types);
            }
            catch (Exception e) when (e is Scene.Qml.QmlSyntaxException or Scene.Qml.QmlLoadException or IOException)
            {
                continue;
            }
            var strings = Translations.Translatables(doc);
            if (strings.Count > 0)
                output.Add((Path.GetFileNameWithoutExtension(file).Replace(".ui", ""), strings));
        }
        return output;
    }

    /// <summary>Writes <c>i18n/&lt;project&gt;_&lt;language&gt;.ts</c> for each language, as Qt Linguist reads.</summary>
    [RelayCommand]
    private void GenerateTs() => GenerateQtFiles("ts", (language, files) => System.Text.Encoding.UTF8.GetBytes(TranslationSet.TsFile(language, files)));

    /// <summary>Writes <c>i18n/&lt;project&gt;_&lt;language&gt;.qm</c> for each language, as the running app loads.</summary>
    [RelayCommand]
    private void GenerateQm() => GenerateQtFiles("qm", TranslationSet.QmFile);

    private void GenerateQtFiles(string extension, Func<string, List<(string, IReadOnlyList<Translatable>)>, byte[]> make)
    {
        if (TokenRoot is not { } root || TranslationSet.Languages.Count == 0)
        {
            Status = "Add a language in a saved project first";
            return;
        }
        var files = ProjectStrings(root);
        var project = Path.GetFileName(root);
        try
        {
            Directory.CreateDirectory(Path.Combine(root, Translations.Folder));
            foreach (var language in TranslationSet.Languages)
                File.WriteAllBytes(Path.Combine(root, Translations.Folder, $"{project}_{language}.{extension}"), make(language, files));
            Status = $"Wrote {TranslationSet.Languages.Count} .{extension} files to {Translations.Folder}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"Could not write the .{extension} files: {e.Message}";
        }
    }

    /// <summary>Tests the open file: each string is fine, missing a translation, or wider than its Text in some
    /// language. The canvas outlines them; a report is written next to the translations.</summary>
    [RelayCommand]
    private void TestTranslations()
    {
        if (LayoutProvider?.Invoke() is not { } layout)
            return;
        var results = TranslationSet.Test(layout);
        _testResults = results.ToDictionary(r => (r.String.Item, r.String.Prop), r => r.Result);
        TranslationTestSummary = results.Count == 0 ? "No strings are marked for translation."
            : $"{results.Count(r => r.Result == TranslationResult.Success)} fine, {results.Count(r => r.Result == TranslationResult.Missing)} missing, "
              + $"{results.Count(r => r.Result == TranslationResult.Exceeds)} too wide";
        if (TokenRoot is { } root)
        {
            try
            {
                Directory.CreateDirectory(Path.Combine(root, Translations.Folder));
                File.WriteAllText(Path.Combine(root, Translations.Folder, "test-report.json"), Translations.ReportJson(Document, results));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Status = $"Could not write the test report: {e.Message}";
            }
        }
        RefreshTranslations();
        TranslationResultsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The last test's result for each string on the canvas, for outlining.</summary>
    public IReadOnlyDictionary<(ItemId Item, string Prop), TranslationResult> TranslationResults => _testResults;

    public event EventHandler? TranslationResultsChanged;

    [RelayCommand]
    private void ClearTranslationTest()
    {
        _testResults.Clear();
        TranslationTestSummary = null;
        RefreshTranslations();
        TranslationResultsChanged?.Invoke(this, EventArgs.Empty);
    }

    public static IBrush ResultBrush(TranslationResult? result) => result switch
    {
        TranslationResult.Success => new SolidColorBrush(Color.Parse("#2e9e4f")),
        TranslationResult.Missing => new SolidColorBrush(Color.Parse("#d93025")),
        TranslationResult.Exceeds => new SolidColorBrush(Color.Parse("#f29900")),
        _ => Brushes.Transparent,
    };
}

public sealed partial class TranslationRowViewModel(EditorViewModel editor, string key, bool byId, string where, ItemId item, TranslationResult? result)
    : ObservableObject
{
    public string Key { get; } = key;
    public bool ById { get; } = byId;
    public ItemId Item { get; } = item;

    /// <summary>Where the file uses it, such as <c>title.text</c>.</summary>
    public string Where { get; } = where;

    public TranslationResult? Result { get; } = result;

    public IBrush ResultBrush => EditorViewModel.ResultBrush(Result);

    public string ResultText => Result switch
    {
        TranslationResult.Success => "Success",
        TranslationResult.Missing => "Missing translation",
        TranslationResult.Exceeds => "Exceeds boundaries",
        _ => "",
    };

    public IReadOnlyList<TranslationCellViewModel> Cells =>
        editor.TranslationSet.Languages.Select(l => new TranslationCellViewModel(editor, Key, l)).ToList();

    [RelayCommand]
    private void SelectItem() => editor.Select([Item]);
}

public sealed partial class TranslationCellViewModel(EditorViewModel editor, string key, string language) : ObservableObject
{
    public string Language { get; } = language;

    public string Text
    {
        get => editor.TranslationSet.Get(key, Language) ?? "";
        set => editor.EditTranslations(set => { set.Set(key, Language, value); return null; });
    }
}
