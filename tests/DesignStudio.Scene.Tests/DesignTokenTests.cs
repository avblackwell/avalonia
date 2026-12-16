using DesignStudio.Scene.Projects;

namespace DesignStudio.Scene.Tests;

public sealed class DesignTokenTests
{
    private static DesignTokens Sample()
    {
        var set = new DesignTokens();
        var brand = set.Collections[set.AddCollection()];
        brand.Name = "Brand";
        brand.Modes = ["Light"];
        var primary = brand.Variables[brand.AddVariable(TokenKind.Color)];
        primary.Name = "primary";
        primary.Values = ["#ff0000"];
        brand.AddMode();
        brand.Modes[1] = "Dark";
        primary.Values[1] = "#880000";
        var background = brand.Variables[brand.AddVariable(TokenKind.Color)];
        background.Name = "background";
        background.Values = ["Brand.colors.primary", "black"];
        var size = brand.Variables[brand.AddVariable(TokenKind.Number)];
        size.Name = "size";
        size.Values = ["12", "14"];
        return set;
    }

    [Fact]
    public void ValuesFollowTheActiveModeAndReferences()
    {
        var set = Sample();
        var values = set.Resolve();
        Assert.Equal(new PropValue.Color(Rgba.Rgb(0xff0000)), values["Brand.colors.primary"]);
        Assert.Equal(new PropValue.Color(Rgba.Rgb(0xff0000)), values["Brand.colors.background"]);
        Assert.Equal(new PropValue.Number(12), values["Brand.numbers.size"]);
        set.Collections[0].Active = 1;
        values = set.Resolve();
        Assert.Equal(new PropValue.Color(Rgba.Rgb(0x000000)), values["Brand.colors.background"]);
        Assert.Equal(new PropValue.Number(14), values["Brand.numbers.size"]);

        // A cycle leaves both out instead of looping.
        var vars = set.Collections[0].Variables;
        vars[0].Values[1] = "Brand.colors.background";
        vars[1].Values[1] = "Brand.colors.primary";
        Assert.False(set.Resolve().ContainsKey("Brand.colors.primary"));
        Assert.NotNull(set.CheckValue(TokenKind.Number, "Brand.colors.primary"));
        Assert.Null(set.CheckValue(TokenKind.Color, "Brand.colors.primary"));
        Assert.NotNull(set.CheckValue(TokenKind.Flag, "maybe"));
    }

    [Fact]
    public void GeneratedQmlSwitchesOnTheTheme()
    {
        var files = Sample().QmlFiles();
        Assert.Equal("module Generated.DesignSystem\nsingleton Brand 1.0 Brand.qml\n", files[0].Text);
        var brand = files[1].Text;
        Assert.Contains("property string currentTheme: \"Light\"\n", brand);
        Assert.Contains("readonly property color primary: collection.currentTheme === \"Light\" ? \"#ff0000\" : \"#880000\"\n", brand);
        Assert.Contains("readonly property color background: collection.currentTheme === \"Light\" ? Brand.colors.primary : \"#000000\"\n", brand);
        Assert.Contains("readonly property QtObject numbers: QtObject {\n        readonly property real size:", brand);
        // The generated file is QML the editor reads.
        Assert.Equal("QtObject", Qml.QmlParser.Parse(brand).Root.TypeName);
    }

    [Fact]
    public void ModesAndFilesRoundTrip()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"ds-tokens-{Guid.NewGuid():N}");
        try
        {
            Assert.Empty(DesignTokens.Load(dir).Collections);
            var set = Sample();
            set.Save(dir);
            Assert.True(File.Exists(Path.Combine(dir, "Generated/DesignSystem/Brand.qml")));
            Assert.True(DesignTokens.Load(dir).SameAs(set));
            Assert.Contains("\"kind\": \"Color\"", File.ReadAllText(DesignTokens.FileIn(dir)));
            set.Collections[0].Name = "Theme";
            set.Save(dir);
            Assert.False(File.Exists(Path.Combine(dir, "Generated/DesignSystem/Brand.qml")));
            Assert.True(File.Exists(Path.Combine(dir, "Generated/DesignSystem/Theme.qml")));

            var c = set.Collections[0];
            c.Active = 1;
            c.RemoveMode(0);
            Assert.Equal(["Dark"], c.Modes);
            Assert.Equal(0, c.Active);
            Assert.Equal(["#880000"], c.Variables[0].Values);
            c.RemoveMode(0);
            Assert.Single(c.Modes);
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }
}
