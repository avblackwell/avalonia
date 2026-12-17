using DesignStudio.Scene;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Tests;

public class EasingCurveTests
{
    [Fact]
    public void BezierNamesHoldTheirCurve()
    {
        var name = Easing.BezierName([0.25, 0.1, 0.25, 1, 1, 1]);
        Assert.Equal("Bezier(0.25, 0.1, 0.25, 1, 1, 1)", name);
        Assert.Equal([0.25, 0.1, 0.25, 1, 1, 1], Easing.BezierOf(name));
        Assert.Null(Easing.BezierOf("OutBack"));
        Assert.Null(Easing.ParseCurve("[0.1, 0.2, 0.3]"));
        Assert.Equal(0.5, Easing.Value(Easing.BezierName([0, 0, 1, 1, 1, 1]), 0.5)!.Value, 3);
        // A curve close to a preset follows it.
        var outCubic = Easing.BezierName(Easing.ApproximateBezier("OutCubic"));
        for (var t = 0.1; t < 1; t += 0.2)
            Assert.Equal(Easing.Value("OutCubic", t)!.Value, Easing.Value(outCubic, t)!.Value, 1);
    }

    [Fact]
    public void TransitionsReadAndWriteBezierCurves()
    {
        var doc = QmlReader.Load("""
            import QtQuick

            Rectangle {
                id: root
                Rectangle { id: box }
                states: [
                    State { name: "moved"; PropertyChanges { target: box; x: 200 } }
                ]
                transitions: [
                    Transition {
                        NumberAnimation {
                            target: box
                            property: "x"
                            duration: 300
                            easing.bezierCurve: [0.2, 0, 0, 1, 1, 1]
                        }
                    }
                ]
            }
            """);
        var (_, specs) = TransitionSpec.ReadKept(doc.Root);
        var spec = Assert.Single(specs);
        Assert.True(spec.Lossless);
        Assert.Equal("Bezier(0.2, 0, 0, 1, 1, 1)", spec.Animations[0].Easing);
        var edited = spec with { Animations = [spec.Animations[0] with { Easing = Easing.BezierName([0.3, 0, 0.1, 1, 1, 1]) }], Text = null };
        Assert.Contains("easing.bezierCurve: [0.3, 0, 0.1, 1, 1, 1]", TransitionSpec.Write(edited));
    }

    [Fact]
    public void AnimationsReadBezierCurves()
    {
        var doc = QmlReader.Load("""
            Item {
                Rectangle {
                    id: box
                    NumberAnimation on x { to: 100; easing.bezierCurve: [0.2, 0, 0, 1, 1, 1] }
                }
            }
            """);
        Assert.Equal("Bezier(0.2, 0, 0, 1, 1, 1)", Animations.All(doc)[0].Steps[0].Easing);
    }
}
