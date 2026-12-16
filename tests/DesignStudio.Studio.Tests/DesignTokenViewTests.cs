using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DesignStudio.Scene;
using DesignStudio.Scene.Projects;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public sealed class DesignTokenViewTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ds-tokenview-{Guid.NewGuid():N}");

    public DesignTokenViewTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static Dock.Model.Core.IDockable? Find(Dock.Model.Core.IDockable dockable, string id) =>
        dockable.Id == id ? dockable
        : dockable is Dock.Model.Core.IDock dock ? dock.VisibleDockables?.Select(d => Find(d, id)).FirstOrDefault(d => d is not null) : null;

    [AvaloniaFact]
    public void TokensAreEditedSavedAndBoundToProperties()
    {
        var main = Templates.CreateProject(new ProjectSpec("Demo", _dir, 640, 480, ProjectPreset.Empty));
        var root = Path.Combine(_dir, "Demo");
        var editor = new EditorViewModel();
        editor.OpenPath(main);
        Assert.True(editor.HasTokenRoot);

        editor.AddTokenCollectionCommand.Execute(null);
        var brand = Assert.Single(editor.TokenCollections);
        brand.Name = "Brand";
        brand = editor.TokenCollections[0];
        brand.AddTokenCommand.Execute(TokenKind.Color);
        brand = editor.TokenCollections[0];
        brand.Variables[0].Name = "accent";
        brand.Variables[0].Values[0].Text = "#e91e63";
        brand.AddModeCommand.Execute(null);
        editor.TokenCollections[0].Variables[0].Values[1].Text = "#212121";
        // A value of the wrong kind is refused.
        editor.TokenCollections[0].Variables[0].Values[1].Text = "12px";
        Assert.Contains("not a color", editor.Status);
        Assert.Contains("accent: collection.currentTheme", File.ReadAllText(Path.Combine(root, "Generated/DesignSystem/Brand.qml")));
        Assert.Equal("#212121", DesignTokens.Load(root).Collections[0].Variables[0].Values[1]);

        // Bind the root's color to the token; the file imports the module and the canvas shows the value.
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        editor.Select([editor.Document.RootId]);
        var row = editor.PropertyGroups.SelectMany(g => g.Rows).First(r => r.Name == "color");
        Assert.Contains("Brand.colors.accent", row.Tokens);
        row.BindToCommand.Execute("Brand.colors.accent");
        Assert.Contains("import Generated.DesignSystem", editor.Document.Header);
        Assert.Equal(new PropValue.Binding("Brand.colors.accent"), editor.Document.BaseValue(editor.Document.RootId, "color"));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Rgba.Parse("#e91e63"), editor.LayoutProvider!()!.Color(editor.Document.RootId, "color"));

        // Changing the token's value redraws with it.
        editor.TokenCollections[0].Variables[0].Values[0].Text = "#3f51b5";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Rgba.Parse("#3f51b5"), editor.LayoutProvider!()!.Color(editor.Document.RootId, "color"));
        editor.TokenCollections[0].AddTokenCommand.Execute(TokenKind.Number);
        editor.TokenCollections[0].Variables[1].Name = "radius";
        editor.TokenCollections[0].Variables[1].Values[0].Text = "12";
        editor.TokenCollections[0].AddTokenCommand.Execute(TokenKind.Color);
        editor.TokenCollections[0].Variables[2].Name = "surface";
        editor.TokenCollections[0].Variables[2].Values[1].Text = "Brand.colors.accent";
        Assert.Equal(Rgba.Parse("#212121"), ((Avalonia.Media.SolidColorBrush)editor.TokenCollections[0].Variables[2].Values[1].Swatch).Color is var c
            ? new Rgba(c.R / 255f, c.G / 255f, c.B / 255f) : null);

        var dock = window.GetVisualDescendants().OfType<Dock.Avalonia.Controls.DockControl>().First();
        var view = Find(dock.Layout!, "DesignTokens")!;
        ((Dock.Model.Core.IDock)view.Owner!).ActiveDockable = view;
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-tokens.png"));
#pragma warning restore CS0618
        window.Close();
    }

    [AvaloniaFact]
    public void FigmaTokenFilesAreImported()
    {
        var main = Templates.CreateProject(new ProjectSpec("Demo", _dir, 640, 480, ProjectPreset.Empty));
        var root = Path.Combine(_dir, "Demo");
        var editor = new EditorViewModel();
        editor.OpenPath(main);
        var light = Path.Combine(_dir, "Theme.Light.tokens.json");
        var dark = Path.Combine(_dir, "Theme.Dark.tokens.json");
        File.WriteAllText(light, """{"color": {"$type": "color", "accent": {"$value": "#e91e63"}}, "radius": {"$type": "number", "$value": 8}}""");
        File.WriteAllText(dark, """{"color": {"$type": "color", "accent": {"$value": "#212121"}}, "radius": {"$type": "number", "$value": 4}}""");
        editor.ImportTokenFiles([light, dark]);
        Assert.Equal("Imported 2 tokens in Theme", editor.TokenImportMessage);
        var theme = Assert.Single(editor.TokenCollections);
        Assert.Equal("Theme", theme.Name);
        Assert.Equal(["Light", "Dark"], DesignTokens.Load(root).Collections[0].Modes);
        Assert.Contains("Theme.colors.color_accent", editor.Document.Types.Tokens.Keys);

        File.WriteAllText(light, "not json");
        editor.ImportTokenFiles([light]);
        Assert.StartsWith("Could not import: Theme.Light.tokens.json is not JSON", editor.TokenImportMessage);
    }
}
