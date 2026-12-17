using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using DesignStudio.Studio.Services;

namespace DesignStudio.Studio.Views;

/// <summary>
/// Reads and sets where the window's views sit. The window declares its docks once; a workspace moves the
/// views among the five groups, hides empty groups and sets their sizes, and views that were floated or
/// pinned come back into their group.
/// </summary>
public sealed class DockLayouts
{
    private readonly IRootDock _root;
    private readonly IFactory _factory;
    private readonly Dictionary<string, IDock> _groups = new();
    private readonly Dictionary<string, IDockable> _views = new();
    private readonly IDock _main, _left, _center;
    private readonly IDockable _leftSplitter, _mainLeftSplitter, _centerSplitter, _mainRightSplitter;

    private DockLayouts(IRootDock root, IFactory factory)
    {
        _root = root;
        _factory = factory;
        _main = (IDock)Find(root, "MainLayout")!;
        _left = (IDock)Find(root, "LeftArea")!;
        _center = (IDock)Find(root, "CenterArea")!;
        foreach (var id in WorkspaceLayout.GroupIds)
            _groups[id] = (IDock)Find(root, id)!;
        foreach (var id in WorkspaceLayout.AllViews)
            _views[id] = Find(root, id)!;
        _leftSplitter = _left.VisibleDockables!.OfType<IProportionalDockSplitter>().First();
        _centerSplitter = _center.VisibleDockables!.OfType<IProportionalDockSplitter>().First();
        var splitters = _main.VisibleDockables!.OfType<IProportionalDockSplitter>().ToList();
        (_mainLeftSplitter, _mainRightSplitter) = (splitters[0], splitters[1]);
    }

    /// <summary>The window's docks, or null if its layout is not the one this expects.</summary>
    public static DockLayouts? Attach(DockControl control)
    {
        if (control.Layout is not IRootDock root || control.Factory is not { } factory)
            return null;
        var ids = WorkspaceLayout.GroupIds.Concat(WorkspaceLayout.AllViews).Concat(["MainLayout", "LeftArea", "CenterArea"]);
        return ids.All(id => Find(root, id) is not null) ? new DockLayouts(root, factory) : null;
    }

    private static IDockable? Find(IDockable dockable, string id)
    {
        if (dockable.Id == id)
            return dockable;
        if (dockable is IDock dock && dock.VisibleDockables is { } children)
            foreach (var child in children)
                if (Find(child, id) is { } found)
                    return found;
        return null;
    }

    /// <summary>Where the views sit now. Views that are floating or pinned count in the group they came from.</summary>
    public WorkspaceLayout Capture()
    {
        var groups = new Dictionary<string, DockGroup>();
        foreach (var (id, group) in _groups)
        {
            var views = (group.VisibleDockables ?? []).Select(v => v.Id).Where(WorkspaceLayout.AllViews.Contains).ToList();
            groups[id] = new DockGroup(views, group.ActiveDockable?.Id, Visible(group) ? group.Proportion : 0.5);
        }
        foreach (var (id, view) in _views)
            if (!groups.Values.Any(g => g.Views.Contains(id)) && (view.OriginalOwner ?? view.Owner)?.Id is { } owner && groups.TryGetValue(owner, out var home))
                groups[owner] = home with { Views = [.. home.Views, id] };
        return new WorkspaceLayout(groups, Visible(_left) ? _left.Proportion : 0.21, _groups["PropertiesDock"].Proportion).Normalized();
    }

    private bool Visible(IDockable dock) =>
        dock.Owner is IDock owner && owner.VisibleDockables?.Contains(dock) == true;

    /// <summary>Brings a view to the front of its group.</summary>
    public void Show(string id)
    {
        if (_views.TryGetValue(id, out var view) && view.Owner is IDock)
            _factory.SetActiveDockable(view);
    }

    private readonly Dictionary<IDockable, (bool Drag, bool Float, bool Pin, bool Close, bool Drop)> _unlocked = new();
    private readonly Dictionary<IProportionalDockSplitter, bool> _unlockedSplitters = new();

