using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;

namespace DesignStudio.Studio.ViewModels;

public sealed partial class EditorViewModel
{
    /// <summary>The Anchors section of Properties for the selected item; null for none, several or the root.</summary>
    [ObservableProperty]
    public partial AnchorEditorViewModel? AnchorEditor { get; set; }

    /// <summary>The target the Anchors section anchors to, kept while selecting other items.</summary>
    private string _anchorTarget = "parent";

    private void RefreshAnchorEditor()
    {
        if (Selection is not [var id] || id == Document.RootId || !Document.Contains(id) || LayoutProvider?.Invoke() is not { } layout)
        {
            AnchorEditor = null;
            return;
        }
        AnchorEditor = new AnchorEditorViewModel(this, id, layout, _anchorTarget);
    }

    internal void RememberAnchorTarget(string target) => _anchorTarget = target;

    internal void EditAnchors(string label, Func<SceneLayout, IReadOnlyList<Op>> build)
    {
        if (LayoutProvider?.Invoke() is not { } layout)
            return;
        var ops = build(layout);
        if (ops.Count > 0)
            Edit(label, ops);
    }
}

/// <summary>
/// The Anchors section: anchor each side to the parent or a sibling (keeping the item where it is), set margins and
/// offsets, fill or center in a target, and reset anchors into plain geometry. Each change is one undo step.
/// </summary>
public sealed partial class AnchorEditorViewModel : ObservableObject
{
    private readonly EditorViewModel _editor;

    public AnchorEditorViewModel(EditorViewModel editor, ItemId id, SceneLayout layout, string target)
    {
        _editor = editor;
        Id = id;
        Targets = AnchorEditing.Targets(layout.Document, id);
        Target = Targets.Contains(target) ? target : "parent";
        Blocked = AnchorEditing.Blocked(layout, id);
        var anchors = AnchorEditing.Read(layout.Document, id);
        Summary = anchors.Fill is { } fill ? $"Fills {fill}" : anchors.CenterIn is { } center ? $"Centered in {center}" : anchors.IsEmpty ? "Not anchored" : "";
        Sides = AnchorEditing.All.Select(side => new AnchorSideViewModel(this, side, anchors.Side(side),
            AnchorEditing.Margin(layout.Document, id, side.MarginName()))).ToList();
    }

    public ItemId Id { get; }
    public IReadOnlyList<string> Targets { get; }
    public string? Blocked { get; }
    public bool CanAnchor => Blocked is null;
    public string Summary { get; }
    public IReadOnlyList<AnchorSideViewModel> Sides { get; }

    /// <summary>What a side anchors to when it is turned on, and what Fill and Center in use.</summary>
    [ObservableProperty]
    public partial string Target { get; set; }

    partial void OnTargetChanged(string value) => _editor.RememberAnchorTarget(value);

    internal void SetSide(AnchorSide side, Anchor? anchor) =>
        _editor.EditAnchors(anchor is null ? $"Unanchor {side.Label().ToLowerInvariant()}" : $"Anchor {side.Label().ToLowerInvariant()}",
            layout => AnchorEditing.AnchorOps(layout, Id, side, anchor));

    internal void SetMargin(AnchorSide side, double? value) =>
        _editor.EditAnchors($"Set {side.MarginName()}", _ => [new Op.SetProp(Id, null, side.MarginName(), value is { } v ? new PropValue.Number(v) : null)]);

    [RelayCommand]
    private void Fill() => _editor.EditAnchors($"Fill {Target}", layout => AnchorEditing.FillOps(layout.Document, Id, Target));

    [RelayCommand]
    private void CenterIn() => _editor.EditAnchors($"Center in {Target}", layout => AnchorEditing.CenterOps(layout.Document, Id, Target));

    [RelayCommand]
    private void Reset() => _editor.EditAnchors("Reset anchors", layout => AnchorEditing.ResetOps(layout, Id));

    internal string CurrentTarget => Target;
}

/// <summary>One side in the Anchors section: whether it is anchored, to which line, and its margin.</summary>
public sealed partial class AnchorSideViewModel(AnchorEditorViewModel owner, AnchorSide side, Anchor? anchor, double? margin) : ObservableObject
{
    public string Label => side.Label();
    public AnchorSide Side => side;
    public Anchor? Anchor => anchor;

    public bool IsAnchored
    {
        get => anchor is not null;
        set
        {
            if (value == (anchor is not null))
                return;
            owner.SetSide(side, value ? new Anchor(owner.CurrentTarget, side.DefaultLine(owner.CurrentTarget)) : null);
        }
    }

    /// <summary>The lines of a target this side can attach to.</summary>
    public IReadOnlyList<string> Lines => side.Lines().Select(l => l.QmlName()).ToList();

    public string? Line
    {
        get => anchor?.Line.QmlName();
        set
        {
            if (anchor is not null && value is not null && AnchorEditing.SideNamed(value) is { } line && line != anchor.Line)
                owner.SetSide(side, anchor with { Line = line });
        }
    }

    public string TargetName => anchor?.Target ?? "";

    public string MarginText
    {
        get => margin is { } m ? PropValue.FormatNumber(m) : "";
        set
        {
            var text = value.Trim();
            double? parsed = text.Length == 0 ? null
                : double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : margin;
            if (parsed != margin)
                owner.SetMargin(side, parsed);
        }
    }
}
