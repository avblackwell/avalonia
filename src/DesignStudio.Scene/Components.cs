using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene;

/// <summary>
/// Project components: QML files whose name is a type, such as <c>Header.qml</c>, used as items in the
/// other files of their folder. An instance is an item of type <c>Header</c> with the properties of the
/// component's root type, whose defaults are the values the file sets, plus the root's own
/// <c>property</c> declarations.
/// </summary>
public static partial class Components
{
    /// <summary>The group the Components library lists them under.</summary>
    public const string Group = "My Components";

    /// <summary>Properties that place an instance in its parent; each instance has its own.</summary>
    private static bool IsPlacement(string name) =>
        name is "x" or "y" or "z" || name.StartsWith("anchors.", StringComparison.Ordinal) || name.StartsWith("Layout.", StringComparison.Ordinal);

    /// <summary>Whether <paramref name="name"/> can be a component's type: a capital letter, then letters, digits and <c>_</c>.</summary>
    public static bool IsComponentName(string name) =>
        name.Length > 0 && char.IsAsciiLetterUpper(name[0]) && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>The type component <paramref name="name"/> defined by <paramref name="file"/> has.</summary>
    public static TypeInfo ComponentType(string name, SceneDocument file, string module = "")
    {
        var root = file.Root;
        var baseType = file.Types.Get(root.TypeName) ?? file.Types.Get("Item")!;
        var layout = new SceneLayout(file);
        var size = layout.Geometry(root.Id);
        var props = new List<PropSpec>();
        foreach (var spec in baseType.Props)
        {
            var def = spec.Default;
            if (spec.Name is "width")
                def = new PropValue.Number(size.Width);
            else if (spec.Name is "height")
                def = new PropValue.Number(size.Height);
            else if (!IsPlacement(spec.Name) && root.Props.TryGetValue(spec.Name, out var value) && !value.IsBinding)
                def = value;
            props.Add(spec with { Default = def });
        }
        foreach (var custom in root.Custom)
        {
            if (props.Any(p => p.Name == custom.Name))
                continue;
            if (custom.Type == "alias")
            {
                if (AliasTarget(file, custom.Name) is not var (target, prop) || file.TypeOf(target)?.Prop(prop) is not { } aliased)
                    continue;
                var current = ToValue(aliased.Kind, layout.Get(target, prop)) ?? aliased.Default;
                props.Add(new PropSpec(custom.Name, custom.Name, "Component", aliased.Kind, current));
                continue;
            }
            PropKind? kind = custom.Type switch
            {
                "bool" => PropKind.Bool,
                "int" => PropKind.Int,
                "real" or "double" => PropKind.Number,
                "string" => PropKind.String,
                "color" => PropKind.Color,
                "url" => PropKind.Url,
                _ => null,
            };
            if (kind is null)
                continue;
            var def = ToValue(kind, layout.Get(root.Id, custom.Name)) ?? Default(kind);
            props.Add(new PropSpec(custom.Name, custom.Name, "Component", kind, def));
        }
        // Items dropped on an instance go next to it, as with controls.
        return new TypeInfo(name, module, Container: false, Visual: baseType.Visual, Group, props);
    }

    private static PropValue Default(PropKind kind) => kind switch
    {
        PropKind.BoolKind => new PropValue.Bool(false),
        PropKind.IntKind => new PropValue.Int(0),
        PropKind.NumberKind => new PropValue.Number(0),
        PropKind.ColorKind => new PropValue.Color(new Rgba(0, 0, 0, 1)),
        PropKind.UrlKind => new PropValue.Url(""),
        _ => new PropValue.String(""),
    };

    /// <summary>A value the layout computed, as a property value of <paramref name="kind"/>.</summary>
    public static PropValue? ToValue(PropKind kind, object? value) => (kind, value) switch
    {
        (_, null) => null,
        (PropKind.BoolKind, bool b) => new PropValue.Bool(b),
        (PropKind.IntKind, double d) => new PropValue.Int((long)d),
        (PropKind.NumberKind, double d) => new PropValue.Number(d),
        (PropKind.ColorKind, Rgba c) => new PropValue.Color(c),
        (PropKind.ColorKind, string s) when Rgba.Parse(s) is { } c => new PropValue.Color(c),
        (PropKind.UrlKind, string s) => new PropValue.Url(s),
        (PropKind.EnumKind, string s) => new PropValue.Enum(s),
        (PropKind.StringKind, string s) => new PropValue.String(s),
        (PropKind.StringKind, var v) => new PropValue.String(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? ""),
        _ => null,
    };

