using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Projects;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Tests;

public sealed class ProjectTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ds-project-{Guid.NewGuid():N}");

    public ProjectTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData(ProjectPreset.Empty)]
    [InlineData(ProjectPreset.Scroll)]
    [InlineData(ProjectPreset.Stack)]
    [InlineData(ProjectPreset.Swipe)]
    [InlineData(ProjectPreset.Launcher)]
    public void EveryPresetScreenLoadsAndIsWrittenBackAsItWas(ProjectPreset preset)
    {
        var (w, h) = preset.Size();
        var text = Templates.Screen(preset, w, h);
        var doc = QmlReader.Load(text);
        // Every object is an item the editor knows, so none is kept as text.
        Assert.All(doc.AllItems(), item => Assert.Empty(item.Preserved));
        Assert.Equal(text, QmlWriter.Write(doc));
    }

    [Fact]
    public void FileTemplatesLoadAndAreWrittenBackAsTheyWere()
    {
        foreach (var template in Enum.GetValues<FileTemplate>().Where(t => t.Opens()))
        {
            var text = template.Contents("Thing");
            Assert.Equal(text, QmlWriter.Write(QmlReader.Load(text)));
        }
    }

    [Fact]
    public void ProjectsAreWrittenWithTheirStructureAndNeverOverwritten()
    {
        var spec = new ProjectSpec("Demo", _dir, 800, 600, ProjectPreset.Empty);
        var main = Templates.CreateProject(spec);
        Assert.Equal(Path.Combine(_dir, "Demo", "content", "Screen01.ui.qml"), main);
        foreach (var file in new[] { "Demo.qmlproject", "content/App.qml", "imports/Demo/Constants.qml", "imports/Demo/qmldir", "qtquickcontrols2.conf" })
            Assert.True(File.Exists(Path.Combine(_dir, "Demo", file)), file);
        Assert.Contains("readonly property int width: 800", File.ReadAllText(Path.Combine(_dir, "Demo/imports/Demo/Constants.qml")));
        Assert.Equal(main, Templates.ProjectMainFile(Path.Combine(_dir, "Demo", "Demo.qmlproject")));
        Assert.Equal(Path.Combine(_dir, "Demo"), Components.ProjectRoot(Path.Combine(_dir, "Demo", "content")));
        Assert.Equal(Path.Combine(_dir, "Demo", "content"), Templates.NewFileFolder(main));
        Assert.Contains("already exists", Assert.Throws<InvalidOperationException>(() => Templates.CreateProject(spec)).Message);
        Assert.Throws<InvalidOperationException>(() => Templates.CreateProject(spec with { Name = "2fast" }));

        var content = Path.Combine(_dir, "Demo", "content");
        Assert.Equal(Path.Combine(content, "Screen02.ui.qml"), FileTemplates.CreateFile(FileTemplate.UiForm, "Screen02", content));
        Assert.Throws<InvalidOperationException>(() => FileTemplates.CreateFile(FileTemplate.UiForm, "Screen02", content));
        Assert.Throws<InvalidOperationException>(() => FileTemplates.CreateFile(FileTemplate.JavaScript, "my-lib", content));
        FileTemplates.CreateFile(FileTemplate.DataSingleton, "Data", content);
        Assert.Equal("singleton Data 1.0 Data.qml\n", File.ReadAllText(Path.Combine(content, "qmldir")));
    }

    [Fact]
    public void ComponentsInTheFolderAreTypesWithTheirFilesValues()
    {
        File.WriteAllText(Path.Combine(_dir, "Badge.qml"), """
            import QtQuick

            Rectangle {
                id: badge
                width: 80
                height: 30
                color: "orange"
                property string label: "New"
                property alias caption: text.text
                Text { id: text; text: badge.label }
            }
            """);
        File.WriteAllText(Path.Combine(_dir, "Card.qml"), """
            import QtQuick

            Rectangle {
                width: 200
                height: 100
                Badge { id: inner }
            }
            """);
        File.WriteAllText(Path.Combine(_dir, "main.qml"), "import QtQuick\n\nItem {\n}\n");
        File.WriteAllText(Path.Combine(_dir, "Broken.qml"), "Rectangle {");

        var types = Components.ProjectTypes(_dir, TypeRegistry.Builtin, skip: "Main");
        Assert.Null(TypeRegistry.Builtin.Get("Badge"));
        Assert.Null(types.Get("Broken"));
        Assert.Null(types.Get("main"));
        var badge = types.Get("Badge")!;
        Assert.Equal(Components.Group, badge.Category);
        Assert.Equal(new PropValue.Number(80), badge.Prop("width")!.Default);
        Assert.Equal(new PropValue.Color(Rgba.Parse("orange")!.Value), badge.Prop("color")!.Default);
        Assert.Equal(new PropValue.String("New"), badge.Prop("label")!.Default);
        Assert.Equal(PropKind.String, badge.Prop("caption")!.Kind);
        // Card uses Badge, so it is read after it and holds a Badge item.
        Assert.NotNull(types.Get("Card"));

        // An instance shows its file at its own size, with the values it sets.
        var doc = QmlReader.Load("""
            import QtQuick

            Item {
                width: 400
                height: 300
                Badge { id: one; x: 10; width: 120; caption: "Hot" }
            }
            """, types);
        var one = doc.FindByName("one")!;
        Assert.Empty(one.Preserved);
        var layout = new SceneLayout(doc);
        Assert.Equal(new Rect(10, 0, 120, 30), layout.Geometry(one.Id));
        var inner = layout.Instance(one.Id)!;
        Assert.Equal(120, inner.Geometry(inner.Document.RootId).Width);
        Assert.Equal("Hot", inner.Text(inner.Document.FindByName("text")!.Id, "text"));
        Assert.Null(layout.Instance(doc.RootId));
    }

    [Fact]
    public void AssetsAreFoundSizedAndImported()
    {
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 64, 0, 0, 0, 32, 8, 6, 0, 0, 0 };
        Directory.CreateDirectory(Path.Combine(_dir, "images"));
        Directory.CreateDirectory(Path.Combine(_dir, ".git"));
        File.WriteAllBytes(Path.Combine(_dir, "images", "logo.png"), png);
        File.WriteAllText(Path.Combine(_dir, ".git", "HEAD"), "");
        File.WriteAllText(Path.Combine(_dir, "main.qml"), "");
        File.WriteAllText(Path.Combine(_dir, "Font.ttf"), "");

        var assets = Assets.Scan(_dir, exclude: Path.Combine(_dir, "main.qml"));
        Assert.Equal(["Font.ttf", "images/logo.png"], assets.Select(a => a.Relative));
        Assert.Equal((64, 32), assets[1].Size);
        Assert.Equal(AssetKind.Font, assets[0].Kind);
        Assert.True(Assets.Matches(assets[1], "IMAGE logo"));
        Assert.False(Assets.Matches(assets[1], "font"));

        var outside = Path.Combine(Path.GetTempPath(), $"ds-asset-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(outside, png);
        try
        {
            var imported = Assets.Import(_dir, [outside, outside, Path.Combine(_dir, "images", "logo.png")]);
            Assert.Equal(3, imported.Count);
            Assert.StartsWith("images/ds-asset-", imported[0].Relative);
            Assert.EndsWith("-2.png", imported[1].Relative);
            Assert.Equal("images/logo.png", imported[2].Relative);
        }
        finally
        {
            File.Delete(outside);
        }
    }
}

