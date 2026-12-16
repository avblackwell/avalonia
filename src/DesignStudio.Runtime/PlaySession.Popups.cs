using DesignStudio.Scene;

namespace DesignStudio.Runtime;

/// <summary>Popups in a running design: <c>open()</c> and <c>close()</c>, a dialog's buttons, a
/// menu's items, and closing on Escape or on a press outside, as the popup's
/// <c>closePolicy</c> says.</summary>
public sealed partial class PlaySession
{
    /// <summary>A dialog button pressed, clicked when the pointer goes up over it.</summary>
    private (ItemId Dialog, string Button, Rect Rect)? _dialogButton;

    /// <summary>Where the pointer last went down, for <c>Menu.popup()</c>.</summary>
    private (double X, double Y) _lastPress;

    /// <summary>The open popups, lowest first.</summary>
    public List<ItemId> OpenPopups() =>
        Document.AllItems()
            .Where(i => Popups.IsPopup(i.TypeName) && Layout.Bool(i.Id, "visible", true))
            .Select(i => i.Id)
            .ToList();

    private bool ClosesOn(ItemId popup, string policy) =>
        Popups.Source(Document, popup, "closePolicy").Contains(policy, StringComparison.Ordinal);

    /// <summary>
    /// What a press does to the open popups before anything else: on a dialog's button it is that
    /// button's; outside the topmost popup it closes it, if its policy says, and a modal popup keeps
    /// the press from what is below. Null when the press goes on as usual.
    /// </summary>
    private bool? PressPopups(double x, double y)
    {
        _lastPress = (x, y);
        var open = OpenPopups();
        if (open.Count == 0)
            return null;
        var top = open[^1];
        var r = Layout.SceneRect(top);
        if (r.Contains(x, y))
        {
            if (Document[top].TypeName == "Dialog")
                foreach (var (button, rect) in Popups.ButtonRects(Layout, top, r.Width, r.Height))
                {
                    var scene = rect with { X = rect.X + r.X, Y = rect.Y + r.Y };
                    if (scene.Contains(x, y))
                    {
                        _dialogButton = (top, button, scene);
                        return true;
                    }
                }
            return null;
        }
        var modal = Layout.Bool(top, "modal");
        if (ClosesOn(top, "CloseOnPressOutside"))
        {
            Close(top);
            Refresh();
            return modal ? true : null;
        }
        return modal ? true : null;
    }

    private bool IsOpen(ItemId popup) =>
        TryRead(popup, "visible", out var v) ? v is true : Layout.Bool(popup, "visible", true);

    /// <summary>Shows a popup and runs its <c>onAboutToShow</c> and <c>onOpened</c>.</summary>
    public void Open(ItemId popup)
    {
        if (IsOpen(popup))
            return;
        RunHandler(popup, "onAboutToShow");
        Write(popup, "visible", true);
        Write(popup, "opened", true);
        RunHandler(popup, "onOpened");
        RunHandler(popup, "onVisibleChanged");
    }

    /// <summary>Hides a popup and runs its <c>onAboutToHide</c> and <c>onClosed</c>.</summary>
    public void Close(ItemId popup)
    {
        if (!IsOpen(popup))
            return;
        RunHandler(popup, "onAboutToHide");
        Write(popup, "visible", false);
        Write(popup, "opened", false);
        RunHandler(popup, "onClosed");
        RunHandler(popup, "onVisibleChanged");
    }

    /// <summary><c>Menu.popup()</c>: opens a menu where the pointer last went down, or at a given point
    /// in its parent.</summary>
    public void PopupAt(ItemId menu, double? x = null, double? y = null)
    {
        if (x is null || y is null)
        {
            var parent = Document[menu].Parent is { } p ? Layout.SceneRect(p) : default;
            (x, y) = (_lastPress.X - parent.X, _lastPress.Y - parent.Y);
        }
        Write(menu, "x", x.Value);
        Write(menu, "y", y.Value);
        Open(menu);
    }

    /// <summary>A dialog's <c>accept()</c>: runs <c>onAccepted</c> and closes it.</summary>
    public void Accept(ItemId dialog)
    {
        RunHandler(dialog, "onAccepted");
        Close(dialog);
    }

    /// <summary>A dialog's <c>reject()</c>: runs <c>onRejected</c> and closes it.</summary>
    public void Reject(ItemId dialog)
    {
        RunHandler(dialog, "onRejected");
        Close(dialog);
    }
}
