using System.Text.Json;

namespace DesignStudio.Studio.Services;

/// <summary>One group of tabbed views: the views it holds (by id), the one in front, and its share of its area.</summary>
public sealed record DockGroup(IReadOnlyList<string> Views, string? Active, double Proportion);

/// <summary>
/// Where every view sits. The window has five groups: <c>NavigatorDock</c> and <c>LibraryDock</c> on the left,
/// <c>ViewsDock</c> in the middle with <c>StatesDock</c> below it, and <c>PropertiesDock</c> on the right. A group
/// with no views is hidden.
/// </summary>
public sealed record WorkspaceLayout(IReadOnlyDictionary<string, DockGroup> Groups, double LeftWidth, double RightWidth)
{
    public static readonly IReadOnlyList<string> GroupIds = ["NavigatorDock", "LibraryDock", "ViewsDock", "StatesDock", "PropertiesDock"];

    /// <summary>Every view the window has.</summary>
    public static readonly IReadOnlyList<string> AllViews =
    [
        "Navigator", "Components", "Assets", "Canvas2D", "Code", "Output", "States", "Transitions", "Timeline",
        "Curves", "Connections", "Issues", "Translations", "DesignTokens", "Debugger", "Performance", "Properties",
    ];

    public static WorkspaceLayout Preset(string name)
    {
        static DockGroup G(double proportion, string? active, params string[] views) => new(views, active ?? views.FirstOrDefault(), proportion);
        Dictionary<string, DockGroup> groups = name switch
        {
            "Animation" => new()
            {
                ["NavigatorDock"] = G(1, null, "Navigator", "Components", "Assets"),
                ["LibraryDock"] = G(0, null),
                ["ViewsDock"] = G(0.55, "Canvas2D", "Canvas2D", "Code", "Output"),
                ["StatesDock"] = G(0.45, "Timeline", "Timeline", "Curves", "Transitions", "States", "Connections", "Issues", "Translations", "DesignTokens", "Debugger", "Performance"),
                ["PropertiesDock"] = G(1, null, "Properties"),
            },
            "Code" => new()
            {
                ["NavigatorDock"] = G(0.5, null, "Navigator"),
                ["LibraryDock"] = G(0.5, null, "Components", "Assets"),
                ["ViewsDock"] = G(0.72, "Code", "Canvas2D", "Code"),
                ["StatesDock"] = G(0.28, "Issues", "Issues", "Output", "Connections", "States", "Transitions", "Timeline", "Curves", "Translations", "DesignTokens", "Debugger", "Performance"),
                ["PropertiesDock"] = G(1, null, "Properties"),
            },
            "Basic" => new()
            {
                ["NavigatorDock"] = G(1, null, "Navigator", "Components", "Assets"),
                ["LibraryDock"] = G(0, null),
                ["ViewsDock"] = G(1, "Canvas2D", "Canvas2D", "Code", "Output", "States", "Transitions", "Timeline", "Curves", "Connections", "Issues", "Translations", "DesignTokens", "Debugger", "Performance"),
                ["StatesDock"] = G(0, null),
                ["PropertiesDock"] = G(1, null, "Properties"),
            },
            _ => new()
            {
                ["NavigatorDock"] = G(0.5, null, "Navigator"),
                ["LibraryDock"] = G(0.5, null, "Components", "Assets"),
                ["ViewsDock"] = G(0.7, "Canvas2D", "Canvas2D", "Code", "Output"),
                ["StatesDock"] = G(0.3, "States", "States", "Transitions", "Timeline", "Curves", "Connections", "Issues", "Translations", "DesignTokens", "Debugger", "Performance"),
                ["PropertiesDock"] = G(1, null, "Properties"),
            },
        };
        return new WorkspaceLayout(groups, 0.21, 0.24);
    }

    /// <summary>The layout with every view in exactly one group: views it lacks join the views group, and
    /// unknown or repeated ones are dropped.</summary>
    public WorkspaceLayout Normalized()
    {
        var seen = new HashSet<string>();
        var groups = new Dictionary<string, DockGroup>();
        foreach (var id in GroupIds)
        {
            var group = Groups.GetValueOrDefault(id) ?? new DockGroup([], null, 0.5);
            var views = group.Views.Where(v => AllViews.Contains(v) && seen.Add(v)).ToList();
            groups[id] = group with { Views = views, Active = views.Contains(group.Active ?? "") ? group.Active : views.FirstOrDefault() };
        }
        var missing = AllViews.Where(v => !seen.Contains(v)).ToList();
        if (missing.Count > 0)
            groups["ViewsDock"] = groups["ViewsDock"] with { Views = [.. groups["ViewsDock"].Views, .. missing] };
        return this with { Groups = groups };
    }
}

/// <summary>A named layout. Built-in ones cannot be renamed or deleted; Reset returns any workspace to
/// <see cref="Original"/>.</summary>
public sealed record Workspace(string Name, WorkspaceLayout Layout, WorkspaceLayout Original, bool Builtin);

/// <summary>Saved workspaces: the built-in Design, Animation, Code and Basic layouts plus the user's own, kept
/// in <c>workspaces.json</c> in the app's settings folder. The last one used opens at the next start.</summary>
public sealed class Workspaces
{
    public static readonly IReadOnlyList<string> Presets = ["Design", "Animation", "Code", "Basic"];

