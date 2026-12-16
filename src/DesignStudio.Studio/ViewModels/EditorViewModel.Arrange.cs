using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;

namespace DesignStudio.Studio.ViewModels;

/// <summary>Snapping on the canvas, and aligning and distributing the selection.</summary>
public sealed partial class EditorViewModel
{
    /// <summary>Whether moving and resizing on the canvas snap to the parent and siblings. Ctrl while dragging
    /// skips it.</summary>
    [ObservableProperty]
    public partial bool Snapping { get; set; } = true;

    /// <summary>Snapping with anchors: a moved item is anchored to what it snapped to, as Qt Design Studio's
    /// toolbar toggle does.</summary>
    [ObservableProperty]
    public partial bool SnapAnchors { get; set; }

    /// <summary>Anchors the item a move just snapped, as part of the move: each axis that snapped gets an anchor to
    /// the line it met, and its position goes. <paramref name="hits"/> are (horizontal, the item's side, the target
    /// and its line).</summary>
    public void AnchorSnappedMove(ItemId id, IReadOnlyList<(bool Horizontal, int Edge, string Target, int Line)> hits)
    {
        if (_gesture is null || CurrentState is not null || LayoutProvider?.Invoke() is not { } layout
            || DesignStudio.Scene.Eval.AnchorEditing.Blocked(layout, id) is not null)
            return;
        static DesignStudio.Scene.Eval.AnchorSide Side(bool horizontal, int n) => (horizontal, n) switch
        {
            (true, 0) => DesignStudio.Scene.Eval.AnchorSide.Left,
            (true, 1) => DesignStudio.Scene.Eval.AnchorSide.HorizontalCenter,
            (true, _) => DesignStudio.Scene.Eval.AnchorSide.Right,
            (false, 0) => DesignStudio.Scene.Eval.AnchorSide.Top,
            (false, 1) => DesignStudio.Scene.Eval.AnchorSide.VerticalCenter,
            _ => DesignStudio.Scene.Eval.AnchorSide.Bottom,
        };
        var ops = new List<Op>();
        foreach (var (horizontal, edge, target, line) in hits)
        {
            ops.AddRange(DesignStudio.Scene.Eval.AnchorEditing.AnchorOps(layout, id, Side(horizontal, edge),
                new DesignStudio.Scene.Eval.Anchor(target, Side(horizontal, line))));
            // The anchor places the item on this axis now.
            ops.Add(new Op.SetProp(id, null, horizontal ? "x" : "y", null));
        }
        try
        {
            _gesture.Append(ops);
        }
        catch (OpException e)
        {
            Status = e.Message;
        }
    }

    /// <summary>Qt Design Studio's "parent item padding": the gap snapping keeps from the parent's edges.</summary>
    [ObservableProperty]
    public partial double SnapPadding { get; set; } = Scene.Snapping.DefaultGap;

    /// <summary>Qt Design Studio's "sibling item spacing": the gap snapping keeps between siblings.</summary>
    [ObservableProperty]
    public partial double SnapSpacing { get; set; } = Scene.Snapping.DefaultGap;

    /// <summary>Whether the Align section shows: two or more items are selected.</summary>
    public bool CanArrange => Selection.Count(id => id != Document.RootId) >= 2;

    public static IReadOnlyList<AlignTo> AlignTargets { get; } = [AlignTo.Selection, AlignTo.Root, AlignTo.KeyObject];

    [ObservableProperty]
    public partial AlignTo AlignTarget { get; set; } = AlignTo.Selection;

    /// <summary>The gap Distribute Spacing leaves; empty shares the space evenly.</summary>
    [ObservableProperty]
    public partial string DistributeGap { get; set; } = "";

    private IReadOnlyList<ItemId> Arrangeable => Selection.Where(id => id != Document.RootId && Document.Contains(id)).ToList();

    private void ApplyArranged(string label, Func<SceneLayout, IReadOnlyList<ItemId>, Arranged> build)
    {
        if (LayoutProvider?.Invoke() is not { } layout || Arrangeable is not { Count: >= 2 } ids)
            return;
        var arranged = build(layout, ids);
        if (arranged.Ops.Count > 0)
            Edit(label, arranged.Ops);
        if (arranged.Skipped > 0)
            Status = arranged.Skipped == 1
                ? "1 item was kept in place: anchors or a positioner place it"
                : $"{arranged.Skipped} items were kept in place: anchors or a positioner place them";
    }

    [RelayCommand]
    private void Align(AlignEdge edge) =>
        ApplyArranged(edge.Label(), (layout, ids) => Arrange.Align(layout, CurrentState, ids, edge, AlignTarget));

    [RelayCommand]
    private void Distribute(AlignEdge edge) =>
        ApplyArranged("Distribute", (layout, ids) => Arrange.DistributeLines(layout, CurrentState, ids, edge));

    [RelayCommand]
    private void DistributeSpacing(string? axis)
    {
        double? gap = double.TryParse(DistributeGap, NumberStyles.Float, CultureInfo.InvariantCulture, out var g) ? g : null;
        ApplyArranged("Distribute spacing", (layout, ids) => Arrange.DistributeSpacing(layout, CurrentState, ids, axis != "Vertical", gap));
    }
}
