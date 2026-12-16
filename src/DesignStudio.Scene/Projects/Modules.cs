using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Projects;

/// <summary>A QML singleton, such as a project's <c>Constants</c>: its properties as source text, in order.</summary>
/// <param name="File">The parsed file it was read from, so simulated data can run its timers and functions.</param>
/// <param name="Path">The file's path, which its <c>import "x.js" as X</c> lines are relative to.</param>
public sealed record Singleton(string Name, IReadOnlyList<(string Prop, string Source)> Properties, QmlFile? File = null, string? Path = null);

/// <summary>A QML module in the project: the name its <c>qmldir</c> declares and the component files it lists.</summary>
public sealed record QmlModule(string Name, IReadOnlyList<(string Type, string Path)> Components, IReadOnlyList<(string Type, string Path)> Singletons);

/// <summary>The project's QML modules and singletons, read from its <c>qmldir</c> files.</summary>
public static class Modules
{
    private const int MaxDepth = 6;

    /// <summary>The module a <c>qmldir</c> declares with its <c>module</c> line.</summary>
    public static string? QmldirModule(string text) => Lines(text)
        .Where(w => w.Length >= 2 && w[0] == "module").Select(w => w[1]).FirstOrDefault();

    /// <summary>The component types a <c>qmldir</c> lists, as <c>Header 1.0 Header.qml</c>.</summary>
    public static IEnumerable<(string Type, string File)> QmldirTypes(string text) => Lines(text)
        .Where(w => w.Length is 2 or 3 && Components.IsComponentName(w[0]) && w[^1].EndsWith(".qml", StringComparison.Ordinal))
        .Select(w => (w[0], w[^1]));

    /// <summary>The singletons a <c>qmldir</c> lists, as <c>singleton Constants 1.0 Constants.qml</c>.</summary>
    public static IEnumerable<(string Type, string File)> QmldirSingletons(string text) => Lines(text)
        .Where(w => w.Length is 3 or 4 && w[0] == "singleton" && w[^1].EndsWith(".qml", StringComparison.Ordinal))
        .Select(w => (w[1], w[^1]));

