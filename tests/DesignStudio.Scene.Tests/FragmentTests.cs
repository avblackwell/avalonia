using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Tests;

public sealed class FragmentTests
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
                width: 100
                height: 60
                color: "red"

                Text {
                    id: label
                    text: "Hi"
                    anchors.centerIn: card
                }
            }

            Text {
                text: "plain"
            }
        }
        """;

    [Fact]
    public void CopiedItemsPasteWithFreshNamesAndReferences()
    {
        var doc = QmlReader.Load(Screen);
        var card = doc.FindByName("card")!.Id;
        var label = doc.FindByName("label")!.Id;
        // Selecting a child with its parent copies the parent once.
        Assert.Equal([card], Fragments.Copyable(doc, [label, card, doc.RootId]));
        var text = Fragments.ItemsQml(doc, [card]);
        Assert.StartsWith("import QtQuick\n\nRectangle {\n    id: card", text);

        var fragment = Fragments.Read(doc, text);
        var items = Assert.Single(fragment.Subtrees).Items;
        Assert.Equal(["card1", "label1"], items.Select(i => i.Name));
        // The reference inside follows the rename; property names do not change.
        Assert.Equal(new PropValue.Binding("card1"), items[1].Props["anchors.centerIn"]);
        Assert.All(items, i => Assert.False(doc.Contains(i.Id)));

        doc.ApplyAll(Fragments.InsertOps(doc, fragment, doc.RootId, 1));
        Assert.Equal(new PropValue.Number(20), doc.FindByName("card1")!.Props["x"]);
        Assert.Equal(doc.FindByName("card1")!.Id, doc[doc.RootId].Children[1]);
    }

    [Fact]
    public void SeveralItemsAndForeignQmlPaste()
    {
        var doc = QmlReader.Load(Screen);
        var plain = doc[doc.RootId].Children[1];
        var text = Fragments.ItemsQml(doc, [doc.FindByName("card")!.Id, plain]);
        Assert.Contains(Fragments.SeveralItems, text);
        var fragment = Fragments.Read(doc, text);
        Assert.Equal(2, fragment.Subtrees.Count);
        Assert.Equal("text1", fragment.Subtrees[1].Items[0].Name);
        doc.ApplyAll(Fragments.InsertOps(doc, fragment, doc.RootId, 2));
        Assert.Equal(5, doc[doc.RootId].Children.Count + doc.FindByName("card")!.Children.Count + 0);

        // QML from elsewhere brings the imports it needs.
        var layouts = Fragments.Read(doc, "import QtQuick\nimport QtQuick.Layouts\n\nRowLayout { spacing: 4 }\n");
        Assert.Equal(["import QtQuick.Layouts"], layouts.Imports);
        doc.ApplyAll(Fragments.InsertOps(doc, layouts, doc.RootId, 0));
        Assert.Contains("import QtQuick.Layouts", doc.Header);
        Assert.Throws<QmlSyntaxException>(() => Fragments.Read(doc, "not qml {"));
    }
}
