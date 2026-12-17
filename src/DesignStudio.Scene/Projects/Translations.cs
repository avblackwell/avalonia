using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using DesignStudio.Scene.Eval;

namespace DesignStudio.Scene.Projects;

/// <summary>A string in a file marked for translation: the <c>qsTr</c> source text or <c>qsTrId</c> id.</summary>
public sealed record Translatable(ItemId Item, string Prop, string Key, bool ById);

public enum TranslationResult
{
    Success,
    Missing,
    Exceeds,
}

/// <summary>
/// The project's languages and the translation of each <c>qsTr</c> source text or <c>qsTrId</c> id, kept in
/// <c>i18n/translations.json</c> in Qt Design Studio's JSON format (a <c>translatables</c> list of <c>trId</c> and
/// per-language <c>translations</c>, plus the language list). From it the editor previews a language on the canvas,
/// writes Qt <c>.ts</c> and <c>.qm</c> files, imports and exports JSON, and tests a file for missing translations
/// and text that no longer fits. Port of <c>translations.rs</c>.
/// </summary>
public sealed class Translations
{
    public const string Folder = "i18n";
    private const string FileName = "translations.json";

    public List<string> Languages { get; } = [];

    /// <summary>Translations by key (source text or id), then by language.</summary>
    public SortedDictionary<string, SortedDictionary<string, string>> Entries { get; } = new(StringComparer.Ordinal);

    public static string FileIn(string root) => Path.Combine(root, Folder, FileName);

    /// <summary>The project's translations; none without a file.</summary>
    /// <exception cref="InvalidOperationException">The file does not read.</exception>
    public static Translations Load(string root)
    {
        var file = FileIn(root);
        if (!File.Exists(file))
            return new Translations();
        try
        {
            return FromJson(File.ReadAllText(file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(e.Message, e);
        }
    }

    public void Save(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, Folder));
        File.WriteAllText(FileIn(root), ToJson());
    }

