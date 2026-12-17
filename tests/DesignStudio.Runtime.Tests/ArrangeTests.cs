using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public sealed class ArrangeTests
{
    private const string File = """
        import QtQuick
        Rectangle {
            id: root
            width: 400
            height: 300
            Rectangle { id: a; x: 10; y: 20; width: 50; height: 40 }
            Rectangle { id: b; x: 100; y: 60; width: 30; height: 30 }
            Rectangle { id: c; x: 300; y: 5; width: 60; height: 10 }
            Rectangle { id: pinned; anchors.left: parent.left; y: 200; width: 10; height: 10 }
        }
        """;

    private static (SceneDocument Doc, SceneLayout Layout, ItemId[] Ids) Load(params string[] names)
    {
        var doc = QmlReader.Load(File);
        return (doc, new SceneLayout(doc, null, new ScriptRuntime()), names.Select(n => doc.FindByName(n)!.Id).ToArray());
    }

    private static double Value(SceneDocument doc, Arranged arranged, string name, string prop) =>
        arranged.Ops.OfType<Op.SetProp>().Single(o => o.Id == doc.FindByName(name)!.Id && o.Prop == prop).Value is PropValue.Number n ? n.Value : double.NaN;

    [Fact]
    public void AlignsToTheSelectionTheRootOrTheKeyObject()
    {
        var (doc, layout, ids) = Load("a", "b", "c");
        var right = Arrange.Align(layout, null, ids, AlignEdge.Right, AlignTo.Selection);
        Assert.Equal(310, Value(doc, right, "a", "x"));
        Assert.Equal(330, Value(doc, right, "b", "x"));
        Assert.DoesNotContain(right.Ops.OfType<Op.SetProp>(), o => o.Id == ids[2]);

        // Centers of the selection's bounds: 10..360 → 185.
        var middle = Arrange.Align(layout, null, ids, AlignEdge.HorizontalCenter, AlignTo.Selection);
        Assert.Equal(160, Value(doc, middle, "a", "x"));

        var bottom = Arrange.Align(layout, null, ids, AlignEdge.Bottom, AlignTo.Root);
        Assert.Equal(290, Value(doc, bottom, "c", "y"));

        var key = Arrange.Align(layout, null, ids, AlignEdge.Top, AlignTo.KeyObject);
        Assert.Equal(2, key.Ops.Count);
        Assert.Equal(20, Value(doc, key, "c", "y"));
    }

    [Fact]
    public void DistributesLinesAndSpacingAndSkipsAnchoredItems()
    {
        var (doc, layout, ids) = Load("a", "b", "c", "pinned");
        // Left edges 10 and 300 → 155 between; the anchored item stays.
        var lines = Arrange.DistributeLines(layout, null, ids, AlignEdge.Left);
        Assert.Equal(155, Value(doc, lines, "b", "x"));
        Assert.Equal(1, lines.Skipped);

        // Span 10..360 holds 140 px of items: gaps of 105.
        var even = Arrange.DistributeSpacing(layout, null, ids, horizontal: true, spacing: null);
        Assert.Equal(165, Value(doc, even, "b", "x"));

        var fixedGap = Arrange.DistributeSpacing(layout, null, ids[..2], horizontal: true, spacing: 8);
        Assert.Equal(68, Value(doc, fixedGap, "b", "x"));
        Assert.Empty(Arrange.DistributeLines(layout, null, ids[..2], AlignEdge.Left).Ops);

        // Vertically the anchored item can move.
        Assert.Equal(0, Arrange.DistributeSpacing(layout, null, ids, horizontal: false, spacing: null).Skipped);
    }
}
