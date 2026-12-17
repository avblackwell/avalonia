namespace DesignStudio.Scene;

/// <summary>A detached item together with its descendants and the state overrides that refer
/// to them, so a removed subtree can be put back exactly.</summary>
/// <param name="Items">The subtree's root first, then its descendants.</param>
public sealed record Subtree(IReadOnlyList<Item> Items, IReadOnlyList<(StateId State, ItemId Item, string Prop, PropValue Value)> Overrides)
{
    /// <summary>A single new item with no children.</summary>
    public static Subtree Single(Item item)
    {
        item.Children.Clear();
        return new Subtree([item], []);
    }

    public Item Root => Items[0];
}

/// <summary>Why an op could not be applied. The document is left unchanged.</summary>
public sealed class OpException(string message) : Exception(message);

/// <summary>A primitive edit. Applying one returns its inverse.</summary>
public abstract record Op
{
    public sealed record InsertItem(Subtree Subtree, ItemId Parent, int Index) : Op;
    /// <summary>Removes the item and its whole subtree. The inverse captures all of it.</summary>
    public sealed record RemoveItem(ItemId Id) : Op;
    /// <summary><paramref name="Index"/> is the position among the new parent's children after the item is taken out of its old parent.</summary>
    public sealed record MoveItem(ItemId Id, ItemId NewParent, int Index) : Op;
    /// <summary>Sets or, with a null value, unsets a base value (null state) or a state override.</summary>
    public sealed record SetProp(ItemId Id, StateId? State, string Prop, PropValue? Value) : Op;
    public sealed record RenameItem(ItemId Id, string Name) : Op;
    /// <summary>Undoes renaming an item whose name was made up on loading.</summary>
    public sealed record ReplaceName(ItemId Id, string Name) : Op;
    public sealed record SetEditorFlags(ItemId Id, EditorFlags Flags) : Op;
    /// <summary>Sets or clears an item's annotation.</summary>
    public sealed record SetAnnotation(ItemId Id, Annotation? Annotation) : Op;
    /// <summary>Sets or clears the file's annotation, kept on the root.</summary>
    public sealed record SetFileAnnotation(FileAnnotation? Annotation) : Op;
    public sealed record SetCustomProperties(ItemId Id, IReadOnlyList<CustomProperty> Properties) : Op;
    /// <summary>Replaces the members kept as text on an item: handlers, functions and objects the editor does not model.</summary>
    public sealed record SetPreserved(ItemId Id, IReadOnlyList<string> Members) : Op;
    /// <summary>Replaces one member kept as code, such as a Timeline, keeping its place in the file.</summary>
    public sealed record ReplacePreserved(ItemId Id, string Old, string New) : Op;
    public sealed record AddState(State State, int Index) : Op;
    /// <summary>Fails while another state extends it or it is the default state.</summary>
    public sealed record RemoveState(StateId Id) : Op;
    public sealed record EditState(StateId Id, string Name, string? When, StateId? Extend) : Op;
    public sealed record MoveState(StateId Id, int Index) : Op;
    public sealed record SetDefaultState(StateId? State) : Op;
    /// <summary>Replaces the file's header: the text before the root object, with its imports.</summary>
    public sealed record SetHeader(string Header) : Op;
    /// <summary>Replaces the whole content, as when the code is edited.</summary>
    public sealed record ReplaceContent(DocumentContent Content) : Op;
}

public sealed partial class SceneDocument
{
    /// <summary>Applies one op and returns its inverse. Throws <see cref="OpException"/> and changes nothing if it does not apply.</summary>
    public Op Apply(Op op)
    {
        var inverse = ApplyCore(op);
        Touch();
        return inverse;
    }

    /// <summary>Applies ops in order, all or nothing. Returns the inverses in the order to apply them to undo.</summary>
    public IReadOnlyList<Op> ApplyAll(IEnumerable<Op> ops)
    {
        var inverses = new List<Op>();
        try
        {
            foreach (var op in ops)
                inverses.Add(ApplyCore(op));
        }
        catch (OpException)
        {
            for (var i = inverses.Count - 1; i >= 0; i--)
                ApplyCore(inverses[i]);
            throw;
        }
        inverses.Reverse();
        if (inverses.Count > 0)
            Touch();
        return inverses;
    }

    private Item Require(ItemId id) =>
        Get(id) ?? throw new OpException($"no item {id}");

    private State RequireState(StateId id) =>
        GetState(id) ?? throw new OpException($"no state {id}");

