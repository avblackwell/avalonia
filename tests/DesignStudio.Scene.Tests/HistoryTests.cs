using System.Diagnostics;
using DesignStudio.Scene;

namespace DesignStudio.Scene.Tests;

public class HistoryTests
{
    private long _now = 1_000_000_000;

    private History<string> NewHistory() => new() { Clock = () => _now };

    private void Advance(TimeSpan by) => _now += (long)(by.TotalSeconds * Stopwatch.Frequency);

    private static Op Width(ItemId id, double w) => new Op.SetProp(id, null, "width", new PropValue.Number(w));

    [Fact]
    public void UndoAndRedoRestoreValuesAndMetadata()
    {
        var doc = new SceneDocument();
        var history = NewHistory();
        history.Commit(doc, "Resize", [Width(doc.RootId, 10)], "before", "after");
        Advance(TimeSpan.FromSeconds(1));
        history.Commit(doc, "Resize", [Width(doc.RootId, 20)], "b2", "a2");
        Assert.Equal("b2", history.Undo(doc)!.Meta);
        Assert.Equal(new PropValue.Number(10), doc.BaseValue(doc.RootId, "width"));
        Assert.Equal("before", history.Undo(doc)!.Meta);
        Assert.Null(doc.BaseValue(doc.RootId, "width"));
        Assert.Null(history.Undo(doc));
        Assert.Equal("after", history.Redo(doc)!.Meta);
        Assert.Equal(new PropValue.Number(10), doc.BaseValue(doc.RootId, "width"));
    }

    [Fact]
    public void QuickEditsOfOnePropertyCoalesce()
    {
        var doc = new SceneDocument();
        var history = NewHistory();
        foreach (var w in new[] { 1.0, 12, 123 })
        {
            history.Commit(doc, "Width", [Width(doc.RootId, w)], "", "");
            Advance(TimeSpan.FromMilliseconds(100));
        }
        history.Undo(doc);
        Assert.Null(doc.BaseValue(doc.RootId, "width"));
        Assert.False(history.CanUndo);
    }

    [Fact]
    public void DirtyFollowsTheSavedPosition()
    {
        var doc = new SceneDocument();
        var history = NewHistory();
        Assert.False(history.IsDirty);
        history.Commit(doc, "Width", [Width(doc.RootId, 1)], "", "");
        Assert.True(history.IsDirty);
        history.MarkSaved();
        Assert.False(history.IsDirty);
        // An edit right after saving must not coalesce into the saved step.
        history.Commit(doc, "Width", [Width(doc.RootId, 2)], "", "");
        Assert.True(history.IsDirty);
        history.Undo(doc);
        Assert.False(history.IsDirty);
    }

    [Fact]
    public void AGestureIsOneUndoStep()
    {
        var doc = new SceneDocument();
        var history = NewHistory();
        var drag = new Gesture<string>(doc, "Move", "");
        for (var x = 1; x <= 5; x++)
            drag.Update([new Op.SetProp(doc.RootId, null, "x", new PropValue.Number(x))]);
        drag.Commit(history, "");
        Assert.Equal(new PropValue.Number(5), doc.BaseValue(doc.RootId, "x"));
        history.Undo(doc);
        Assert.Null(doc.BaseValue(doc.RootId, "x"));
    }
}