    private readonly string? _path;
    private readonly List<Workspace> _list;

    public Workspaces(string? path)
    {
        _path = path;
        _list = Presets.Select(p => new Workspace(p, WorkspaceLayout.Preset(p), WorkspaceLayout.Preset(p), true)).ToList();
        Load();
    }

    public static string? DefaultPath()
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, "DesignStudio", "workspaces.json");
    }

    public IReadOnlyList<Workspace> List => _list;
    public int CurrentIndex { get; private set; }
    public Workspace Current => _list[CurrentIndex];

    /// <summary>When set, views can't be moved, floated, resized or closed. Kept with the workspaces.</summary>
    public bool Locked { get; private set; }

    public void SetLocked(bool locked)
    {
        Locked = locked;
        Save();
    }

    public void Switch(int index)
    {
        if (index >= 0 && index < _list.Count)
            CurrentIndex = index;
        Save();
    }

    /// <summary>Keeps the layout the window shows now in the current workspace.</summary>
    public void Update(WorkspaceLayout layout)
    {
        _list[CurrentIndex] = Current with { Layout = layout.Normalized() };
        Save();
    }

    public string UniqueName(string name)
    {
        var candidate = name;
        for (var n = 2; _list.Any(w => w.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase)); n++)
            candidate = $"{name} {n}";
        return candidate;
    }

    /// <summary>A new workspace holding <paramref name="layout"/>, made current.</summary>
    public int Create(string name, WorkspaceLayout layout)
    {
        var normalized = layout.Normalized();
        _list.Add(new Workspace(UniqueName(name.Trim().Length > 0 ? name.Trim() : "Workspace"), normalized, normalized, false));
        CurrentIndex = _list.Count - 1;
        Save();
        return CurrentIndex;
    }

    /// <summary>A new workspace of the user's after the others, without switching to it.</summary>
    public int Add(string name, WorkspaceLayout layout)
    {
        var normalized = layout.Normalized();
        _list.Add(new Workspace(UniqueName(name.Trim().Length > 0 ? name.Trim() : "Workspace"), normalized, normalized, false));
        Save();
        return _list.Count - 1;
    }

    /// <summary>A copy of a workspace, as the user's own, named "... copy".</summary>
    public int Duplicate(int index) =>
        index < 0 || index >= _list.Count ? -1 : Add($"{_list[index].Name} copy", _list[index].Layout);

    private sealed record ExportedWorkspace(string Name, WorkspaceLayout Layout);

    /// <summary>Writes a workspace to a file another editor can import.</summary>
    public void Export(int index, string path)
    {
        var workspace = _list[index];
        File.WriteAllText(path, JsonSerializer.Serialize(new ExportedWorkspace(workspace.Name, workspace.Layout), Options));
    }

    /// <summary>Adds the workspace a file holds, renamed if the name is taken; throws
    /// <see cref="InvalidDataException"/> when the file is not an exported workspace.</summary>
    public int Import(string path)
    {
        ExportedWorkspace? imported;
        try
        {
            imported = JsonSerializer.Deserialize<ExportedWorkspace>(File.ReadAllText(path), Options);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"{Path.GetFileName(path)} is not a workspace: {e.Message}", e);
        }
        if (imported is not { Layout.Groups: { Count: > 0 } } || string.IsNullOrWhiteSpace(imported.Name))
            throw new InvalidDataException($"{Path.GetFileName(path)} is not a workspace.");
        return Add(imported.Name, imported.Layout);
    }

    public bool Rename(int index, string name)
    {
        name = name.Trim();
        if (index < 0 || index >= _list.Count || _list[index].Builtin || name.Length == 0
            || _list.Where((_, i) => i != index).Any(w => w.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            return false;
        _list[index] = _list[index] with { Name = name };
        Save();
        return true;
    }

    public bool Delete(int index)
    {
        if (index < 0 || index >= _list.Count || _list[index].Builtin)
            return false;
        _list.RemoveAt(index);
        if (CurrentIndex >= index)
            CurrentIndex = Math.Max(0, CurrentIndex - 1);
        Save();
        return true;
    }

    public void Reset(int index)
    {
        if (index < 0 || index >= _list.Count)
            return;
        _list[index] = _list[index] with { Layout = _list[index].Original };
        Save();
    }

    private sealed record FileContent(List<Workspace> Workspaces, string Current, bool Locked = false);

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private void Load()
    {
        if (_path is null || !File.Exists(_path))
            return;
        try
        {
            var content = JsonSerializer.Deserialize<FileContent>(File.ReadAllText(_path), Options);
            if (content is null)
                return;
            foreach (var saved in content.Workspaces)
            {
                var workspace = saved with { Layout = saved.Layout.Normalized(), Original = saved.Original.Normalized() };
                var builtin = _list.FindIndex(w => w.Builtin && w.Name == workspace.Name);
                if (builtin >= 0)
                    _list[builtin] = _list[builtin] with { Layout = workspace.Layout };
                else if (!workspace.Builtin)
                    _list.Add(workspace with { Name = UniqueName(workspace.Name) });
            }
            CurrentIndex = Math.Max(0, _list.FindIndex(w => w.Name == content.Current));
            Locked = content.Locked;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // A damaged file leaves the built-in workspaces.
        }
    }

    public void Save()
    {
        if (_path is null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(new FileContent(_list, Current.Name, Locked), Options));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
