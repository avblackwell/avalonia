using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DesignStudio.Scene.Projects;

/// <summary>The kind of value a design token holds.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TokenKind>))]
public enum TokenKind
{
    Color,
    Number,
    String,
    Flag,
}

public static class TokenKinds
{
    public static IReadOnlyList<TokenKind> All { get; } = Enum.GetValues<TokenKind>();

    /// <summary>The group in binding paths, as in <c>Brand.colors.primary</c>.</summary>
    public static string Category(this TokenKind kind) => kind switch
    {
        TokenKind.Color => "colors",
        TokenKind.Number => "numbers",
        TokenKind.String => "strings",
        _ => "flags",
    };

    public static string QmlType(this TokenKind kind) => kind switch
    {
        TokenKind.Color => "color",
        TokenKind.Number => "real",
        TokenKind.String => "string",
        _ => "bool",
    };

    public static string DefaultValue(this TokenKind kind) => kind switch
    {
        TokenKind.Color => "#808080",
        TokenKind.Number => "0",
        TokenKind.String => "",
        _ => "false",
    };

    /// <summary>The token kind a property of <paramref name="kind"/> can bind to.</summary>
    public static TokenKind? ForProp(PropKind kind) => kind switch
    {
        PropKind.ColorKind => TokenKind.Color,
        PropKind.NumberKind or PropKind.IntKind => TokenKind.Number,
        PropKind.StringKind or PropKind.UrlKind => TokenKind.String,
        PropKind.BoolKind => TokenKind.Flag,
        _ => null,
    };

    /// <summary>The value <paramref name="text"/> stands for, if it is a literal of this kind.</summary>
    public static PropValue? Literal(this TokenKind kind, string text)
    {
        text = text.Trim();
        return kind switch
        {
            TokenKind.Color => Rgba.Parse(text) is { } c ? new PropValue.Color(c) : null,
            TokenKind.Number => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n)
                ? new PropValue.Number(n) : null,
            TokenKind.String => new PropValue.String(text),
            _ => text switch { "true" => new PropValue.Bool(true), "false" => new PropValue.Bool(false), _ => null },
        };
    }
}

/// <summary>A token: one value per mode, as typed: a literal, or another token's path such as
/// <c>Brand.colors.primary</c>.</summary>
public sealed class TokenVariable
{
    public string Name { get; set; } = "";
    public TokenKind Kind { get; set; }
    public List<string> Values { get; set; } = [];
}

/// <summary>A collection of tokens with its modes (themes); the active mode is the one the editor shows and the app
/// starts in.</summary>
public sealed class TokenCollection
{
    public string Name { get; set; } = "";
    public List<string> Modes { get; set; } = ["Default"];
    public int Active { get; set; }
    public List<TokenVariable> Variables { get; set; } = [];

    public int AddVariable(TokenKind kind)
    {
        var stem = kind switch { TokenKind.Color => "color", TokenKind.Number => "number", TokenKind.String => "text", _ => "flag" };
        Variables.Add(new TokenVariable
        {
            Name = DesignTokens.Free(stem, n => Variables.Any(v => v.Name == n)),
            Kind = kind,
            Values = Enumerable.Repeat(kind.DefaultValue(), Modes.Count).ToList(),
        });
        return Variables.Count - 1;
    }

    /// <summary>Adds a mode with the first mode's values.</summary>
    public void AddMode()
    {
        Modes.Add(DesignTokens.Free("Mode", n => Modes.Contains(n)));
        foreach (var v in Variables)
            v.Values.Add(v.Values.FirstOrDefault() ?? v.Kind.DefaultValue());
    }

    /// <summary>Removes mode <paramref name="index"/>, unless it is the last one.</summary>
    public void RemoveMode(int index)
    {
        if (Modes.Count <= 1 || index < 0 || index >= Modes.Count)
            return;
        Modes.RemoveAt(index);
        foreach (var v in Variables.Where(v => index < v.Values.Count))
            v.Values.RemoveAt(index);
        Active = Math.Min(Active, Modes.Count - 1);
    }
}