    private static IEnumerable<string[]> Lines(string text) =>
        text.Split('\n').Select(l => l.Split((char[])[' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The QML modules of the project <paramref name="dir"/> belongs to: each <c>qmldir</c> under the
    /// project folder (or <paramref name="dir"/> when there is no project), with the files it lists.</summary>
    public static List<QmlModule> ProjectModules(string dir)
    {
        var root = Components.ProjectRoot(dir) ?? dir;
        var output = new List<QmlModule>();
        var stack = new Stack<(string Folder, int Depth)>([(root, 0)]);
        while (stack.Count > 0)
        {
            var (folder, depth) = stack.Pop();
            string[] subs;
            try
            {
                subs = Directory.GetDirectories(folder);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            if (depth < MaxDepth)
                foreach (var sub in subs.Where(s => !Path.GetFileName(s).StartsWith('.') && !Path.GetFileName(s).StartsWith("build", StringComparison.Ordinal)))
                    stack.Push((sub, depth + 1));
            var qmldir = Path.Combine(folder, "qmldir");
            // A CMake project's module has its qmldir made at build time: its qt_add_qml_module names it.
            if (!File.Exists(qmldir) && Components.Read(Path.Combine(folder, "CMakeLists.txt")) is { } cmake
                && CMakeModuleUri(cmake) is { } uri)
            {
                var files = CMakeQmlFiles(cmake).Select(f => Path.Combine(folder, f))
                    .Concat(Directory.EnumerateFiles(folder, "*.qml").Order(StringComparer.Ordinal))
                    .Where(File.Exists)
                    .Select(f => (Type: Components.TypeNameOf(f), Path: f))
                    .Where(f => Components.IsComponentName(f.Type))
                    .DistinctBy(f => f.Type)
                    .OrderBy(f => f.Type, StringComparer.Ordinal)
                    .ToList();
                output.Add(new QmlModule(uri, files, []));
                continue;
            }
            if (!File.Exists(qmldir) || Components.Read(qmldir) is not { } text || QmldirModule(text) is not { } module)
                continue;
            List<(string, string)> Existing(IEnumerable<(string Type, string File)> entries) => entries
                .Select(e => (e.Type, Path.Combine(folder, e.File))).Where(e => File.Exists(e.Item2)).ToList();
            output.Add(new QmlModule(module, Existing(QmldirTypes(text)), Existing(QmldirSingletons(text))));
        }
        return output.OrderBy(m => m.Name, StringComparer.Ordinal).ToList();
    }

    private static string? AddQmlModuleArgs(string text)
    {
        var call = text.IndexOf("add_qml_module(", StringComparison.Ordinal);
        if (call < 0)
            return null;
        var args = text[call..];
        var end = args.IndexOf(')');
        return end < 0 ? args : args[..end];
    }

    private static IEnumerable<string> CMakeWords(string args) =>
        args.Split((char[])[' ', '\t', '\r', '\n', '('], StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('"'));

    /// <summary>The <c>URI</c> of a <c>qt_add_qml_module(...)</c> (or <c>qt6_add_qml_module</c>) call in a
    /// CMakeLists.txt, if it has one.</summary>
    public static string? CMakeModuleUri(string text)
    {
        if (AddQmlModuleArgs(text) is not { } args)
            return null;
        var words = CMakeWords(args).Where(w => !w.StartsWith('#')).ToList();
        var at = words.IndexOf("URI");
        var uri = at >= 0 && at + 1 < words.Count ? words[at + 1] : "";
        return uri.Length > 0 && !uri.Contains('$') ? uri : null;
    }

    /// <summary>The <c>.qml</c> files a <c>qt_add_qml_module(...)</c> call lists under <c>QML_FILES</c>, as paths from
    /// its folder, such as <c>components/Navbar.ui.qml</c>.</summary>
    public static List<string> CMakeQmlFiles(string text)
    {
        if (AddQmlModuleArgs(text) is not { } args)
            return [];
        return CMakeWords(args)
            .SkipWhile(w => w != "QML_FILES").Skip(1)
            .TakeWhile(w => !w.All(c => char.IsAsciiLetterUpper(c) || c == '_'))
            .Where(w => w.EndsWith(".qml", StringComparison.Ordinal) && !w.Contains('$'))
            .ToList();
    }

    /// <summary>The singletons the project's modules list, with their properties' source text. Read without running
    /// code: bindings evaluate them.</summary>
    public static List<Singleton> ProjectSingletons(IEnumerable<QmlModule> modules)
    {
        var output = new List<Singleton>();
        foreach (var (name, path) in modules.SelectMany(m => m.Singletons).OrderBy(s => s.Type, StringComparer.Ordinal))
        {
            if (output.Any(s => s.Name == name) || Components.Read(path) is not { } text)
                continue;
            QmlFile file;
            try
            {
                file = QmlParser.Parse(text);
            }
            catch (QmlSyntaxException)
            {
                continue;
            }
            var props = PlaceholderData.Properties(file.Root);
            output.Add(new Singleton(name, props, file, path));
        }
        return output;
    }

    /// <summary>The modules a file's header imports by name, such as <c>import Demo</c>, and the folders it imports by
    /// path, such as <c>import "controls"</c>.</summary>
    public static (List<string> Modules, List<string> Folders) Imports(string header)
    {
        var modules = new List<string>();
        var folders = new List<string>();
        foreach (var line in header.Split('\n').Select(l => l.Trim()))
        {
            if (!line.StartsWith("import ", StringComparison.Ordinal))
                continue;
            var rest = line[7..].Trim();
            if (rest.StartsWith('"') && rest.IndexOf('"', 1) is var end and > 1)
                folders.Add(rest[1..end]);
            else if (rest.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var module, ..])
                modules.Add(module.TrimEnd(';'));
        }
        return (modules, folders);
    }

    /// <summary>
    /// The types the file at <paramref name="path"/> can use: <paramref name="baseTypes"/>, the components in its
    /// folder, the components of the project modules it imports or belongs to, and those of folders it imports by
    /// path. Also sets the project's singletons, such as <c>Constants</c>.
    /// </summary>
    public static TypeRegistry FileTypes(string path, TypeRegistry baseTypes)
    {
        var full = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(full)!;
        var stem = Components.TypeNameOf(full);
        var types = Components.ProjectTypes(dir, baseTypes, stem);
        var modules = ProjectModules(dir);
        types.Singletons = ProjectSingletons(modules);
        types.Placeholders = PlaceholderData.For(full);
        types.Tokens = DesignTokens.LoadOrEmpty(Components.ProjectRoot(dir)).Resolve();
        string header;
        try
        {
            header = QmlParser.Parse(Components.Read(full) ?? "Item {}").Header;
        }
        catch (QmlSyntaxException)
        {
            header = "";
        }
        var (imported, folders) = Imports(header);
        var pending = new List<Components.PendingComponent>();
        void Add(string name, string file, string module)
        {
            if (types.Get(name) is not null || name == stem || Path.GetFullPath(file) == full || pending.Any(p => p.Name == name))
                return;
            if (Components.Read(file) is { } text)
                pending.Add(new Components.PendingComponent(name, text, file, module));
        }
        foreach (var module in modules)
        {
            // A module's own files use each other without an import.
            if (imported.Contains(module.Name) || module.Components.Any(c => Path.GetFullPath(c.Path) == full))
                foreach (var (name, file) in module.Components)
                    Add(name, file, imported.Contains(module.Name) ? module.Name : "");
        }
        foreach (var folder in folders)
        {
            var at = Path.Combine(dir, folder);
            if (!Directory.Exists(at))
                continue;
            foreach (var file in Directory.EnumerateFiles(at, "*.qml").Order(StringComparer.Ordinal))
                if (Components.IsComponentName(Components.TypeNameOf(file)))
                    Add(Components.TypeNameOf(file), file, $"\"{folder}\"");
        }
        Components.ReadComponents(types, pending);
        return types;
    }
}
