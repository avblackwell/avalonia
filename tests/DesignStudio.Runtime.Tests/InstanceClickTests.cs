using DesignStudio.Runtime;
using DesignStudio.Scene;
using DesignStudio.Scene.Projects;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public sealed class InstanceClickTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ds-instances-{Guid.NewGuid():N}");

    public InstanceClickTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private SceneDocument Load(string source)
    {
        Templates.CreateProject(new ProjectSpec("Demo", _dir, 800, 600, ProjectPreset.Empty));
        var content = Path.Combine(_dir, "Demo", "content");
        File.WriteAllText(Path.Combine(content, "PushButton.qml"), """
            import QtQuick

            Rectangle {
                id: root
                width: 100
                height: 40
                signal clicked()
                signal picked(string label, int count)
                Rectangle {
                    id: left
                    width: 50
                    height: 40
                    MouseArea {
                        anchors.fill: parent
                        onClicked: root.clicked()
                    }
                }
                MouseArea {
                    x: 50
                    width: 50
                    height: 40
                    onClicked: { console.log("inside"); picked("right", 2) }
                }
            }
            """);
        var file = Path.Combine(content, "Main.qml");
        File.WriteAllText(file, source);
        return QmlReader.Load(source, Modules.FileTypes(file, TypeRegistry.Builtin));
    }

    [Fact]
    public void ClicksReachTheItemsInsideAnInstanceAndItsSignalsReachItsHandlers()
    {
        var doc = Load("""
            import QtQuick

            Rectangle {
                id: page
                width: 400
                height: 300
                property int presses: 0
                property string last: ""
                PushButton {
                    id: button
                    x: 20
                    y: 20
                    onClicked: page.presses = page.presses + 1
                    onPicked: page.last = label + count
                }
            }
            """);
        var session = new PlaySession(doc);
        var page = doc.RootId;

        Assert.True(session.Click(40, 40));
        Assert.Equal(1.0, session.Layout.Get(page, "presses"));
        session.Click(40, 40);
        Assert.Equal(2.0, session.Layout.Get(page, "presses"));

        // The right half's handler runs in the component and emits a signal with arguments.
        Assert.True(session.Click(100, 40));
        Assert.Equal("right2", session.Layout.Get(page, "last"));
        Assert.Equal(2.0, session.Layout.Get(page, "presses"));
        Assert.Contains(session.Runtime.Output, m => m.Text == "inside");
        Assert.DoesNotContain(session.Runtime.Output, m => m.Level == "error");

        // Outside the instance nothing happens.
        Assert.False(session.Click(300, 200));
    }

    [Fact]
    public void SignalsInTheRunningFileRunTheirHandlersAndConnections()
    {
        var doc = QmlReader.Load("""
            import QtQuick

            Rectangle {
                id: page
                width: 200
                height: 200
                property int total: 0
                property int heard: 0
                signal added(int amount)
                onAdded: total = total + amount
                Connections {
                    target: page
                    function onAdded(amount) { page.heard = amount }
                }
                MouseArea {
                    anchors.fill: parent
                    onClicked: page.added(5)
                }
            }
            """);
        var session = new PlaySession(doc);
        session.Click(10, 10);
        Assert.Equal(5.0, session.Layout.Get(doc.RootId, "total"));
        Assert.Equal(5.0, session.Layout.Get(doc.RootId, "heard"));
    }
}
