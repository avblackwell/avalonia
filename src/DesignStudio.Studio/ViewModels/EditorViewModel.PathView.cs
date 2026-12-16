using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

/// <summary>Dragging the points of a selected PathView's path on the canvas, as one undo step. Port of the
/// canvas's <c>begin_path_point</c>.</summary>
public sealed partial class EditorViewModel
{
    private (ItemId Id, IReadOnlyList<string> Preserved, ViewPath Path, int Index)? _pathEdit;

    /// <summary>The path of the selected PathView when it is one the canvas can edit, else null.</summary>
    public ViewPath? SelectedViewPath =>
        Selection is [var id] && Document.Get(id) is { TypeName: "PathView" } item ? ViewPath.Of(item) : null;

    /// <summary>Starts dragging handle <paramref name="index"/> of the selected PathView's path.</summary>
    public bool BeginPathPoint(int index)
    {
        if (Selection is not [var id] || Document.Get(id) is not { TypeName: "PathView" } item || ViewPath.Of(item) is not { } path
            || index < 0 || index >= path.Handles().Count)
            return false;
        BeginGesture("Edit path");
        _pathEdit = (id, item.Preserved.ToList(), path, index);
        return true;
    }

    /// <summary>Moves the dragged handle by (<paramref name="dx"/>, <paramref name="dy"/>) from where it started, in
    /// the view's coordinates, to whole pixels.</summary>
    public void MovePathPoint(double dx, double dy)
    {
        if (_pathEdit is not var (id, preserved, path, index) || _gesture is null)
            return;
        var from = path.Handles()[index].At;
        var moved = path.WithHandle(index, new Vec2(Math.Round(from.X + dx), Math.Round(from.Y + dy)));
        try
        {
            _gesture.Update([moved.SetOp(id, preserved)]);
        }
        catch (OpException e)
        {
            Status = e.Message;
        }
    }

    /// <summary>Ends the drag of a path point; <paramref name="commit"/> keeps it as one undo step.</summary>
    public void EndPathPoint(bool commit)
    {
        if (_pathEdit is null)
            return;
        _pathEdit = null;
        EndGesture(commit);
    }
}
