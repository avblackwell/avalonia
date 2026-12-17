using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Tests;

public sealed class ComponentExtractionTests
{
    private const string Screen = """
        import QtQuick

        Rectangle {
            id: root
            width: 400
            height: 300

            Rectangle {
                id: card
                x: 20
                y: 30
                width: 120
                height: 80
                color: "#3366cc"

                Text {
                    id: label
                    text: "Hello"
                    color: card.color
                }
            }

            Text {
                id: footer
                y: 260
                text: "Footer"
            }

            states: [
                State {
                    name: "moved"
                    PropertyChanges { target: card; x: 200 }
                }
            ]
        }
        """;

    private static SceneDocument Load(string text, TypeRegistry? types = null) =>
        QmlReader.Load(text, types ?? TypeRegistry.Builtin.Clone());

    [Fact]
    public void MovingAnItemLeavesAnInstanceWithItsNamePlacementAndStateChanges()
    {
        var doc = Load(Screen);
        var card = doc.FindByName("card")!;
        Assert.Equal("Card", Components.SuggestName(card, doc.Types));

        var extraction = Components.Extract(doc, card.Id, "Card");
        // The file holds the item without its placement, and its inner code still works.
        Assert.DoesNotContain("x: 20", extraction.Text);
        Assert.Contains("width: 120", extraction.Text);
        Assert.Contains("color: card.color", extraction.Text);
        Assert.Equal("Card", extraction.Info.Name);

        doc.Types.RegisterComponent(extraction.Info, extraction.Text);
        var inverses = doc.ApplyAll(extraction.Ops);
        var instance = doc.FindByName("card")!;
        Assert.Equal(extraction.Instance, instance.Id);
        Assert.Equal("Card", instance.TypeName);
        Assert.Equal(new PropValue.Number(20), instance.Props["x"]);
        Assert.Empty(instance.Children);
        Assert.Null(doc.FindByName("label"));
        Assert.Contains(doc.States.Single().Overrides, o => o.Key.Item == instance.Id && o.Key.Prop == "x");
        Assert.Equal(0, doc[doc.RootId].Children.IndexOf(instance.Id));
        var written = QmlWriter.Write(doc);
        Assert.Contains("Card {", written);

        // Undo puts the item and its children back.
        foreach (var inverse in inverses)
            doc.Apply(inverse);
        Assert.Equal("Rectangle", doc.FindByName("card")!.TypeName);
        Assert.NotNull(doc.FindByName("label"));
    }

    [Fact]
    public void ItemsThatWouldStopWorkingAreRefused()
    {
        var doc = Load(Screen);
        string Refusal(string name, string component = "Thing") =>
            Assert.Throws<InvalidOperationException>(() => Components.Extract(doc, doc.FindByName(name)!.Id, component)).Message;
        Assert.Contains("root", Refusal("root"));
        Assert.Contains("component name", Refusal("footer", "lower"));
        Assert.Contains("already a type", Refusal("footer", "Rectangle"));

        // Outside code naming something inside.
        var outside = Load(Screen.Replace("text: \"Footer\"", "text: label.text"));
        Assert.Contains("refers to label", Assert.Throws<InvalidOperationException>(() => Components.Extract(outside, outside.FindByName("card")!.Id, "Card")).Message);
        // Inside code naming something outside.
        var inside = Load(Screen.Replace("color: card.color", "color: footer.color"));
        Assert.Contains("uses footer", Assert.Throws<InvalidOperationException>(() => Components.Extract(inside, inside.FindByName("card")!.Id, "Card")).Message);
        // A state that changes something inside.
        var state = Load(Screen.Replace("target: card; x: 200", "target: label; text: \"Moved\""));
        Assert.Contains("State moved", Assert.Throws<InvalidOperationException>(() => Components.Extract(state, state.FindByName("card")!.Id, "Card")).Message);
    }

    [Fact]
    public void ExtractingAnInstancePutsTheComponentBackAndRenamesClashes()
    {
        var types = TypeRegistry.Builtin.Clone();
        const string badge = """
            import QtQuick

            Rectangle {
                width: 60
                height: 20
                color: "red"

                Text {
                    id: footer
                    text: "Badge"
                    width: footer.implicitWidth
                }
            }
            """;
        types.RegisterComponent(Components.ComponentType("Badge", Load(badge, types)), badge, "/tmp/Badge.qml");
        var doc = Load(Screen.Replace("Text {\n        id: footer", "Badge {\n        id: tag\n        x: 5\n        color: \"blue\"\n    }\n\n    Text {\n        id: footer"), types);
        var tag = doc.FindByName("tag")!;
        Assert.Equal("Badge", tag.TypeName);
        var blue = tag.Props["color"];

        var (ops, root) = Components.Inline(doc, tag.Id);
        var inverses = doc.ApplyAll(ops);
        var inlined = doc[root];
        Assert.Equal("tag", inlined.Name);
        Assert.Equal("Rectangle", inlined.TypeName);
        // The instance's values win over the component's own.
        Assert.Equal(new PropValue.Number(5), inlined.Props["x"]);
        Assert.Equal(new PropValue.Number(60), inlined.Props["width"]);
        Assert.Equal(blue, inlined.Props["color"]);
        // The inner footer clashes with the file's footer, so it and its code are renamed.
        var inner = doc[inlined.Children.Single()];
        Assert.Equal("footer1", inner.Name);
        Assert.Equal("footer1.implicitWidth", Assert.IsType<PropValue.Binding>(inner.Props["width"]).Source);
        Assert.Equal("Footer", ((PropValue.String)doc.FindByName("footer")!.Props["text"]).Value);
        Assert.Contains("id: tag", QmlWriter.Write(doc));

        foreach (var inverse in inverses)
            doc.Apply(inverse);
        Assert.Equal("Badge", doc.FindByName("tag")!.TypeName);
        Assert.Null(doc.FindByName("footer1"));
    }
}