public class ControlStyleTests
{
    [Fact]
    public void TheStyleIsReadAndWrittenInTheControlsSection()
    {
        Assert.Equal(ControlStyle.Material, ControlStyles.ReadStyle("[Controls]\nStyle=Material\n"));
        Assert.Null(ControlStyles.ReadStyle("[Other]\nStyle=Material\n"));
        Assert.Equal("[Controls]\nStyle=Fusion\n", ControlStyles.WriteStyle("[Controls]\nStyle=Basic\n", ControlStyle.Fusion));
        Assert.Equal("[Material]\nTheme=Dark\n\n[Controls]\nStyle=Imagine\n", ControlStyles.WriteStyle("[Material]\nTheme=Dark\n", ControlStyle.Imagine));
        Assert.Equal("[Controls]\nStyle=Universal\n[Material]\nTheme=Dark\n", ControlStyles.WriteStyle("[Controls]\n[Material]\nTheme=Dark\n", ControlStyle.Universal));
        Assert.Equal("[Controls]\nStyle=Basic\n", ControlStyles.WriteStyle("", ControlStyle.Basic));
    }
}

public class StudioShapeTests
{
    [Fact]
    public void RectanglesRoundBevelAndInset()
    {
        var square = new Corners([0, 0, 0, 0], [false, false, false, false]);
        Assert.Equal([new Vec2(1, 1), new Vec2(9, 1), new Vec2(9, 5), new Vec2(1, 5)], StudioShapes.RectPoints(10, 6, square, 1));
        var round = StudioShapes.RectPoints(20, 10, new Corners([4, 0, 0, 0], [false, false, false, false]), 0);
        Assert.True(round.Count > 8);
        Assert.DoesNotContain(new Vec2(0, 0), round);
        var bevel = StudioShapes.RectPoints(20, 10, new Corners([4, 0, 0, 0], [true, false, false, false]), 0);
        Assert.Equal(5, bevel.Count);
        Assert.Equal(0, bevel[0].X, 6);
        Assert.Equal(4, bevel[0].Y, 6);
    }

