using DesignStudio.Runtime;
using DesignStudio.Scene;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public class TimelinePlayTests
{
    private const string DesignStudio = """
        import QtQuick
        import QtQuick.Timeline 1.0

        Rectangle {
            id: root
            width: 400
            height: 300

            Rectangle {
                id: box
                x: 10
                width: 100
                height: 100
                color: "#41cd52"
            }

            Timeline {
                id: timeline
                animations: [
                    TimelineAnimation {
                        id: intro
                        running: true
                        loops: 1
                        duration: 1000
                        to: 1000
                        from: 0
                        onFinished: root.state = "done"
                    }
                ]
                startFrame: 0
                endFrame: 1000
                enabled: true

                KeyframeGroup {
                    target: box
                    property: "x"
                    Keyframe {
                        value: 10
                        frame: 0
                    }
                    Keyframe {
                        easing.bezierCurve: [0.25, 0.1, 0.25, 1, 1, 1]
                        value: 250
                        frame: 500
                    }
                }

                KeyframeGroup {
                    target: box
                    property: "color"
                    Keyframe {
                        value: "#000000"
                        frame: 0
                    }
                    Keyframe {
                        easing.type: Easing.InOutQuad
                        value: "#ffffff"
                        frame: 1000
                    }
                }
            }
            states: [
                State {
                    name: "done"
                    PropertyChanges {
                        target: timeline
                        enabled: true
                        currentFrame: 1000
                    }
                }
            ]
        }

        """;

    [Fact]
    public void ARunningAnimationPlaysTheTimelineThenSwitchesState()
    {
        var doc = QmlReader.Load(DesignStudio);
        var session = new PlaySession(doc);
        var box = doc.FindByName("box")!.Id;
        Assert.True(session.NeedsClock);
        Assert.Equal(10, session.Layout.Geometry(box).X);
        session.Advance(500);
        Assert.Equal(500, session.CurrentFrame);
        Assert.Equal(250, session.Layout.Geometry(box).X);
        session.Advance(600);
        // Finished: the root goes to "done", which holds frame 1000.
        Assert.Equal("done", doc.GetState(session.CurrentState!.Value)!.Name);
        Assert.Equal(1000, session.CurrentFrame);
        Assert.Equal(Rgba.Rgb(0xffffff), session.Layout.Color(box, "color"));
        Assert.False(session.NeedsClock);
    }

    [Fact]
    public void CodeAndBindingsMoveTheFrame()
    {
        var doc = QmlReader.Load("""
            import QtQuick
            import QtQuick.Timeline 1.0

            Rectangle {
                id: root
                width: 400; height: 300
                property real progress: 0
                Rectangle { id: bar; width: 10; height: 10 }
                MouseArea { width: 50; height: 50; onClicked: root.progress = 100 }
                MouseArea { x: 60; width: 50; height: 50; onClicked: grow.start() }
                Timeline {
                    id: timeline
                    animations: [
                        TimelineAnimation { id: grow; running: false; loops: 1; duration: 200; to: 100; from: 0 }
                    ]
                    startFrame: 0
                    endFrame: 100
                    enabled: true
                    currentFrame: root.progress
                    KeyframeGroup {
                        target: bar
                        property: "width"
                        Keyframe { value: 10; frame: 0 }
                        Keyframe { value: 210; frame: 100 }
                    }
                }
            }
            """);
        var session = new PlaySession(doc);
        var bar = doc.FindByName("bar")!.Id;
        Assert.Equal(10, session.Layout.Geometry(bar).Width);
        session.Click(10, 10);
        Assert.Equal(210, session.Layout.Geometry(bar).Width);

        session.Execute(doc.RootId, "timeline.currentFrame = 25");
        Assert.Equal(60, session.Layout.Geometry(bar).Width);

        session.Click(70, 10);
        Assert.True(session.NeedsClock);
        session.Advance(100);
        Assert.Equal(110, session.Layout.Geometry(bar).Width);
        session.Execute(doc.RootId, "console.log(grow.running, timeline.currentFrame)");
        Assert.Equal("true 50", session.Runtime.Output[^1].Text);
    }
}
