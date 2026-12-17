using System.Text.Json.Nodes;
using DesignStudio.Scene.Projects;

namespace DesignStudio.Scene.Tests;

public class TokenImportTests
{
    private static List<(string Name, TokenKind Kind, string Values)> Rows(TokenCollection c) =>
        c.Variables.Select(v => (v.Name, v.Kind, string.Join(" | ", v.Values))).ToList();

    [Fact]
    public void FigmaRestVariablesBecomeCollectionsModesAndAliases()
    {
        var json = JsonNode.Parse("""
            {
              "status": 200,
              "meta": {
                "variableCollections": {
                  "VariableCollectionId:1:1": {
                    "id": "VariableCollectionId:1:1", "name": "brand colors",
                    "modes": [{"modeId": "1:0", "name": "Light"}, {"modeId": "1:1", "name": "dark mode"}],
                    "defaultModeId": "1:1", "remote": false
                  },
                  "VariableCollectionId:2:1": {
                    "id": "VariableCollectionId:2:1", "name": "Library",
                    "modes": [{"modeId": "2:0", "name": "Mode 1"}], "remote": true
                  }
                },
                "variables": {
                  "VariableID:1:2": { "name": "Surface/Primary", "variableCollectionId": "VariableCollectionId:1:1", "resolvedType": "COLOR",
                    "valuesByMode": { "1:0": {"r": 1, "g": 1, "b": 1, "a": 1}, "1:1": {"r": 0.1, "g": 0.1, "b": 0.1, "a": 0.5} } },
                  "VariableID:1:3": { "name": "Text", "variableCollectionId": "VariableCollectionId:1:1", "resolvedType": "COLOR",
                    "valuesByMode": { "1:0": {"type": "VARIABLE_ALIAS", "id": "VariableID:1:2"}, "1:1": {"r": 1, "g": 0, "b": 0, "a": 1} } },
                  "VariableID:1:4": { "name": "radius", "variableCollectionId": "VariableCollectionId:1:1", "resolvedType": "FLOAT",
                    "valuesByMode": {"1:0": 8, "1:1": 4.5} },
                  "VariableID:1:5": { "name": "label", "variableCollectionId": "VariableCollectionId:1:1", "resolvedType": "STRING",
                    "valuesByMode": {"1:0": "Hello", "1:1": "Hi"} },
                  "VariableID:1:6": { "name": "2 columns?", "variableCollectionId": "VariableCollectionId:1:1", "resolvedType": "BOOLEAN",
                    "valuesByMode": {"1:0": true, "1:1": false} },
                  "VariableID:2:2": { "name": "remote", "variableCollectionId": "VariableCollectionId:2:1", "resolvedType": "FLOAT",
                    "valuesByMode": {"2:0": 1} }
                }
              }
            }
            """)!.AsObject();
        var collections = TokenImport.ReadFigmaVariables(json)!;
        // Remote collections are left out.
        var c = Assert.Single(collections);
        Assert.Equal("BrandColors", c.Name);
        Assert.Equal(["Light", "DarkMode"], c.Modes);
        Assert.Equal(1, c.Active);
        Assert.Equal(
            [
                ("surface_Primary", TokenKind.Color, "#ffffff | #801a1a1a"),
                ("text", TokenKind.Color, "BrandColors.colors.surface_Primary | #ff0000"),
                ("radius", TokenKind.Number, "8 | 4.5"),
                ("label", TokenKind.String, "Hello | Hi"),
                ("v2_columns", TokenKind.Flag, "true | false"),
            ],
            Rows(c));
        // The imported set resolves, following the alias in the active mode.
        var set = new DesignTokens();
        set.Merge(collections);
        set.Collections[0].Active = 0;
        var resolved = set.Resolve();
        Assert.Equal(resolved["BrandColors.colors.surface_Primary"], resolved["BrandColors.colors.text"]);
    }

    [Fact]
    public void DtcgModeFilesMergeIntoOneCollection()
    {
        var light = JsonNode.Parse("""
            {
              "color": {
                "$type": "color",
                "bg": {"$value": {"colorSpace": "srgb", "components": [1, 1, 1], "alpha": 1, "hex": "#FFFFFF"}},
                "fg": {"$value": "{color.bg}"}
              },
              "spacing": {"small": {"$type": "dimension", "$value": "8px"}},
              "font": {"$type": "fontFamily", "family": {"$value": ["Inter", "sans-serif"]}},
              "enabled": {"$type": "boolean", "$value": true}
            }
            """)!.AsObject();
        var dark = JsonNode.Parse("""
            {
              "$extensions": {"com.figma.modeName": "Night"},
              "color": {
                "$type": "color",
                "bg": {"$value": {"colorSpace": "srgb", "components": [0, 0, 0], "alpha": 0.5}},
                "fg": {"$value": "#eeeeee"}
              },
              "spacing": {"small": {"$type": "dimension", "$value": {"value": 6, "unit": "px"}}}
            }
            """)!.AsObject();
        var c = Assert.Single(TokenImport.ReadDtcgFiles([("Theme.Light.tokens.json", light), ("Theme.Dark.tokens.json", dark)]));
        Assert.Equal("Theme", c.Name);
        Assert.Equal(["Light", "Night"], c.Modes);
        Assert.Equal(
            [
                ("color_bg", "#ffffff | #80000000"),
                ("color_fg", "Theme.colors.color_bg | #eeeeee"),
                ("spacing_small", "8 | 6"),
                ("font_family", "Inter | "),
                ("enabled", "true | false"),
            ],
            c.Variables.Select(v => (v.Name, string.Join(" | ", v.Values))).ToList());
    }

    [Fact]
    public void ImportingAgainReplacesTheCollection()
    {
        var set = new DesignTokens();
        set.AddCollection();
        set.Merge(TokenImport.ReadFiles([("Brand.Light.tokens.json", """{"a": {"$type": "number", "$value": 1}}""")]));
        var again = TokenImport.ReadFiles([
            ("Brand.Light.tokens.json", """{"a": {"$type": "number", "$value": 2}}"""),
            ("Brand.Dark.tokens.json", """{"a": {"$type": "number", "$value": 3}}"""),
        ]);
        set.Collections[1].Active = 0;
        set.Merge(again);
        Assert.Equal(2, set.Collections.Count);
        Assert.Equal(["2", "3"], set.Collections[1].Variables[0].Values);
        Assert.Throws<InvalidDataException>(() => TokenImport.ReadFiles([("x.json", "{}")]));
        Assert.Throws<InvalidDataException>(() => TokenImport.ReadFiles([("x.json", "nope")]));
    }
}