    [Fact]
    public void PiesArcsAndFlipables()
    {
        Assert.Equal(new Vec2(50, 50), StudioShapes.PiePoints(100, 100, 0, 90, 0)[0]);
        var arc = StudioShapes.ArcOutline(100, 100, 0, 180, 4, 10, outline: false, round: false);
        Assert.Empty(arc.Fill);
        var band = StudioShapes.ArcOutline(100, 100, 0, 180, 4, 10, outline: true, round: true);
        Assert.Single(band.Fill);
        Assert.True(StudioShapes.ShowsBack(180));
        Assert.False(StudioShapes.ShowsBack(-30));
        Assert.Equal([4.0, 2.0], StudioShapes.ParseDashPattern("[4, 2]")!);
        Assert.Null(StudioShapes.ParseDashPattern("[0, 0]"));
    }
}

public class DiagnosticTests
{
    [Fact]
    public void UndefinedNamesAndUnknownTypesAreListed()
    {
        var doc = QmlReader.Load("""
            import QtQuick

            Rectangle {
                id: root
                width: 200
                height: wdth * 2
                property real speed: 2
                Timer { id: ticker; interval: 100 }
                Canvas { id: drawing }
                Text {
                    id: label
                    text: root.speed + " " + ticker.interval + qsTr("x") + Math.max(1, 2) + { a: 1 }.a
                    width: (function (w) { var half = w / 2; return half })(parent.width) + missing
                    color: "#ff0000" === "x" ? "red" : "blue" // comment with bogus
                    onTextChanged: notAName()
                }
            }
            """);
        var issues = Diagnostics.Check(doc);
        Assert.Equal(
        [
            (Severity.Error, "root.height: wdth is not defined."),
            (Severity.Error, "label.width: missing is not defined."),
            (Severity.Warning, "Canvas in root is not a type the editor knows, so it is kept as code and the 2D view does not draw it."),
        ], issues.Select(i => (i.Severity, i.Message)));
    }

    [Theory]
    [InlineData("dashboard/dashboard.qml")]
    [InlineData("controls/gallery.qml")]
    [InlineData("controls/shapes.qml")]
    [InlineData("controls/views.qml")]
    public void TheExamplesHaveNoIssues(string example)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "examples", example);
        Assert.Empty(Diagnostics.Check(QmlReader.Load(File.ReadAllText(path))));
    }
}
