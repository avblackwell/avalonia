using DesignStudio.Runtime;
using DesignStudio.Scene;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public class AnimationTests
{
    [Fact]
    public void AnimationsAreLaidOutInTime()
    {
        var doc = QmlReader.Load("""
            Item {
                Rectangle {
                    id: box
                    SequentialAnimation on x {
                        loops: Animation.Infinite
                        NumberAnimation { to: 100; duration: 500; easing.type: Easing.InOutQuad }
                        PauseAnimation { duration: 100 }
                        NumberAnimation { to: 0; duration: 500 }
                    }
                    SequentialAnimation {
                        id: pulse
                        ParallelAnimation {
                            NumberAnimation { target: box; properties: "width,height"; to: 80; duration: 200 }
                            ColorAnimation { target: box; property: "color"; to: "red"; duration: 300 }
                        }
                        ScriptAction { script: console.log("done") }
                    }
                }
            }
            """);
        var all = Animations.All(doc);
        Assert.Equal(2, all.Count);
        var onX = all[0];
        Assert.Null(onX.Name);
        Assert.Equal(-1, onX.Loops);
        Assert.Equal("true", onX.Running);
        Assert.Equal(1100, onX.Length);
        Assert.Equal(new AnimationStep(null, "x", null, "100", 0, 500, "InOutQuad"), onX.Steps[0]);
        Assert.Equal(600, onX.Steps[1].Start);
        var pulse = all[1];
        Assert.Equal("pulse", pulse.Name);
        Assert.Null(pulse.Running);
        Assert.Equal(["width", "height", "color"], pulse.Steps.Where(s => s.Script is null).Select(s => s.Property));
        Assert.Equal(300, pulse.Steps.Single(s => s.Script is not null).Start);
    }

    [Fact]
    public void AnAnimationOnAPropertyLoopsByItself()
    {
        var doc = QmlReader.Load("""
            Item {
                width: 400; height: 200
                Rectangle {
                    id: box
                    width: 20; height: 20
                    NumberAnimation on x { from: 0; to: 100; duration: 1000; loops: Animation.Infinite }
                }
            }
            """);
        var session = new PlaySession(doc);
        var box = doc.FindByName("box")!.Id;
        Assert.True(session.NeedsClock);
        session.Advance(250);
        Assert.Equal(25.0, session.Layout.Number(box, "x"), 3);
        session.Advance(1000);
        Assert.Equal(25.0, session.Layout.Number(box, "x"), 3);
        Assert.True(session.NeedsClock);
    }

    [Fact]
    public void CodeStartsAnAnimationThatRunsItsStepsInTurn()
    {
        var doc = QmlReader.Load("""
            Item {
                id: root
                width: 400; height: 200
                property int finished: 0
                Rectangle {
                    id: box
                    width: 20; height: 20; color: "#000000"
                    SequentialAnimation {
                        id: grow
                        NumberAnimation { target: box; property: "width"; to: 120; duration: 100 }
                        ColorAnimation { target: box; property: "color"; to: "#ffffff"; duration: 100 }
                        ScriptAction { script: console.log("grown") }
                        onFinished: root.finished += 1
                    }
                }
                MouseArea { x: 200; width: 200; height: 200; onClicked: grow.start() }
            }
            """);
        var session = new PlaySession(doc);
        var box = doc.FindByName("box")!.Id;
        Assert.False(session.NeedsClock);
        session.Click(300, 100);
        Assert.True(session.NeedsClock);
        session.Advance(50);
        Assert.Equal(70.0, session.Layout.Number(box, "width"), 3);
        session.Advance(100);
        Assert.Equal(120.0, session.Layout.Number(box, "width"), 3);
        Assert.InRange(session.Layout.Color(box, "color")!.Value.R, 0.45f, 0.55f);
        session.Advance(100);
        Assert.Equal(Rgba.Rgb(0xffffff), session.Layout.Color(box, "color"));
        Assert.Contains(session.Runtime.Output, m => m.Text == "grown");
        Assert.Equal(1.0, session.Layout.Number(doc.RootId, "finished"));
        Assert.False(session.NeedsClock);
    }

    [Fact]
    public void ARunningBindingStartsAndStopsTheAnimation()
    {
        var doc = QmlReader.Load("""
            Item {
                width: 400; height: 200
                property bool go: false
                Rectangle {
                    id: box
                    width: 20; height: 20
                    RotationAnimation on rotation { from: 0; to: 360; duration: 1000; loops: Animation.Infinite; running: parent.go }
                }
                MouseArea { anchors.fill: parent; onClicked: parent.go = !parent.go }
            }
            """);
        var session = new PlaySession(doc);
        var box = doc.FindByName("box")!.Id;
        Assert.False(session.NeedsClock);
        session.Click(300, 100);
        Assert.True(session.NeedsClock);
        session.Advance(500);
        Assert.Equal(180.0, session.Layout.Number(box, "rotation"), 3);
        session.Click(300, 100);
        Assert.False(session.NeedsClock);
        Assert.Equal(180.0, session.Layout.Number(box, "rotation"), 3);
    }

    [Fact]
    public void AnimationsWithLoopsStopAfterThem()
    {
        var doc = QmlReader.Load("""
            Item {
                width: 400; height: 200
                Rectangle {
                    id: box
                    width: 20; height: 20
                    NumberAnimation on opacity { from: 1; to: 0; duration: 100; loops: 3 }
                }
            }
            """);
        var session = new PlaySession(doc);
        var box = doc.FindByName("box")!.Id;
        session.Advance(250);
        Assert.Equal(0.5, session.Layout.Number(box, "opacity"), 3);
        session.Advance(100);
        Assert.Equal(0.0, session.Layout.Number(box, "opacity"), 3);
        Assert.False(session.NeedsClock);
    }
}
