using DesignStudio.Runtime;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public class ListModelTests
{
    private const string Fruit = """
        Item {
            id: root
            width: 400; height: 400
            property string seen: ""
            ListModel {
                id: fruits
                ListElement { name: "Apple"; cost: 2 }
                ListElement { name: "Pear"; cost: 3 }
            }
            ListView {
                id: list
                width: 200; height: 400
                model: fruits
                delegate: Text { width: 200; height: 30; text: name + " " + cost }
            }
            Text { id: total; x: 250; text: fruits.count + " fruits" }
            MouseArea { id: add; x: 250; y: 100; width: 100; height: 50; onClicked: fruits.append({ name: "Kiwi", cost: 1 }) }
            MouseArea { id: drop; x: 250; y: 200; width: 100; height: 50; onClicked: fruits.remove(0) }
            MouseArea {
                id: edit
                x: 250; y: 300; width: 100; height: 50
                onClicked: {
                    fruits.setProperty(0, "cost", 9)
                    fruits.insert(0, [{ name: "Fig", cost: 4 }, { name: "Lime", cost: 5 }])
                    fruits.move(0, 2, 1)
                    root.seen = fruits.get(0).name + "," + fruits.count
                }
            }
        }
        """;

    private static List<string> Names(PlaySession session, Scene.ItemId list) =>
        session.Layout.ViewCells(list).Select(c => c.Delegate.Text(c.Delegate.Document.RootId, "text")).ToList();

    [Fact]
    public void CodeChangesAListModelAndItsViewFollows()
    {
        var doc = QmlReader.Load(Fruit);
        var session = new PlaySession(doc);
        var list = doc.FindByName("list")!.Id;
        Assert.Equal(["Apple 2", "Pear 3"], Names(session, list));
        Assert.Equal("2 fruits", session.Layout.Text(doc.FindByName("total")!.Id, "text"));
        session.Click(260, 110);
        Assert.Empty(session.Runtime.Output);
        Assert.Equal(["Apple 2", "Pear 3", "Kiwi 1"], Names(session, list));
        Assert.Equal("3 fruits", session.Layout.Text(doc.FindByName("total")!.Id, "text"));
        session.Click(260, 210);
        Assert.Equal(["Pear 3", "Kiwi 1"], Names(session, list));
        session.Click(260, 310);
        Assert.Empty(session.Runtime.Output);
        Assert.Equal(["Lime 5", "Pear 9", "Fig 4", "Kiwi 1"], Names(session, list));
        Assert.Equal("Lime,4", session.Layout.Text(doc.RootId, "seen"));
    }

    [Fact]
    public void ClearEmptiesTheView()
    {
        var doc = QmlReader.Load(Fruit.Replace("fruits.remove(0)", "fruits.clear()"));
        var session = new PlaySession(doc);
        session.Click(260, 210);
        Assert.Empty(session.Layout.ViewCells(doc.FindByName("list")!.Id));
        Assert.Equal("0 fruits", session.Layout.Text(doc.FindByName("total")!.Id, "text"));
    }
}