    /// <summary>What the root's <c>property alias name: target.prop</c> stands for: the item and its property.</summary>
    public static (ItemId Item, string Prop)? AliasTarget(SceneDocument file, string name)
    {
        var custom = file.Root.Custom.FirstOrDefault(c => c.Name == name && c.Type == "alias");
        var source = custom?.Value?.Trim();
        var dot = source?.IndexOf('.') ?? -1;
        if (source is null || dot < 1)
            return null;
        var (target, prop) = (source[..dot], source[(dot + 1)..]);
        var item = target == file.Root.Name ? file.Root : file.FindByName(target);
        return item is null ? null : (item.Id, prop);
    }

    /// <summary>
    /// <paramref name="baseTypes"/> with the components in <paramref name="dir"/>: every <c>.qml</c> file there
    /// whose name is a type (<c>Form.ui.qml</c> is used as <c>Form</c>). Components that use others are read once
    /// those are known. Files that do not read are left out, and so is <paramref name="skip"/>, the file that will
    /// use them, since a component cannot hold itself.
    /// </summary>
    public static TypeRegistry ProjectTypes(string? dir, TypeRegistry baseTypes, string? skip = null)
    {
        var types = baseTypes.Clone();
        if (dir is null || !Directory.Exists(dir))
            return types;
        var pending = new List<PendingComponent>();
        foreach (var path in Directory.EnumerateFiles(dir, "*.qml").Order(StringComparer.Ordinal))
        {
            var stem = TypeNameOf(path);
            if (!IsComponentName(stem) || baseTypes.Get(stem) is not null || stem == skip || pending.Any(p => p.Name == stem))
                continue;
            if (Read(path) is { } text)
                pending.Add(new PendingComponent(stem, text, path, ""));
        }
        ReadComponents(types, pending);
        return types;
    }

    /// <summary>The type a file defines: its name without <c>.qml</c> or <c>.ui.qml</c>.</summary>
    public static string TypeNameOf(string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);
        return stem.EndsWith(".ui", StringComparison.Ordinal) ? stem[..^3] : stem;
    }

    public static string? Read(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal sealed record PendingComponent(string Name, string Text, string Path, string Module);

    /// <summary>Registers components. Each pass reads the files whose types are now known; files that use each
    /// other read together, and files that do not read are left out.</summary>
    internal static void ReadComponents(TypeRegistry types, List<PendingComponent> pending)
    {
        while (pending.Count > 0)
        {
            var before = pending.Count;
            var names = pending.Select(p => p.Name).ToList();
            var ready = pending.Where(p => !names.Any(n => n != p.Name && UsesType(p.Text, n))).ToList();
            if (ready.Count == 0)
                ready = pending.ToList();
            foreach (var entry in ready)
            {
                pending.Remove(entry);
                SceneDocument file;
                try
                {
                    file = QmlReader.Load(entry.Text, types);
                }
                catch (Exception e) when (e is QmlSyntaxException or QmlLoadException)
                {
                    continue;
                }
                types.RegisterComponent(ComponentType(entry.Name, file, entry.Module), entry.Text, entry.Path);
            }
            if (pending.Count == before)
                break;
        }
    }

    /// <summary>Whether QML <paramref name="text"/> makes an object of type <paramref name="name"/>.</summary>
    private static bool UsesType(string text, string name)
    {
        for (var at = text.IndexOf(name, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + 1, StringComparison.Ordinal))
        {
            var before = at > 0 ? text[at - 1] : ' ';
            if (char.IsAsciiLetterOrDigit(before) || before is '_' or '.')
                continue;
            if (text.AsSpan(at + name.Length).TrimStart().StartsWith("{"))
                return true;
        }
        return false;
    }

    /// <summary>The folder of the project <paramref name="dir"/> belongs to: the nearest of it and up to four
    /// parents holding a <c>.qmlproject</c> file, else the nearest whose CMakeLists.txt starts a CMake
    /// <c>project(...)</c>, so modules in sibling folders are found; or null.</summary>
    public static string? ProjectRoot(string dir)
    {
        var folders = new List<DirectoryInfo>();
        for (var current = new DirectoryInfo(dir); folders.Count < 5 && current is not null; current = current.Parent)
            folders.Add(current);
        try
        {
            if (folders.FirstOrDefault(f => f.Exists && f.EnumerateFiles("*.qmlproject").Any()) is { } project)
                return project.FullName;
            return folders.FirstOrDefault(f => Read(Path.Combine(f.FullName, "CMakeLists.txt")) is { } text
                && text.Split('\n').Any(l => l.TrimStart().StartsWith("project(", StringComparison.OrdinalIgnoreCase)))?.FullName;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
