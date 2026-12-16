using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public sealed class AnchorEditingTests
{
    private const string File = """
        import QtQuick
        Rectangle {
            id: root
            width: 400
            height: 300
            Rectangle { id: a; x: 10; y: 20; width: 50; height: 40 }
            Rectangle { id: b; x: 100; y: 60; width: 30; height: 30 }
            Rectangle { id: filled; anchors.fill: parent; anchors.margins: 8 }
        }
        """;

    private static (SceneDocument Doc, Func<SceneLayout> Layout) Load()
    {
        var doc = QmlReader.Load(File);
        return (doc, () => new SceneLayout(doc, null, new ScriptRuntime()));
    }

    [Fact]
    public void AnchoringASideKeepsTheItemWhereItIs()
    {
        var (doc, layout) = Load();
        var b = doc.FindByName("b")!.Id;
        var before = layout().Geometry(b);
        // b's left to a's right: a ends at 60, b starts at 100, so a margin of 40.
        doc.ApplyAll(AnchorEditing.AnchorOps(layout(), b, AnchorSide.Left, new Anchor("a", AnchorSide.Left.DefaultLine("a"))));
        Assert.Equal(new PropValue.Binding("a.right"), doc.BaseValue(b, "anchors.left"));
        Assert.Equal(new PropValue.Number(40), doc.BaseValue(b, "anchors.leftMargin"));
        Assert.Equal(before, layout().Geometry(b));

        // A horizontal center replaces the left edge.
        doc.ApplyAll(AnchorEditing.AnchorOps(layout(), b, AnchorSide.HorizontalCenter, new Anchor("parent", AnchorSide.HorizontalCenter)));
        Assert.Null(doc.BaseValue(b, "anchors.left"));
        Assert.Null(doc.BaseValue(b, "anchors.leftMargin"));
        Assert.Equal(new PropValue.Number(-85), doc.BaseValue(b, "anchors.horizontalCenterOffset"));
        Assert.Equal(before, layout().Geometry(b));

        // Reset bakes the position into x and drops every anchor.
        doc.ApplyAll(AnchorEditing.ResetOps(layout(), b));
        Assert.True(AnchorEditing.Read(doc, b).IsEmpty);
        Assert.DoesNotContain(doc[b].Props.Keys, k => k.StartsWith("anchors."));
        Assert.Equal(before, layout().Geometry(b));
    }

    [Fact]
    public void FillTurnsIntoSidesWhenOneSideChanges()
    {
        var (doc, layout) = Load();
        var filled = doc.FindByName("filled")!.Id;
        Assert.Equal(["parent", "a", "b"], AnchorEditing.Targets(doc, filled));
        // Unanchoring the bottom keeps the other three sides of the fill and the shared margin.
        doc.ApplyAll(AnchorEditing.AnchorOps(layout(), filled, AnchorSide.Bottom, null));
        var anchors = AnchorEditing.Read(doc, filled);
        Assert.Null(anchors.Fill);
        Assert.Equal(["left", "right", "top"], anchors.Sides.Select(s => s.Side.QmlName()).Order().ToList());
        Assert.Equal(new PropValue.Number(8), doc.BaseValue(filled, "anchors.margins"));

        doc.ApplyAll(AnchorEditing.CenterOps(doc, filled, "parent"));
        Assert.Equal("parent", AnchorEditing.Read(doc, filled).CenterIn);
        Assert.Empty(AnchorEditing.Read(doc, filled).Sides);
        Assert.Null(doc.BaseValue(filled, "anchors.margins"));
        doc.ApplyAll(AnchorEditing.FillOps(doc, filled, "a"));
        Assert.Equal("a", AnchorEditing.Read(doc, filled).Fill);
        Assert.Null(AnchorEditing.Read(doc, filled).CenterIn);

        Assert.NotNull(AnchorEditing.Blocked(layout(), doc.RootId));
        Assert.Null(AnchorEditing.Blocked(layout(), filled));
    }
}
