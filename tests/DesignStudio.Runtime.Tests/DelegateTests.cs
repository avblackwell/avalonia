using DesignStudio.Runtime;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public class DelegateTests
{
    [Fact]
    public void ClickingADelegateRunsItsHandlerWithTheRowAndTheViewsIds()
    {
        var doc = QmlReader.Load("""
            Item {
                id: root
                width: 300; height: 300
                property string picked: ""
                ListView {
                    id: list
                    width: 200; height: 300
                    model: ListModel {
                        ListElement { name: "Apple" }
                        ListElement { name: "Pear" }
                        ListElement { name: "Plum" }
                    }
                    delegate: Rectangle {
                        width: 200; height: 40
                        color: list.currentIndex === index ? "#336699" : "#ffffff"
                        MouseArea {
                            anchors.fill: parent
                            onClicked: { list.currentIndex = index; root.picked = name }
                        }
                    }
                }
            }
            """);
        var session = new PlaySession(doc);
        var list = doc.FindByName("list")!.Id;
        Assert.True(session.Click(20, 50));
        Assert.Empty(session.Runtime.Output);
        Assert.Equal(1.0, session.Layout.Number(list, "currentIndex"));
        Assert.Equal("Pear", session.Layout.Text(doc.RootId, "picked"));
        // The delegate's binding reads the view's id.
        var cells = session.Layout.ViewCells(list);
        Assert.Equal(Scene.Rgba.Rgb(0x336699), cells[1].Delegate.Color(cells[1].Delegate.Document.RootId, "color"));
        Assert.Equal(Scene.Rgba.Rgb(0xffffff), cells[0].Delegate.Color(cells[0].Delegate.Document.RootId, "color"));
        // Below the rows nothing takes the press.
        Assert.False(session.Click(20, 200));
    }

    [Fact]
    public void AScrolledListClicksTheRowUnderThePointer()
    {
        var doc = QmlReader.Load("""
            Item {
                id: root
                width: 300; height: 100
                property int picked: -1
                ListView {
                    id: list
                    width: 200; height: 100; clip: true
                    model: 10
                    delegate: Rectangle {
                        width: 200; height: 50
                        MouseArea { anchors.fill: parent; onClicked: root.picked = index }
                    }
                }
            }
            """);
        var session = new PlaySession(doc);
        session.Wheel(20, 20, 0, -240);
        session.Click(20, 10);
        Assert.Equal(2.0, session.Layout.Number(doc.RootId, "picked"));
    }
}
