using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DesignStudio.Scene;
using DesignStudio.Scene.Projects;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public sealed class TranslationViewTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ds-i18n-{Guid.NewGuid():N}");

    public TranslationViewTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static Dock.Model.Core.IDockable? Find(Dock.Model.Core.IDockable dockable, string id) =>
        dockable.Id == id ? dockable
        : dockable is Dock.Model.Core.IDock dock ? dock.VisibleDockables?.Select(d => Find(d, id)).FirstOrDefault(d => d is not null) : null;

    [AvaloniaFact]
    public void LanguagesArePreviewedTestedAndWrittenForQt()
    {
        var main = Templates.CreateProject(new ProjectSpec("Demo", _dir, 640, 480, ProjectPreset.Empty));
        var root = Path.Combine(_dir, "Demo");
        var editor = new EditorViewModel();
        editor.OpenPath(main);
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(["Press me", "Hello {}"], editor.TranslationRows.Select(r => r.Key).Order().Reverse());

        editor.NewLanguage = "fi";
        editor.AddLanguageCommand.Execute(null);
        editor.NewLanguage = "de";
        editor.AddLanguageCommand.Execute(null);
        Assert.Equal(["fi", "de"], editor.TranslationLanguages);
        var hello = editor.TranslationRows.Single(r => r.Key == "Hello {}");
        hello.Cells[0].Text = "Hei {}";
        hello.Cells[1].Text = "Hallo {}";
        editor.TranslationRows.Single(r => r.Key == "Press me").Cells[0].Text = "Paina tästä";
        Assert.Equal("Hei {}", Translations.Load(root).Get("Hello {}", "fi"));

        // Previewing a language shows its text on the canvas.
        var label = editor.Document.FindByName("label")!.Id;
        Assert.Equal("Hello {}", editor.LayoutProvider!()!.Text(label, "text"));
        editor.PreviewLanguage = "fi";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Hei {}", editor.LayoutProvider!()!.Text(label, "text"));

        // Typing text keeps it marked for translation.
        editor.Select([label]);
        var row = editor.PropertyGroups.SelectMany(g => g.Rows).First(r => r.Name == "text");
        Assert.True(row.IsTranslated);
        Assert.Equal("Hello {}", row.Text);
        row.Commit("Welcome");
        Assert.Equal(new PropValue.Binding("qsTr(\"Welcome\")"), editor.Document.BaseValue(label, "text"));
        Assert.Contains(editor.TranslationRows, r => r.Key == "Welcome");
        editor.UndoCommand.Execute(null);

        editor.TestTranslationsCommand.Execute(null);
        Assert.Equal(TranslationResult.Success, editor.TranslationRows.Single(r => r.Key == "Hello {}").Result);
        Assert.Equal(TranslationResult.Missing, editor.TranslationRows.Single(r => r.Key == "Press me").Result);
        Assert.Contains("1 missing", editor.TranslationTestSummary);
        Assert.True(File.Exists(Path.Combine(root, "i18n", "test-report.json")));

        editor.GenerateTsCommand.Execute(null);
        editor.GenerateQmCommand.Execute(null);
        Assert.Contains("<translation>Hei {}</translation>", File.ReadAllText(Path.Combine(root, "i18n", "Demo_fi.ts")));
        Assert.True(File.Exists(Path.Combine(root, "i18n", "Demo_de.qm")));

        var export = Path.Combine(_dir, "export.json");
        editor.ExportTranslations(export);
        File.WriteAllText(export, File.ReadAllText(export).Replace("Hallo {}", "Servus {}"));
        editor.ImportTranslations(export);
        Assert.Equal("Servus {}", editor.TranslationSet.Get("Hello {}", "de"));

        var dock = window.GetVisualDescendants().OfType<Dock.Avalonia.Controls.DockControl>().First();
        var view = Find(dock.Layout!, "Translations")!;
        ((Dock.Model.Core.IDock)view.Owner!).ActiveDockable = view;
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-translations.png"));
#pragma warning restore CS0618
        window.Close();
    }
}
