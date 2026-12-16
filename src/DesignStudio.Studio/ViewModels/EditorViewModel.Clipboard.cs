using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Studio.ViewModels;

/// <summary>Copy, cut, paste and duplicate for items, select all, and nudging with the arrow keys. Items go on the
/// system clipboard as QML text, so a copy pastes into another file, a code editor or Qt Design Studio, and QML
/// copied from elsewhere pastes as items.</summary>
public sealed partial class EditorViewModel
{
    /// <summary>The clipboard when no window provides one, as in tests.</summary>
    private string? _localClipboard;

    private async Task SetClipboardAsync(string text)
    {
        _localClipboard = text;
        if (Dialogs is not null)
            await Dialogs.SetClipboardTextAsync(text);
    }

    private async Task<string?> GetClipboardAsync() =>
        Dialogs is not null && await Dialogs.GetClipboardTextAsync() is { } text ? text : _localClipboard;

    /// <summary>The selection as clipboard text, or null when nothing copyable is selected.</summary>
    public string? ClipboardText() =>
        Fragments.Copyable(Document, Selection) is { Count: > 0 } ids ? Fragments.ItemsQml(Document, ids) : null;

    [RelayCommand]
    private async Task Copy()
    {
        if (ClipboardText() is { } text)
        {
            await SetClipboardAsync(text);
            Status = "Copied";
        }
    }

    [RelayCommand]
    private async Task Cut()
    {
        if (ClipboardText() is { } text)
        {
            await SetClipboardAsync(text);
            DeleteCommand.Execute(null);
        }
    }

    [RelayCommand]
    private async Task Paste()
    {
        if (await GetClipboardAsync() is { } text && !PasteText(text, "Paste"))
            Status = "The clipboard holds no QML items";
    }

    /// <summary>Copies the selected items and pastes them right after themselves, leaving the clipboard alone.</summary>
    [RelayCommand]
    private void Duplicate()
    {
        if (ClipboardText() is { } text)
            PasteText(text, "Duplicate");
    }

    /// <summary>Inserts the items in <paramref name="text"/> after the last selected item, in its parent, or at the
    /// end of the root when nothing is selected, and selects them. One undo step.</summary>
    public bool PasteText(string text, string label)
    {
        Fragment fragment;
        try
        {
            fragment = Fragments.Read(Document, text);
        }
        catch (Exception e) when (e is QmlSyntaxException or QmlLoadException)
        {
            return false;
        }
        if (fragment.Subtrees.Count == 0)
            return false;
        var selected = Fragments.Copyable(Document, Selection);
        var (parent, index) = selected is [.., var last] && Document[last].Parent is { } p
            ? (p, Document[p].Children.IndexOf(last) + 1)
            : (Document.RootId, Document.Root.Children.Count);
        var pasted = fragment.Subtrees.Select(s => s.Items[0].Id).ToList();
        return Edit(pasted.Count == 1 ? label : $"{label} {pasted.Count} items", Fragments.InsertOps(Document, fragment, parent, index), pasted);
    }

    /// <summary>Selects every sibling of the selected item, or every child of the root, leaving out hidden and
    /// locked items.</summary>
    [RelayCommand]
    private void SelectAll()
    {
        var parent = Selection.Where(id => id != Document.RootId && Document.Contains(id)).ToList() is [var first, ..] && Document[first].Parent is { } p
            ? p : Document.RootId;
        Select(Document[parent].Children.Where(id => Document[id].Editor is { Hidden: false, Locked: false }).ToList());
    }

    /// <summary>Moves the selected items by (<paramref name="dx"/>, <paramref name="dy"/>) as one undo step, in the
    /// current state; skips the root, locked items, and coordinates a binding sets.</summary>
    public void Nudge(double dx, double dy)
    {
        var ops = new List<Op>();
        foreach (var id in Fragments.Copyable(Document, Selection).Where(id => !Document[id].Editor.Locked))
            foreach (var (prop, delta) in new[] { ("x", dx), ("y", dy) })
            {
                if (delta == 0)
                    continue;
                var current = Document.Value(id, prop, CurrentState) switch
                {
                    null => 0,
                    PropValue.Number n => n.Value,
                    PropValue.Int i => i.Value,
                    _ => double.NaN,
                };
                if (!double.IsNaN(current))
                    ops.Add(new Op.SetProp(id, CurrentState, prop, new PropValue.Number(current + delta)));
            }
        if (ops.Count > 0)
            Edit("Move", ops);
    }
}
