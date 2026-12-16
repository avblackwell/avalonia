using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Tests;

public class TimelineTests
{
    /// <summary>A file as Qt Design Studio writes a timeline bound to states.</summary>
    public const string DesignStudio = """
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
    public void ReadsDesignStudioTimelines()
    {
        var doc = QmlReader.Load(DesignStudio);
        var timeline = Assert.Single(Timelines.All(doc));
        Assert.Equal("timeline", timeline.Name);
        Assert.Equal((0.0, 1000.0), (timeline.StartFrame, timeline.EndFrame));
        var intro = Assert.Single(timeline.Animations);
        Assert.True(intro.Running);
        Assert.Equal("done", intro.FinishedState);
        var x = timeline.Group("box", "x")!;
        Assert.Equal(2, x.Keyframes.Count);
        Assert.Equal([0.25, 0.1, 0.25, 1, 1, 1], x.Keyframes[1].Bezier);
        Assert.Equal(new PropValue.Number(10), timeline.ValueAt("box", "x", 0));
        var mid = ((PropValue.Number)timeline.ValueAt("box", "x", 250)!).Value;
        Assert.InRange(mid, 130, 250);
        Assert.Equal(new PropValue.Color(Rgba.Rgb(0xffffff)), timeline.ValueAt("box", "color", 1000));
        // The state that holds a frame is read too.
        Assert.NotNull(doc.FindState("done"));
        Assert.Equal(DesignStudio, QmlWriter.Write(doc));
    }

    [Fact]
    public void TheLayoutShowsATimelineAtAFrame()
    {
        var doc = QmlReader.Load(DesignStudio);
        var timeline = Timelines.All(doc)[0];
        var box = doc.FindByName("box")!.Id;
        Assert.Equal(10, new SceneLayout(doc).Geometry(box).X);
        var layout = new SceneLayout(doc) { TimelineFrame = (timeline, 1000) };
        Assert.Equal(250, layout.Geometry(box).X);
        Assert.Equal(Rgba.Rgb(0xffffff), layout.Color(box, "color"));
    }

    [Fact]
    public void KeyframesStaySortedAndEditsWriteBack()
    {
        var doc = QmlReader.Load(DesignStudio);
        var kept = Timelines.Read(doc)[0];
        var edited = kept.Timeline
            .WithKeyframe("box", "x", 750, new PropValue.Number(300))
            .WithKeyframe("box", "opacity", 0, new PropValue.Number(0.5))
            .WithoutKeyframe("box", "color", 0)
            .WithEasing("box", "x", 750, "OutBack");
        Assert.Equal([0.0, 500, 750], edited.Group("box", "x")!.Keyframes.Select(k => k.Frame));
        var text = Timelines.Write(doc, edited);
        var reread = Timelines.Parse(doc, text)!;
        Assert.Equal(edited.Groups.Count, reread.Groups.Count);
        Assert.Equal("OutBack", reread.Group("box", "x")!.Keyframes[2].Easing);
        Assert.Equal(new PropValue.Number(300), reread.ValueAt("box", "x", 900));
        Assert.Single(reread.Group("box", "color")!.Keyframes);
        Assert.Equal("done", reread.Animations[0].FinishedState);
        // Unchanged, it writes what Qt Design Studio wrote.
        var original = kept.Text;
        Assert.Equal(Timelines.Parse(doc, original), Timelines.Parse(doc, Timelines.Write(doc, kept.Timeline)), new TimelineComparer());
    }

    [Fact]
    public void AnimationFrames()
    {
        var a = new TimelineAnimation("a", 0, 1000, Duration: 2000);
        Assert.Equal((500.0, false), a.FrameAt(1000));
        Assert.Equal((1000.0, true), a.FrameAt(5000));
        a = a with { PingPong = true };
        Assert.Equal((500.0, false), a.FrameAt(3000));
        Assert.Equal((0.0, true), a.FrameAt(4000));
        a = a with { Loops = -1 };
        Assert.Equal((500.0, false), a.FrameAt(41000));
    }

    [Fact]
    public void TheImportIsAddedOnce()
    {
        var header = "import QtQuick\nimport QtQuick.Controls\n\n";
        var with = Timelines.WithImport(header);
        Assert.Equal("import QtQuick\nimport QtQuick.Controls\nimport QtQuick.Timeline 1.0\n\n", with);
        Assert.Equal(with, Timelines.WithImport(with));
    }

    private sealed class TimelineComparer : IEqualityComparer<Timeline?>
    {
        public bool Equals(Timeline? a, Timeline? b) =>
            a is not null && b is not null && a.Name == b.Name && a.StartFrame == b.StartFrame && a.EndFrame == b.EndFrame
            && a.Animations.SequenceEqual(b.Animations)
            && a.Groups.Count == b.Groups.Count
            && a.Groups.Zip(b.Groups).All(p => p.First.Target == p.Second.Target && p.First.Property == p.Second.Property
                && p.First.Keyframes.Count == p.Second.Keyframes.Count
                && p.First.Keyframes.Zip(p.Second.Keyframes).All(k => k.First.Frame == k.Second.Frame && k.First.Value == k.Second.Value
                    && k.First.Easing == k.Second.Easing && (k.First.Bezier ?? []).SequenceEqual(k.Second.Bezier ?? [])));

        public int GetHashCode(Timeline? t) => t?.Name.GetHashCode(StringComparison.Ordinal) ?? 0;
    }
}
