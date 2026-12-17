using System.Diagnostics;

namespace DesignStudio.Scene;

/// <summary>What an undo or redo did.</summary>
/// <param name="Meta">The metadata to restore: what was saved before the edit for undo, after it for redo.</param>
public sealed record Restored<TMeta>(string Label, TMeta Meta);

/// <summary>Undo and redo stacks and the position that was last saved. <typeparamref name="TMeta"/>
/// is editor metadata saved with each step, such as the selection.</summary>
public sealed class History<TMeta>
{
    /// <summary>Consecutive edits of the same property within this window merge into one undo step.</summary>
    public static readonly TimeSpan CoalesceWindow = TimeSpan.FromMilliseconds(500);

    private sealed class Entry
    {
        public required long Id;
        public required string Label;
        public required IReadOnlyList<Op> Ops;
        public required IReadOnlyList<Op> Inverses;
        public required TMeta Before;
        public required TMeta After;
        public (ItemId, StateId?, string)? CoalesceKey;
        public long At;
    }

    private readonly List<Entry> _undo = [];
    private readonly List<Entry> _redo = [];
    private readonly int _limit;
    private long _nextId = 1;
    private long _base;
    private long _saved;

    public History(int limit = 1000) => _limit = Math.Max(1, limit);

    /// <summary>Overridable clock, for tests of coalescing.</summary>
    public Func<long> Clock { get; set; } = Stopwatch.GetTimestamp;

    /// <summary>Names the document content undo and redo have reached.</summary>
    public long Position => _undo.Count > 0 ? _undo[^1].Id : _base;
    public bool IsDirty => Position != _saved;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public string? UndoLabel => _undo.Count > 0 ? _undo[^1].Label : null;
    public string? RedoLabel => _redo.Count > 0 ? _redo[^1].Label : null;

    /// <summary>Raised after an edit is recorded, undone or redone, or the document is saved.</summary>
    public event EventHandler? Changed;

    public void MarkSaved()
    {
        _saved = Position;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Applies <paramref name="ops"/> to the document and records them as one undo step.</summary>
    public void Commit(SceneDocument doc, string label, IReadOnlyList<Op> ops, TMeta before, TMeta after)
    {
        if (ops.Count == 0)
            return;
        var inverses = doc.ApplyAll(ops);
        Record(label, ops, inverses, before, after);
    }

    /// <summary>Records ops that were already applied, such as a finished gesture.</summary>
    public void Record(string label, IReadOnlyList<Op> ops, IReadOnlyList<Op> inverses, TMeta before, TMeta after)
    {
        _redo.Clear();
        var now = Clock();
        var key = ops is [Op.SetProp set] ? (set.Id, set.State, set.Prop) : ((ItemId, StateId?, string)?)null;
        if (key is not null && _undo.Count > 0 && _undo[^1] is { } last && last.CoalesceKey == key
            && Stopwatch.GetElapsedTime(last.At, now) < CoalesceWindow && last.Id != _saved)
        {
            // Keep the first inverse, which restores the value from before the whole run.
            last.Ops = ops;
            last.After = after;
            last.At = now;
            last.Id = _nextId++;
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }
        _undo.Add(new Entry
        {
            Id = _nextId++, Label = label, Ops = ops, Inverses = inverses,
            Before = before, After = after, CoalesceKey = key, At = now,
        });
        if (_undo.Count > _limit)
        {
            _base = _undo[0].Id;
            _undo.RemoveAt(0);
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public Restored<TMeta>? Undo(SceneDocument doc)
    {
        if (_undo.Count == 0)
            return null;
        var entry = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        doc.ApplyAll(entry.Inverses);
        _redo.Add(entry);
        Changed?.Invoke(this, EventArgs.Empty);
        return new Restored<TMeta>(entry.Label, entry.Before);
    }

    public Restored<TMeta>? Redo(SceneDocument doc)
    {
        if (_redo.Count == 0)
            return null;
        var entry = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        entry.Inverses = doc.ApplyAll(entry.Ops);
        entry.CoalesceKey = null;
        _undo.Add(entry);
        Changed?.Invoke(this, EventArgs.Empty);
        return new Restored<TMeta>(entry.Label, entry.After);
    }
}

/// <summary>An edit that spans many input events, such as a drag: each update replaces the
/// previous preview, and the whole gesture becomes one undo step.</summary>
public sealed class Gesture<TMeta>(SceneDocument doc, string label, TMeta before)
{
    private IReadOnlyList<Op> _ops = [];
    private IReadOnlyList<Op> _inverses = [];

    public string Label => label;

    /// <summary>Shows the document as if <paramref name="ops"/> were applied instead of the previous update.</summary>
    public void Update(IReadOnlyList<Op> ops)
    {
        Revert();
        _inverses = doc.ApplyAll(ops);
        _ops = ops;
    }

    /// <summary>Adds <paramref name="ops"/> on top of what the gesture shows, as part of the same step.</summary>
    public void Append(IReadOnlyList<Op> ops)
    {
        var inverses = doc.ApplyAll(ops);
        _ops = [.. _ops, .. ops];
        _inverses = [.. inverses, .. _inverses];
    }

    public void Cancel() => Revert();

    public void Commit(History<TMeta> history, TMeta after)
    {
        if (_ops.Count > 0)
            history.Record(label, _ops, _inverses, before, after);
        _ops = [];
        _inverses = [];
    }

    private void Revert()
    {
        if (_inverses.Count > 0)
            doc.ApplyAll(_inverses);
        _ops = [];
        _inverses = [];
    }
}
