using DesignStudio.Runtime;
using DesignStudio.Scene;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public class ConnectionTests
{
    private const string Design = """
        import QtQuick
        import QtQuick.Controls

        Rectangle {
            id: root
            width: 400
            height: 300
            property int count: 0
            property string last: ""

            Button {
                id: button
                width: 100
                height: 40
                text: "Add"
            }

            MouseArea {
                id: area
                y: 100
                width: 100
                height: 100
            }

            Connections {
                target: button
                function onClicked() {
                    root.count = root.count + 1
                    root.last = "button"
                }
            }

            Connections {
                id: areaConnection
                target: area
                onClicked: root.last = "area at " + mouse.x
            }
        }

        """;

    [Fact]
    public void ConnectionsAreReadAndWrittenBack()
    {
        var doc = QmlReader.Load(Design);
        var connections = SignalConnections.Read(doc.Root);
        Assert.Equal(2, connections.Count);
        Assert.Equal("button", connections[0].Target);
        var handler = Assert.Single(connections[0].Handlers);
        Assert.Equal(("onClicked", "", "root.count = root.count + 1\nroot.last = \"button\""), (handler.Signal, handler.Params, handler.Body));
        Assert.Equal(connections[0].Text, SignalConnections.Write(connections[0]));
        Assert.Equal("areaConnection", connections[1].Name);
        Assert.Equal(doc.FindByName("area")!.Id, connections[1].TargetItem(doc, doc.RootId));
        Assert.Equal(Design, QmlWriter.Write(doc));
    }

    [Fact]
    public void SignalsRunTheirConnections()
    {
        var session = new PlaySession(QmlReader.Load(Design));
        var root = session.Document.RootId;
        session.Click(10, 10);
        session.Click(10, 10);
        Assert.Equal(2, session.Layout.Number(root, "count"));
        Assert.Equal("button", session.Layout.Text(root, "last"));
        session.Click(30, 150);
        Assert.Equal("area at 30", session.Layout.Text(root, "last"));
    }
}
