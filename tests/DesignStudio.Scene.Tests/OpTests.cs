using DesignStudio.Scene;

namespace DesignStudio.Scene.Tests;

public class OpTests
{
    private static (SceneDocument Doc, Item Card, Item Label) Sample()
    {
        var doc = new SceneDocument();
        var card = new Item("Rectangle", "card").With("width", new PropValue.Number(100));
        var label = new Item("Text", "label").With("text", new PropValue.String("Hi"));
        doc.Apply(new Op.InsertItem(Subtree.Single(card), doc.RootId, 0));
        doc.Apply(new Op.InsertItem(Subtree.Single(label), card.Id, 0));
        return (doc, card, label);
    }

    [Fact]
    public void EveryOpIsUndoneByItsInverse()
    {
        var (doc, card, label) = Sample();
        var state = new State("pressed");
        Op[] ops =
        [
            new Op.SetProp(card.Id, null, "width", new PropValue.Number(240)),
            new Op.SetProp(card.Id, null, "color", null),
            new Op.RenameItem(label.Id, "caption"),
            new Op.MoveItem(label.Id, doc.RootId, 0),
            new Op.AddState(state, 0),
            new Op.SetProp(card.Id, state.Id, "color", new PropValue.Color(Rgba.Rgb(0xff0000))),
            new Op.EditState(state.Id, "down", "mouse.pressed", null),
            new Op.SetDefaultState(state.Id),
            new Op.SetDefaultState(null),
            new Op.RemoveItem(card.Id),
            new Op.SetHeader("import QtQuick 2.15\n"),
        ];
        foreach (var op in ops)
        {
            var before = doc.Snapshot();
            var inverse = doc.Apply(op);
            doc.Apply(inverse);
            var restored = SceneDocument.FromContent(before, null);
            Assert.True(doc.ContentEquals(restored), $"{op} was not undone");
            doc.Apply(op);
        }
    }

    [Fact]
    public void RemovingAnItemRemovesItsStateOverridesAndUndoPutsThemBack()
    {
        var (doc, card, _) = Sample();
        var state = new State("big");
        doc.Apply(new Op.AddState(state, 0));
        doc.Apply(new Op.SetProp(card.Id, state.Id, "width", new PropValue.Number(300)));
        var inverse = doc.Apply(new Op.RemoveItem(card.Id));
        Assert.Empty(doc.States[0].Overrides);
        Assert.Equal(1, doc.Count);
        doc.Apply(inverse);
        Assert.Equal(new PropValue.Number(300), doc.Value(card.Id, "width", state.Id));
        Assert.Equal(new PropValue.Number(100), doc.Value(card.Id, "width"));
    }

    [Fact]
    public void InvalidOpsChangeNothing()
    {
        var (doc, card, label) = Sample();
        var before = doc.Snapshot();
        Assert.Throws<OpException>(() => doc.Apply(new Op.MoveItem(card.Id, label.Id, 0)));
        Assert.Throws<OpException>(() => doc.Apply(new Op.RenameItem(label.Id, "card")));
        Assert.Throws<OpException>(() => doc.Apply(new Op.RenameItem(label.Id, "Bad Name")));
        Assert.Throws<OpException>(() => doc.Apply(new Op.SetProp(card.Id, null, "width", new PropValue.String("wide"))));
        Assert.Throws<OpException>(() => doc.ApplyAll([
            new Op.SetProp(card.Id, null, "width", new PropValue.Number(1)),
            new Op.RemoveItem(doc.RootId),
        ]));
        Assert.True(doc.ContentEquals(SceneDocument.FromContent(before, null)));
    }

    [Fact]
    public void StatesInheritFromTheStateTheyExtend()
    {
        var (doc, card, _) = Sample();
        var a = new State("a");
        var b = new State("b");
        doc.ApplyAll([new Op.AddState(a, 0), new Op.AddState(b, 1)]);
        doc.Apply(new Op.EditState(b.Id, "b", null, a.Id));
        doc.Apply(new Op.SetProp(card.Id, a.Id, "width", new PropValue.Number(5)));
        Assert.Equal(new PropValue.Number(5), doc.Value(card.Id, "width", b.Id));
        Assert.Throws<OpException>(() => doc.Apply(new Op.EditState(a.Id, "a", null, b.Id)));
        Assert.Throws<OpException>(() => doc.Apply(new Op.RemoveState(a.Id)));
    }
}
