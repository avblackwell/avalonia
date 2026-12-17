using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;
using DesignStudio.Scene.Projects;
using ControlStyles_ = DesignStudio.Scene.Projects.ControlStyles;

namespace DesignStudio.Studio.ViewModels;

/// <summary>Projects: New Project and New File, the project's components and the Assets view.</summary>
public sealed partial class EditorViewModel
{
    private List<Asset> _allAssets = [];

    /// <summary>The types a file at <paramref name="path"/> can use: the built-in ones, the components in its folder and
    /// the project modules it imports, with the project's singletons.</summary>
    public static TypeRegistry TypesFor(string path) => Modules.FileTypes(path, TypeRegistry.Builtin);

    /// <summary>The folder the Assets view lists: the project's, else the open file's.</summary>
    public string? AssetRoot => BaseDirectory is { } dir ? Scene.Components.ProjectRoot(dir) ?? dir : null;

    private void RefreshComponents()
    {
        Components.Clear();
        foreach (var group in Document.Types.Types.GroupBy(t => t.Category))
            Components.Add(new ComponentGroup(group.Key, group.Select(t => new ComponentEntry(t.Name, t.Module.Length == 0 ? "Project component" : t.Module)).ToList()));
    }

    // ---- Controls style ----

    /// <summary>The Qt Quick Controls style the canvas draws controls in: the project's <c>qtquickcontrols2.conf</c>.</summary>
    [ObservableProperty]
    public partial ControlStyle ControlStyle { get; private set; }

    public ObservableCollection<ControlStyleChoice> ControlStyles { get; } = [];

    partial void OnControlStyleChanged(ControlStyle value) => RefreshStyleChoices();

    private void RefreshStyleChoices()
    {
        ControlStyles.Clear();
        foreach (var style in Enum.GetValues<ControlStyle>())
            ControlStyles.Add(new ControlStyleChoice(style, style == ControlStyle));
    }

    private void RefreshControlStyle()
    {
        ControlStyle = ControlStyles_.StyleFor(BaseDirectory);
        if (ControlStyles.Count == 0)
            RefreshStyleChoices();
    }

    /// <summary>Draws controls in <paramref name="style"/> and saves it to the project's <c>qtquickcontrols2.conf</c>
    /// (beside the file when there is none), as Qt Design Studio does.</summary>
    [RelayCommand]
    public void SetControlStyle(ControlStyle style)
    {
        ControlStyle = style;
        if (BaseDirectory is not { } dir)
            return;
        var conf = ControlStyles_.FindConf(dir) ?? Path.Combine(Scene.Components.ProjectRoot(dir) ?? dir, ControlStyles_.ConfFile);
        try
        {
            var text = File.Exists(conf) ? File.ReadAllText(conf) : "";
            File.WriteAllText(conf, ControlStyles_.WriteStyle(text, style));
            Status = $"Controls use the {style} style";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"Could not save the style: {e.Message}";
        }
    }

    // ---- Assets ----

    public ObservableCollection<AssetViewModel> Assets { get; } = [];

    [ObservableProperty]
    public partial string AssetFilter { get; set; } = "";

    partial void OnAssetFilterChanged(string value) => ShowAssets();

    [RelayCommand]
    public void RefreshAssets()
    {
        _allAssets = AssetRoot is { } root ? Scene.Projects.Assets.Scan(root, FilePath) : [];
        ShowAssets();
    }

    private void ShowAssets()
    {
        Assets.Clear();
        foreach (var asset in _allAssets.Where(a => Scene.Projects.Assets.Matches(a, AssetFilter)))
            Assets.Add(new AssetViewModel(asset));
    }

    /// <summary>Adds what an asset makes: an Image for a picture, an instance for a component in the open file's folder.</summary>
    [RelayCommand]
    public void AddAsset(AssetViewModel asset)
    {
        if (asset.Asset.Kind == AssetKind.Qml)
        {
            var type = Path.GetFileNameWithoutExtension(asset.Asset.Path).Replace(".ui", "", StringComparison.Ordinal);
            if (Document.Types.IsComponent(type))
                AddItem(type);
            else
                Status = $"{type} is not a component of this file's folder";
            return;
        }
        if (asset.Asset.Kind != AssetKind.Image || BaseDirectory is not { } dir)
        {
            Status = $"{asset.Asset.FileName} cannot be added to the scene";
            return;
        }
        var source = Path.GetRelativePath(dir, asset.Asset.Path).Replace('\\', '/');
        var target = Selection.Count > 0 ? Document[Selection[0]] : Document.Root;
        var parent = Document.Types.Get(target.TypeName)?.Container == true ? target : Document[target.Parent ?? Document.RootId];
        var item = new Item("Image", Document.UniqueName(Templates.ValidName(Path.GetFileNameWithoutExtension(source)) ? Path.GetFileNameWithoutExtension(source) : "image"));
        var (w, h) = asset.Asset.Size ?? (100, 100);
        item.With("width", new PropValue.Number(w)).With("height", new PropValue.Number(h))
            .With("source", new PropValue.Url(source))
            .With("fillMode", new PropValue.Enum("PreserveAspectFit"));
        Edit($"Add {asset.Asset.FileName}", [new Op.InsertItem(Subtree.Single(item), parent.Id, parent.Children.Count)], [item.Id]);
    }

    /// <summary>Copies files into the project's asset folders.</summary>
    [RelayCommand]
    private async Task ImportAssets()
    {
        if (Dialogs is null || AssetRoot is not { } root)
        {
            Status = "Save the file first: assets are copied next to it";
            return;
        }
        var files = await Dialogs.PickFilesAsync();
        if (files.Count == 0)
            return;
        try
        {
            var imported = Scene.Projects.Assets.Import(root, files);
            RefreshAssets();
            Status = imported.Count == 1 ? $"Added {imported[0].Relative}" : $"Added {imported.Count} files";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Status = $"Could not add the files: {e.Message}";
        }
    }

    // ---- New Project and New File ----

    [RelayCommand]
    private async Task NewProject()
    {
        if (Dialogs is null || await Dialogs.NewProjectAsync(ProjectPreset.Empty) is not { } spec)
            return;
        CreateProject(spec);
    }

    public void CreateProject(ProjectSpec spec)
    {
        try
        {
            var main = Templates.CreateProject(spec);
            OpenPath(main);
            Status = $"Created {spec.Name}";
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Status = e.Message;
        }
    }

    [RelayCommand]
    private async Task NewFile()
    {
        if (Templates.NewFileFolder(FilePath) is not { } folder)
        {
            Status = "Save the file first: new files go next to it";
            return;
        }
        if (Dialogs is null || await Dialogs.NewFileAsync() is not var (template, name))
            return;
        CreateFile(template, name, folder);
    }

    public void CreateFile(FileTemplate template, string name, string folder)
    {
        try
        {
            var path = FileTemplates.CreateFile(template, name, folder);
            if (template.Opens() && !History.IsDirty)
                OpenPath(path);
            else
            {
                // The open file can use the new component right away.
                if (FilePath is { } current && !History.IsDirty)
                    OpenPath(current);
                RefreshAssets();
            }
            Status = $"Created {Path.GetFileName(path)}";
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Status = e.Message;
        }
    }
}