    /// <summary>Reads Qt Design Studio's translation JSON. Languages are those listed, plus any a translation uses.</summary>
    /// <exception cref="InvalidOperationException">It is not such JSON.</exception>
    public static Translations FromJson(string text)
    {
        var output = new Translations();
        try
        {
            var root = JsonNode.Parse(text) as JsonObject ?? throw new InvalidOperationException("Not a translation file");
            foreach (var language in root["languages"]?.AsArray() ?? [])
                if (language?.GetValue<string>() is { } name && !output.Languages.Contains(name))
                    output.Languages.Add(name);
            foreach (var entry in root["translatables"]?.AsArray() ?? [])
            {
                if (entry?["trId"]?.GetValue<string>() is not { } key)
                    continue;
                var map = output.Map(key);
                foreach (var t in entry["translations"]?.AsArray() ?? [])
                {
                    if (t?["language"]?.GetValue<string>() is not { } language || t["translation"]?.GetValue<string>() is not { } translation)
                        continue;
                    if (!output.Languages.Contains(language))
                        output.Languages.Add(language);
                    map[language] = translation;
                }
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            throw new InvalidOperationException($"Not a translation file: {e.Message}", e);
        }
        return output;
    }

    private SortedDictionary<string, string> Map(string key)
    {
        if (!Entries.TryGetValue(key, out var map))
            Entries[key] = map = new SortedDictionary<string, string>(StringComparer.Ordinal);
        return map;
    }

    /// <summary>The translations as JSON, all of them or only those of <paramref name="keys"/>.</summary>
    public string ToJson(IReadOnlyCollection<string>? keys = null)
    {
        var translatables = new JsonArray();
        foreach (var (key, map) in Entries.Where(e => keys is null || keys.Contains(e.Key)))
        {
            var list = new JsonArray();
            foreach (var (language, translation) in map)
                list.Add(new JsonObject { ["language"] = language, ["translation"] = translation });
            translatables.Add(new JsonObject { ["trId"] = key, ["translations"] = list });
        }
        var root = new JsonObject
        {
            ["languages"] = new JsonArray(Languages.Select(l => (JsonNode)JsonValue.Create(l)!).ToArray()),
            ["translatables"] = translatables,
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    public Translations Clone() => FromJson(ToJson());

    public bool SameAs(Translations other) => ToJson() == other.ToJson();

    /// <summary>Adds <paramref name="other"/>'s languages and translations; theirs win where both have one.</summary>
    public void Merge(Translations other)
    {
        foreach (var language in other.Languages.Where(l => !Languages.Contains(l)))
            Languages.Add(language);
        foreach (var (key, map) in other.Entries)
            foreach (var (language, text) in map)
                Map(key)[language] = text;
    }

    public string? Get(string key, string language) =>
        Entries.TryGetValue(key, out var map) && map.TryGetValue(language, out var text) && text.Length > 0 ? text : null;

    public void Set(string key, string language, string text)
    {
        var map = Map(key);
        if (text.Length == 0)
        {
            map.Remove(language);
            if (map.Count == 0)
                Entries.Remove(key);
        }
        else
            map[language] = text;
    }

    /// <summary>Whether <paramref name="name"/> can name a language: a locale code such as <c>fi</c> or <c>pt_BR</c>.</summary>
    public static bool ValidLanguage(string name) =>
        name.Length is > 0 and <= 16 && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    public bool AddLanguage(string language)
    {
        if (!ValidLanguage(language) || Languages.Contains(language))
            return false;
        Languages.Add(language);
        return true;
    }

    /// <summary>Removes <paramref name="language"/> and its translations.</summary>
    public void RemoveLanguage(string language)
    {
        Languages.Remove(language);
        foreach (var key in Entries.Keys.ToList())
        {
            Entries[key].Remove(language);
            if (Entries[key].Count == 0)
                Entries.Remove(key);
        }
    }

    /// <summary>What <c>qsTr</c> and <c>qsTrId</c> return while <paramref name="language"/> is previewed.</summary>
    public IReadOnlyDictionary<string, string> Preview(string? language) =>
        language is null ? new Dictionary<string, string>()
        : Entries.Where(e => Get(e.Key, language) is not null).ToDictionary(e => e.Key, e => Get(e.Key, language)!);

    // ---- Strings in files ----

    /// <summary>Properties whose text people read, so worth translating.</summary>
    public static bool IsDisplayText(string prop) => prop is "text" or "title" or "placeholderText" or "label";

    /// <summary><paramref name="text"/> wrapped for translation: <c>qsTr("text")</c>.</summary>
    public static string Wrap(string text) =>
        $"qsTr(\"{text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n")}\")";

    /// <summary>The key of <c>qsTr("text")</c> or <c>qsTrId("id")</c>, with whether it is an id.</summary>
    public static (string Key, bool ById)? ParseTranslatable(string source)
    {
        source = source.Trim();
        bool byId;
        string rest;
        if (source.StartsWith("qsTrId(", StringComparison.Ordinal))
            (rest, byId) = (source[7..], true);
        else if (source.StartsWith("qsTr(", StringComparison.Ordinal))
            (rest, byId) = (source[5..], false);
        else
            return null;
        rest = rest.TrimStart();
        if (rest.Length == 0 || rest[0] is not ('"' or '\''))
            return null;
        var quote = rest[0];
        var key = new StringBuilder();
        var i = 1;
        for (; ; i++)
        {
            if (i >= rest.Length)
                return null;
            var c = rest[i];
            if (c == '\\')
            {
                if (++i >= rest.Length)
                    return null;
                key.Append(rest[i] switch { 'n' => '\n', 't' => '\t', var other => other });
            }
            else if (c == quote)
                break;
            else
                key.Append(c);
        }
        var tail = rest[(i + 1)..].TrimStart();
        return tail.StartsWith(')') || tail.StartsWith(',') ? (key.ToString(), byId) : null;
    }

    /// <summary>The strings in <paramref name="doc"/> marked for translation, in item order.</summary>
    public static List<Translatable> Translatables(SceneDocument doc) =>
        doc.AllItems().SelectMany(item => item.Props
            .Select(p => (p.Key, Parsed: p.Value is PropValue.Binding b ? ParseTranslatable(b.Source) : null))
            .Where(p => p.Parsed is not null)
            .Select(p => new Translatable(item.Id, p.Key, p.Parsed!.Value.Key, p.Parsed.Value.ById))).ToList();

    /// <summary>Tests each translatable string: missing in some language, wider than its Text item in some
    /// language, or fine.</summary>
    public List<(Translatable String, TranslationResult Result)> Test(SceneLayout layout)
    {
        var doc = layout.Document;
        return Translatables(doc).Select(t =>
        {
            if (Languages.Count == 0 || Languages.Any(l => Get(t.Key, l) is null))
                return (t, TranslationResult.Missing);
            var isText = doc.Get(t.Item)?.TypeName is "Text" or "Label" or "TextEdit" or "TextInput";
            var width = layout.Geometry(t.Item).Width;
            var style = layout.Style(t.Item);
            var exceeds = isText && t.Prop == "text" && width > 0
                && Languages.Any(l => layout.Metrics.MeasureText(Get(t.Key, l) ?? t.Key, style, null).X > width + 0.5);
            return (t, exceeds ? TranslationResult.Exceeds : TranslationResult.Success);
        }).ToList();
    }

    /// <summary>The JSON report Qt Design Studio writes for a test: each failing string, its error and where it is.</summary>
    public static string ReportJson(SceneDocument doc, IEnumerable<(Translatable String, TranslationResult Result)> results)
    {
        var errors = new JsonArray();
        foreach (var (t, result) in results.Where(r => r.Result != TranslationResult.Success))
            errors.Add(new JsonObject
            {
                ["component"] = doc.Get(t.Item)?.Name ?? "",
                ["property"] = t.Prop,
                ["trId"] = t.Key,
                ["errorType"] = result == TranslationResult.Missing ? "Missing" : "Exceeds",
            });
        return new JsonObject { ["errors"] = errors }.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    // ---- Qt files ----

    private static string Xml(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    /// <summary>A Qt Linguist <c>.ts</c> file for <paramref name="language"/>, with the strings of each named file.</summary>
    public string TsFile(string language, IEnumerable<(string Context, IReadOnlyList<Translatable> Strings)> files)
    {
        var output = new StringBuilder($"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<!DOCTYPE TS>\n<TS version=\"2.1\" language=\"{Xml(language)}\">\n");
        foreach (var (context, strings) in files)
        {
            output.Append($"<context>\n    <name>{Xml(context)}</name>\n");
            var seen = new HashSet<(string, bool)>();
            foreach (var t in strings.Where(t => seen.Add((t.Key, t.ById))))
            {
                var translation = Get(t.Key, language) is { } text
                    ? $"<translation>{Xml(text)}</translation>"
                    : "<translation type=\"unfinished\"></translation>";
                output.Append(t.ById
                    ? $"    <message id=\"{Xml(t.Key)}\">\n        <source>{Xml(t.Key)}</source>\n        {translation}\n    </message>\n"
                    : $"    <message>\n        <source>{Xml(t.Key)}</source>\n        {translation}\n    </message>\n");
            }
            output.Append("</context>\n");
        }
        output.Append("</TS>\n");
        return output.ToString();
    }

    private static readonly byte[] QmMagic = [0x3C, 0xB8, 0x64, 0x18, 0xCA, 0xEF, 0x9C, 0x95, 0xCD, 0x21, 0x1C, 0xBF, 0x60, 0xA1, 0xBD, 0xDD];

    private static void QmTag(List<byte> output, byte tag, byte[] bytes)
    {
        output.Add(tag);
        output.AddRange(BigEndian((uint)bytes.Length));
        output.AddRange(bytes);
    }

    private static byte[] BigEndian(uint value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

    /// <summary>The ELF hash Qt's translator looks messages up by, never 0.</summary>
    internal static uint ElfHash(byte[] bytes)
    {
        uint h = 0;
        foreach (var b in bytes)
        {
            h = (h << 4) + b;
            var g = h & 0xf0000000;
            if (g != 0)
                h ^= g >> 24;
            h &= ~g;
        }
        return h == 0 ? 1 : h;
    }

    /// <summary>A compiled Qt translation (<c>.qm</c>) for <paramref name="language"/>, as <c>lrelease</c> writes it:
    /// what the running app loads with <c>QTranslator</c>. Untranslated strings are left out.</summary>
    public byte[] QmFile(string language, IEnumerable<(string Context, IReadOnlyList<Translatable> Strings)> files)
    {
        var messages = new List<(uint Hash, List<byte> Bytes)>();
        var seen = new HashSet<(string, string)>();
        foreach (var (fileContext, strings) in files)
        {
            foreach (var t in strings)
            {
                var context = t.ById ? "" : fileContext;
                if (Get(t.Key, language) is not { } text || !seen.Add((context, t.Key)))
                    continue;
                var m = new List<byte>();
                QmTag(m, 3, Encoding.BigEndianUnicode.GetBytes(text));
                QmTag(m, 6, Encoding.UTF8.GetBytes(t.Key));
                QmTag(m, 8, []);
                if (context.Length > 0)
                    QmTag(m, 7, Encoding.UTF8.GetBytes(context));
                m.Add(1);
                messages.Add((ElfHash(Encoding.UTF8.GetBytes(t.Key)), m));
            }
        }
        var hashes = new List<byte>();
        var block = new List<byte>();
        foreach (var (hash, m) in messages.OrderBy(m => m.Hash))
        {
            hashes.AddRange(BigEndian(hash));
            hashes.AddRange(BigEndian((uint)block.Count));
            block.AddRange(m);
        }
        var output = new List<byte>(QmMagic);
        QmTag(output, 0xa7, Encoding.UTF8.GetBytes(language));
        QmTag(output, 0x42, hashes.ToArray());
        QmTag(output, 0x69, block.ToArray());
        return output.ToArray();
    }

    /// <summary>The scene files of a project, in path order, leaving out hidden and build folders and the generated
    /// design system.</summary>
    public static List<string> ProjectSceneFiles(string root)
    {
        var output = new List<string>();
        var stack = new Stack<string>([root]);
        while (stack.TryPop(out var dir))
        {
            IEnumerable<string> entries;
            try
            {
                entries = Directory.EnumerateFileSystemEntries(dir).ToList();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            foreach (var path in entries)
            {
                var name = Path.GetFileName(path);
                if (name.StartsWith('.'))
                    continue;
                if (Directory.Exists(path))
                {
                    if (name is not ("Generated" or "build" or PlaceholderData.Folder or "bin" or "obj"))
                        stack.Push(path);
                }
                else if (name.EndsWith(".qml", StringComparison.Ordinal))
                    output.Add(path);
            }
        }
        output.Sort(StringComparer.Ordinal);
        return output;
    }
}