    /// <summary>Whether the layout is locked: views can't be dragged, floated, pinned or closed, and the
    /// splitters between groups don't move.</summary>
    public bool Locked { get; private set; }

    public void SetLocked(bool locked)
    {
        if (locked == Locked)
            return;
        Locked = locked;
        var dockables = _views.Values.Concat(_groups.Values).Concat([_main, _left, _center]);
        var splitters = new[] { _leftSplitter, _centerSplitter, _mainLeftSplitter, _mainRightSplitter }.OfType<IProportionalDockSplitter>();
        if (locked)
        {
            foreach (var d in dockables)
            {
                _unlocked[d] = (d.CanDrag, d.CanFloat, d.CanPin, d.CanClose, d.CanDrop);
                (d.CanDrag, d.CanFloat, d.CanPin, d.CanClose, d.CanDrop) = (false, false, false, false, false);
            }
            foreach (var s in splitters)
            {
                _unlockedSplitters[s] = s.CanResize;
                s.CanResize = false;
            }
        }
        else
        {
            foreach (var (d, was) in _unlocked)
                (d.CanDrag, d.CanFloat, d.CanPin, d.CanClose, d.CanDrop) = was;
            foreach (var (s, was) in _unlockedSplitters)
                s.CanResize = was;
            _unlocked.Clear();
            _unlockedSplitters.Clear();
        }
    }

    /// <summary>Puts the views where <paramref name="layout"/> says.</summary>
    public void Apply(WorkspaceLayout layout)
    {
        layout = layout.Normalized();
        // Floating windows and pinned or hidden views first come back.
        foreach (var window in (_root.Windows ?? []).ToList())
            _factory.RemoveWindow(window);
        foreach (var list in new[] { _root.HiddenDockables, _root.LeftPinnedDockables, _root.RightPinnedDockables, _root.TopPinnedDockables, _root.BottomPinnedDockables })
            foreach (var view in _views.Values)
                list?.Remove(view);
        foreach (var view in _views.Values)
            if (view.Owner is IDock owner)
                owner.VisibleDockables?.Remove(view);

        foreach (var (id, group) in _groups)
        {
            var spec = layout.Groups[id];
            group.VisibleDockables ??= _factory.CreateList<IDockable>();
            group.VisibleDockables.Clear();
            foreach (var viewId in spec.Views)
            {
                var view = _views[viewId];
                group.VisibleDockables.Add(view);
                view.Owner = group;
                view.OriginalOwner = null;
            }
            group.ActiveDockable = spec.Active is { } active && _views.TryGetValue(active, out var front) ? front : group.VisibleDockables.FirstOrDefault();
            group.Proportion = spec.Proportion > 0 ? spec.Proportion : 0.5;
        }

        bool Shown(string id) => layout.Groups[id].Views.Count > 0;
        Rebuild(_left, Shown("NavigatorDock") ? _groups["NavigatorDock"] : null, _leftSplitter, Shown("LibraryDock") ? _groups["LibraryDock"] : null);
        Rebuild(_center, Shown("ViewsDock") ? _groups["ViewsDock"] : null, _centerSplitter, Shown("StatesDock") ? _groups["StatesDock"] : null);
        _left.Proportion = layout.LeftWidth;
        _groups["PropertiesDock"].Proportion = layout.RightWidth;
        var main = new List<IDockable>();
        if (_left.VisibleDockables!.Count > 0)
            main.AddRange([_left, _mainLeftSplitter]);
        main.Add(_center);
        if (Shown("PropertiesDock"))
            main.AddRange([_mainRightSplitter, _groups["PropertiesDock"]]);
        _main.VisibleDockables!.Clear();
        foreach (var dockable in main)
            _main.VisibleDockables.Add(dockable);
        _factory.InitLayout(_root);
    }

    private static void Rebuild(IDock area, IDockable? first, IDockable splitter, IDockable? second)
    {
        area.VisibleDockables!.Clear();
        if (first is not null)
            area.VisibleDockables.Add(first);
        if (first is not null && second is not null)
            area.VisibleDockables.Add(splitter);
        if (second is not null)
            area.VisibleDockables.Add(second);
    }
}