    private Op ApplyCore(Op op)
    {
        switch (op)
        {
            case Op.InsertItem insert:
            {
                var parent = Require(insert.Parent);
                if (insert.Index < 0 || insert.Index > parent.Children.Count)
                    throw new OpException("index out of range");
                foreach (var item in insert.Subtree.Items)
                {
                    if (_items.ContainsKey(item.Id))
                        throw new OpException($"{item.Id} is already in the document");
                    if (FindByName(item.Name) is not null && item.Name.Length > 0)
                        throw new OpException($"the name {item.Name} is taken");
                }
                foreach (var item in insert.Subtree.Items)
                    _items[item.Id] = item.Clone();
                var root = _items[insert.Subtree.Root.Id];
                root.Parent = parent.Id;
                parent.Children.Insert(insert.Index, root.Id);
                foreach (var (state, id, prop, value) in insert.Subtree.Overrides)
                    if (GetState(state) is { } s)
                        s.Overrides[(id, prop)] = value;
                return new Op.RemoveItem(root.Id);
            }
            case Op.RemoveItem remove:
            {
                if (remove.Id == RootId)
                    throw new OpException("the root cannot be removed");
                var item = Require(remove.Id);
                var parent = _items[item.Parent!.Value];
                var index = parent.Children.IndexOf(item.Id);
                var items = Subtree(item.Id).Select(i => i.Clone()).ToList();
                var ids = items.Select(i => i.Id).ToHashSet();
                var overrides = new List<(StateId, ItemId, string, PropValue)>();
                foreach (var state in _states)
                    foreach (var key in state.Overrides.Keys.Where(k => ids.Contains(k.Item)).ToList())
                    {
                        overrides.Add((state.Id, key.Item, key.Prop, state.Overrides[key]));
                        state.Overrides.Remove(key);
                    }
                foreach (var id in ids)
                    _items.Remove(id);
                parent.Children.RemoveAt(index);
                return new Op.InsertItem(new Subtree(items, overrides), parent.Id, index);
            }
            case Op.MoveItem move:
            {
                var item = Require(move.Id);
                var newParent = Require(move.NewParent);
                if (item.Id == RootId)
                    throw new OpException("the root cannot be moved");
                if (IsAncestorOrSelf(item.Id, newParent.Id))
                    throw new OpException("an item cannot move inside itself");
                var oldParent = _items[item.Parent!.Value];
                var oldIndex = oldParent.Children.IndexOf(item.Id);
                var countAfterRemoval = newParent.Children.Count - (oldParent == newParent ? 1 : 0);
                if (move.Index < 0 || move.Index > countAfterRemoval)
                    throw new OpException("index out of range");
                oldParent.Children.RemoveAt(oldIndex);
                newParent.Children.Insert(move.Index, item.Id);
                item.Parent = newParent.Id;
                return new Op.MoveItem(item.Id, oldParent.Id, oldIndex);
            }
            case Op.SetProp set:
            {
                var item = Require(set.Id);
                if (set.Value is { } value && Types.Get(item.TypeName)?.Prop(set.Prop) is { } spec && !spec.Kind.Accepts(value))
                    throw new OpException($"{set.Prop} does not accept {value}");
                PropValue? old;
                if (set.State is { } sid)
                {
                    var state = RequireState(sid);
                    old = state.Overrides.GetValueOrDefault((item.Id, set.Prop));
                    if (set.Value is null)
                        state.Overrides.Remove((item.Id, set.Prop));
                    else
                        state.Overrides[(item.Id, set.Prop)] = set.Value;
                }
                else
                {
                    old = item.Props.GetValueOrDefault(set.Prop);
                    if (set.Value is null)
                        item.Props.Remove(set.Prop);
                    else
                        item.Props[set.Prop] = set.Value;
                }
                return set with { Value = old };
            }
            case Op.RenameItem rename:
            {
                var item = Require(rename.Id);
                if (!IsValidName(rename.Name))
                    throw new OpException($"{rename.Name} is not a valid id");
                if (FindByName(rename.Name) is { } other && other.Id != item.Id)
                    throw new OpException($"the name {rename.Name} is taken");
                var old = item.Name;
                var wasImplicit = item.ImplicitName;
                item.Name = rename.Name;
                item.ImplicitName = false;
                return wasImplicit ? new Op.ReplaceName(item.Id, old) : new Op.RenameItem(item.Id, old);
            }
            case Op.ReplaceName restore:
            {
                var item = Require(restore.Id);
                var inverse = new Op.RenameItem(item.Id, item.Name);
                item.Name = restore.Name;
                item.ImplicitName = true;
                return inverse;
            }
            case Op.SetHeader header:
            {
                var old = Header;
                Header = header.Header;
                return new Op.SetHeader(old);
            }
            case Op.SetAnnotation annotation:
            {
                var item = Require(annotation.Id);
                var old = item.Annotation;
                item.Annotation = annotation.Annotation is { IsEmpty: false } a ? a : null;
                return new Op.SetAnnotation(item.Id, old);
            }
            case Op.SetFileAnnotation file:
            {
                var root = Require(RootId);
                var old = root.FileAnnotation;
                root.FileAnnotation = file.Annotation is { IsEmpty: false } a ? a : null;
                return new Op.SetFileAnnotation(old);
            }
            case Op.SetEditorFlags flags:
            {
                var item = Require(flags.Id);
                var old = item.Editor;
                item.Editor = flags.Flags;
                return new Op.SetEditorFlags(item.Id, old);
            }
            case Op.SetCustomProperties custom:
            {
                var item = Require(custom.Id);
                var old = item.Custom.ToList();
                item.Custom.Clear();
                item.Custom.AddRange(custom.Properties);
                return new Op.SetCustomProperties(item.Id, old);
            }
            case Op.SetPreserved preserved:
            {
                var item = Require(preserved.Id);
                var old = item.Preserved.ToList();
                item.Preserved.Clear();
                item.Preserved.AddRange(preserved.Members);
                return new Op.SetPreserved(item.Id, old);
            }
            case Op.ReplacePreserved replace:
            {
                var item = Require(replace.Id);
                var index = item.Preserved.IndexOf(replace.Old);
                if (index < 0)
                    throw new OpException("the code to replace is not on the item");
                item.Preserved[index] = replace.New;
                if (item.Slots is { } slots)
                    item.Slots = slots.Select(slot => slot == new Qml.Slot.Preserved(replace.Old) ? new Qml.Slot.Preserved(replace.New) : slot).ToList();
                return new Op.ReplacePreserved(item.Id, replace.New, replace.Old);
            }
            case Op.AddState add:
            {
                if (GetState(add.State.Id) is not null)
                    throw new OpException("the state is already in the document");
                if (FindState(add.State.Name) is not null)
                    throw new OpException($"a state named {add.State.Name} exists");
                if (add.Index < 0 || add.Index > _states.Count)
                    throw new OpException("index out of range");
                _states.Insert(add.Index, add.State.Clone());
                return new Op.RemoveState(add.State.Id);
            }
            case Op.RemoveState remove:
            {
                var state = RequireState(remove.Id);
                if (_states.Any(s => s.Extend == state.Id))
                    throw new OpException("another state extends this one");
                if (DefaultState == state.Id)
                    throw new OpException("this is the default state");
                var index = _states.IndexOf(state);
                _states.RemoveAt(index);
                return new Op.AddState(state, index);
            }
            case Op.EditState edit:
            {
                var state = RequireState(edit.Id);
                if (FindState(edit.Name) is { } other && other.Id != state.Id)
                    throw new OpException($"a state named {edit.Name} exists");
                for (var e = edit.Extend; e is { } ext; e = GetState(ext)?.Extend)
                    if (ext == state.Id)
                        throw new OpException("a state cannot extend itself");
                var inverse = new Op.EditState(state.Id, state.Name, state.When, state.Extend);
                state.Name = edit.Name;
                state.When = edit.When;
                state.Extend = edit.Extend;
                return inverse;
            }
            case Op.MoveState move:
            {
                var state = RequireState(move.Id);
                if (move.Index < 0 || move.Index >= _states.Count)
                    throw new OpException("index out of range");
                var old = _states.IndexOf(state);
                _states.RemoveAt(old);
                _states.Insert(move.Index, state);
                return new Op.MoveState(state.Id, old);
            }
            case Op.SetDefaultState set:
            {
                if (set.State is { } sid)
                    RequireState(sid);
                var old = DefaultState;
                DefaultState = set.State;
                return new Op.SetDefaultState(old);
            }
            case Op.ReplaceContent replace:
            {
                var old = Snapshot();
                Restore(replace.Content);
                return new Op.ReplaceContent(old);
            }
            default:
                throw new OpException($"unknown op {op.GetType().Name}");
        }
    }
}