/// <summary>
/// Design tokens: collections of color, number, string and flag variables with a value per mode. They are kept in
/// the project's <c>Generated/DesignSystem</c> folder: <c>tokens.json</c> holds them, and a QML singleton per
/// collection plus a <c>qmldir</c> are generated from it, so the running app binds to
/// <c>Collection.colors.name</c>. The editor shows the active mode's values. Port of <c>design_tokens.rs</c>.
/// </summary>
public sealed class DesignTokens
{
    /// <summary>The module design files import to use tokens.</summary>
    public const string Module = "Generated.DesignSystem";

    /// <summary>The token folder, relative to the project folder.</summary>
    public const string Folder = "Generated/DesignSystem";

    private const string TokensFile = "tokens.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
    };

    public List<TokenCollection> Collections { get; set; } = [];

    public static string FileIn(string root) => Path.Combine(root, Folder, TokensFile);

    /// <summary>The project's tokens; none without a token file.</summary>
    /// <exception cref="InvalidOperationException">The file cannot be read.</exception>
    public static DesignTokens Load(string root)
    {
        var file = FileIn(root);
        if (!File.Exists(file))
            return new DesignTokens();
        try
        {
            return JsonSerializer.Deserialize<DesignTokens>(File.ReadAllText(file), Json) ?? new DesignTokens();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new InvalidOperationException(e.Message, e);
        }
    }

    /// <summary>The tokens <paramref name="root"/>'s files see, or none when they do not read.</summary>
    public static DesignTokens LoadOrEmpty(string? root)
    {
        if (root is null)
            return new DesignTokens();
        try
        {
            return Load(root);
        }
        catch (InvalidOperationException)
        {
            return new DesignTokens();
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public DesignTokens Clone() => JsonSerializer.Deserialize<DesignTokens>(ToJson(), Json)!;

    public bool SameAs(DesignTokens other) => ToJson() == other.ToJson();

    /// <summary>Writes <c>tokens.json</c> and the generated QML; collection files no longer in the set are removed.</summary>
    public void Save(string root)
    {
        var folder = Path.Combine(root, Folder);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, TokensFile), ToJson());
        var files = QmlFiles();
        var keep = files.Select(f => f.Name).ToHashSet();
        foreach (var file in Directory.EnumerateFiles(folder, "*.qml"))
            if (!keep.Contains(Path.GetFileName(file)))
                File.Delete(file);
        foreach (var (name, text) in files)
            File.WriteAllText(Path.Combine(folder, name), text);
    }

    internal static string Free(string stem, Func<string, bool> taken)
    {
        if (!taken(stem))
            return stem;
        for (var n = 1; ; n++)
            if (!taken($"{stem}{n}"))
                return $"{stem}{n}";
    }

    public int AddCollection()
    {
        Collections.Add(new TokenCollection { Name = Free("Collection", n => Collections.Any(c => c.Name == n)) });
        return Collections.Count - 1;
    }

    /// <summary>Every token's path, such as <c>Brand.colors.primary</c>, with its kind.</summary>
    public IEnumerable<(string Path, TokenKind Kind)> Paths() =>
        Collections.SelectMany(c => c.Variables.Select(v => ($"{c.Name}.{v.Kind.Category()}.{v.Name}", v.Kind)));

    /// <summary>Each token's value in its collection's active mode, by path. References are followed; a cycle or a
    /// reference to another kind leaves the token out.</summary>
    public Dictionary<string, PropValue> Resolve()
    {
        var raw = new Dictionary<string, (TokenKind Kind, string Text)>();
        foreach (var c in Collections)
            foreach (var v in c.Variables)
                raw[$"{c.Name}.{v.Kind.Category()}.{v.Name}"] = (v.Kind, v.Values.ElementAtOrDefault(c.Active) ?? v.Values.FirstOrDefault() ?? "");
        var output = new Dictionary<string, PropValue>();
        foreach (var (path, (kind, _)) in raw)
        {
            var seen = new HashSet<string>();
            var current = path;
            PropValue? value = null;
            while (seen.Add(current) && raw.TryGetValue(current, out var entry) && entry.Kind == kind)
            {
                var text = entry.Text.Trim();
                if (raw.ContainsKey(text))
                {
                    current = text;
                    continue;
                }
                value = kind.Literal(text);
                break;
            }
            if (value is not null)
                output[path] = value;
        }
        return output;
    }

    /// <summary>Checks <paramref name="text"/> as a value of <paramref name="kind"/>: a literal, or another token's
    /// path of the same kind. A message for the status bar when it is neither.</summary>
    public string? CheckValue(TokenKind kind, string text)
    {
        text = text.Trim();
        return Paths().Any(p => p.Path == text && p.Kind == kind) || kind.Literal(text) is not null
            ? null
            : $"\"{text}\" is not a {kind.ToString().ToLowerInvariant()} value";
    }

    private static string Quote(string text) => $"\"{text.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";

    /// <summary>The generated files: <c>qmldir</c> and one singleton per collection with tokens.</summary>
    public List<(string Name, string Text)> QmlFiles()
    {
        var paths = Paths().Select(p => p.Path).ToHashSet();
        var used = Collections.Where(c => c.Variables.Count > 0).ToList();
        var qmldir = $"module {Module}\n" + string.Concat(used.Select(c => $"singleton {c.Name} 1.0 {c.Name}.qml\n"));
        var files = new List<(string, string)> { ("qmldir", qmldir) };
        files.AddRange(used.Select(c => ($"{c.Name}.qml", CollectionQml(c, paths))));
        return files;
    }

    private static string ValueSource(TokenKind kind, string text, HashSet<string> paths)
    {
        text = text.Trim();
        if (paths.Contains(text))
            return text;
        return (kind, kind.Literal(text)) switch
        {
            (TokenKind.Color, PropValue.Color c) => $"\"{c.Value.ToHex()}\"",
            (TokenKind.Number, PropValue.Number n) => PropValue.FormatNumber(n.Value),
            (TokenKind.Flag, PropValue.Bool b) => b.Value ? "true" : "false",
            (TokenKind.String, _) => Quote(text),
            _ => Quote(kind.DefaultValue()),
        };
    }

    private static string CollectionQml(TokenCollection c, HashSet<string> paths)
    {
        var output = new System.Text.StringBuilder();
        output.Append("// Generated from tokens.json by Design Studio. Edit the tokens in the Design Tokens view.\n");
        output.Append("pragma Singleton\nimport QtQuick\n\nQtObject {\n    id: collection\n\n");
        output.Append($"    // One of: {string.Join(", ", c.Modes)}\n");
        output.Append($"    property string currentTheme: {Quote(c.Modes.ElementAtOrDefault(c.Active) ?? "")}\n");
        foreach (var kind in TokenKinds.All)
        {
            var variables = c.Variables.Where(v => v.Kind == kind).ToList();
            if (variables.Count == 0)
                continue;
            output.Append($"\n    readonly property QtObject {kind.Category()}: QtObject {{\n");
            foreach (var v in variables)
            {
                // The last mode is the fallback; earlier ones are tested in order.
                var count = Math.Max(c.Modes.Count, 1);
                var expr = new System.Text.StringBuilder();
                for (var i = 0; i < count - 1; i++)
                    expr.Append($"collection.currentTheme === {Quote(c.Modes[i])} ? {ValueSource(kind, v.Values.ElementAtOrDefault(i) ?? "", paths)} : ");
                expr.Append(ValueSource(kind, v.Values.ElementAtOrDefault(count - 1) ?? "", paths));
                output.Append($"        readonly property {kind.QmlType()} {v.Name}: {expr}\n");
            }
            output.Append("    }\n");
        }
        output.Append("}\n");
        return output.ToString();
    }
}
