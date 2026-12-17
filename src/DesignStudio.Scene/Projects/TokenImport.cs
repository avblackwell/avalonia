using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DesignStudio.Scene.Projects;

/// <summary>
/// Imports design tokens from Figma, ported from the Rust editor's <c>token_import.rs</c>: its variables as the
/// Figma REST API returns them (<c>GET /v1/files/:key/variables/local</c>, which variable export plugins also write),
/// and the Design Tokens Community Group JSON that Figma's "Export modes" writes, one <c>*.tokens.json</c> file per
/// collection mode. Collections, modes, variables of the four kinds and aliases become the Design Tokens view's.
/// </summary>
public static class TokenImport
{
    /// <summary>Reads exported token files, each (file name, contents). Throws <see cref="InvalidDataException"/>
    /// when one is not JSON or none holds tokens.</summary>
    public static List<TokenCollection> ReadFiles(IEnumerable<(string Name, string Text)> files)
    {
        var rest = new List<(string, JsonObject)>();
        var output = new List<TokenCollection>();
        foreach (var (name, text) in files)
        {
            JsonNode? json;
            try
            {
                json = JsonNode.Parse(text);
            }
            catch (JsonException e)
            {
                throw new InvalidDataException($"{name} is not JSON: {e.Message}", e);
            }
            if (json is not JsonObject root)
                continue;
            if (ReadFigmaVariables(root) is { } collections)
                output.AddRange(collections);
            else
                rest.Add((name, root));
        }
        output.AddRange(ReadDtcgFiles(rest));
        if (output.All(c => c.Variables.Count == 0))
            throw new InvalidDataException("No design tokens found in the file");
        return output;
    }

    /// <summary>Adds imported collections; one named like an existing collection replaces it, keeping its active
    /// mode when that mode is still there.</summary>
    public static void Merge(this DesignTokens set, IEnumerable<TokenCollection> collections)
    {
        foreach (var collection in collections)
        {
            var index = set.Collections.FindIndex(c => c.Name == collection.Name);
            if (index < 0)
            {
                set.Collections.Add(collection);
                continue;
            }
            var existing = set.Collections[index];
            if (existing.Modes.ElementAtOrDefault(existing.Active) is { } active && collection.Modes.IndexOf(active) is >= 0 and var at)
                collection.Active = at;
            set.Collections[index] = collection;
        }
    }

    // ---- Names and values ----

    /// <summary>A variable or mode name: words joined by <c>_</c>, starting with a lower-case letter.</summary>
    internal static string VariableName(string name)
    {
        var output = new System.Text.StringBuilder();
        foreach (var c in name.Trim())
        {
            if (char.IsAsciiLetterOrDigit(c))
                output.Append(c);
            else if (output.Length > 0 && output[^1] != '_')
                output.Append('_');
        }
        var text = output.ToString().TrimEnd('_');
        if (text.Length == 0 || !char.IsAsciiLetter(text[0]))
            text = "v" + text;
        return char.ToLowerInvariant(text[0]) + text[1..];
    }

    /// <summary>A collection name, which becomes a QML type and so starts upper-case.</summary>
    internal static string CollectionName(string name)
    {
        var words = string.Concat(name.Split(c => !char.IsAsciiLetterOrDigit(c)).Where(w => w.Length > 0)
            .Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
        return words.Length > 0 && char.IsAsciiLetter(words[0]) ? words : "Tokens" + words;
    }

    private static string[] Split(this string text, Func<char, bool> separator)
    {
        var parts = new List<string>();
        var current = new System.Text.StringBuilder();
        foreach (var c in text)
        {
            if (separator(c))
            {
                parts.Add(current.ToString());
                current.Clear();
            }
            else
                current.Append(c);
        }
        parts.Add(current.ToString());
        return [.. parts];
    }

    private static string Hex(double value) => ((int)Math.Round(Math.Clamp(value, 0, 1) * 255)).ToString("x2", CultureInfo.InvariantCulture);

    /// <summary>A Figma <c>{r, g, b, a}</c> color with parts from 0 to 1.</summary>
    private static string? RgbaColor(double? r, double? g, double? b, double a) =>
        r is { } rr && g is { } gg && b is { } bb
            ? a < 1 ? $"#{Hex(a)}{Hex(rr)}{Hex(gg)}{Hex(bb)}" : $"#{Hex(rr)}{Hex(gg)}{Hex(bb)}"
            : null;

    private static double? Num(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;

    private static string? Str(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static bool? Bool(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;

    internal static string NumberText(double n) =>
        n == Math.Floor(n) && Math.Abs(n) < 1e15
            ? ((long)n).ToString(CultureInfo.InvariantCulture)
            : n.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>A unique name: a second <c>primary</c> becomes <c>primary_2</c>.</summary>
    private static string Unique(string name, List<string> taken)
    {
        var candidate = name;
        for (var n = 2; taken.Contains(candidate); n++)
            candidate = $"{name}_{n}";
        taken.Add(candidate);
        return candidate;
    }

    // ---- Figma REST variables ----

    /// <summary>Figma's REST API variables: <c>{"meta": {"variableCollections": {...}, "variables": {...}}}</c>, or
    /// the same two maps at the top level. Null when the JSON is not that.</summary>
    public static List<TokenCollection>? ReadFigmaVariables(JsonObject json)
    {
        var meta = json["meta"] as JsonObject ?? json;
        if (meta["variableCollections"] is not JsonObject collections || meta["variables"] is not JsonObject variables)
            return null;
        var output = new List<TokenCollection>();
        var byId = new Dictionary<string, (int Index, List<string> ModeIds)>();
        var collectionNames = new List<string>();
        foreach (var (id, node) in collections)
        {
            if (node is not JsonObject c || Bool(c["remote"]) == true)
                continue;
            var name = Unique(CollectionName(Str(c["name"]) ?? "Collection"), collectionNames);
            var modeIds = new List<string>();
            var modeNames = new List<string>();
            foreach (var m in (c["modes"] as JsonArray ?? []).OfType<JsonObject>())
            {
                modeIds.Add(Str(m["modeId"]) ?? "");
                Unique(CollectionName(Str(m["name"]) ?? "Mode"), modeNames);
            }
            if (modeNames.Count == 0)
            {
                modeNames.Add("Default");
                modeIds.Add("");
            }
            var active = Math.Max(0, modeIds.IndexOf(Str(c["defaultModeId"]) ?? "\0"));
            byId[id] = (output.Count, modeIds);
            output.Add(new TokenCollection { Name = name, Modes = modeNames, Active = active, Variables = [] });
        }
        // Variables keep their ids, so aliases name them by path.
        var paths = new Dictionary<string, string>();
        var pending = new List<(int Collection, TokenVariable Variable, JsonObject Values)>();
        var taken = new Dictionary<int, List<string>>();
        foreach (var (id, node) in variables)
        {
            if (node is not JsonObject v || Str(v["variableCollectionId"]) is not { } cid || !byId.TryGetValue(cid, out var home))
                continue;
            TokenKind? kind = Str(v["resolvedType"]) switch
            {
                "COLOR" => TokenKind.Color,
                "FLOAT" => TokenKind.Number,
                "STRING" => TokenKind.String,
                "BOOLEAN" => TokenKind.Flag,
                _ => null,
            };
            if (kind is not { } k)
                continue;
            if (!taken.TryGetValue(home.Index, out var names))
                taken[home.Index] = names = [];
            var collection = output[home.Index];
            var variable = new TokenVariable { Name = Unique(VariableName(Str(v["name"]) ?? "variable"), names), Kind = k };
            paths[id] = $"{collection.Name}.{k.Category()}.{variable.Name}";
            collection.Variables.Add(variable);
            if (v["valuesByMode"] is JsonObject values)
                pending.Add((home.Index, variable, values));
            else
                variable.Values = Enumerable.Repeat(k.DefaultValue(), collection.Modes.Count).ToList();
        }
        foreach (var (index, variable, values) in pending)
        {
            var modeIds = byId.Values.First(b => b.Index == index).ModeIds;
            variable.Values = modeIds.Select(mode =>
            {
                var value = values[mode] ?? values.FirstOrDefault().Value;
                if (value is JsonObject alias && Str(alias["type"]) == "VARIABLE_ALIAS")
                    return Str(alias["id"]) is { } target && paths.TryGetValue(target, out var path) ? path : variable.Kind.DefaultValue();
                return variable.Kind switch
                {
                    TokenKind.Color when value is JsonObject c => RgbaColor(Num(c["r"]), Num(c["g"]), Num(c["b"]), Num(c["a"]) ?? 1),
                    TokenKind.Number => Num(value) is { } n ? NumberText(n) : null,
                    TokenKind.String => Str(value),
                    TokenKind.Flag => Bool(value) is { } b ? (b ? "true" : "false") : null,
                    _ => null,
                } ?? variable.Kind.DefaultValue();
            }).ToList();
        }
        return output;
    }

    // ---- DTCG files ----

    /// <summary>A DTCG token's kind, from its <c>$type</c> or, without one, its value.</summary>
    private static TokenKind? DtcgKind(string? type, JsonNode? value) => type switch
    {
        "color" => TokenKind.Color,
        "number" or "dimension" or "fontWeight" or "duration" => TokenKind.Number,
        "string" or "fontFamily" => TokenKind.String,
        "boolean" => TokenKind.Flag,
        not null => null,
        null => value switch
        {
            JsonValue v when v.TryGetValue<double>(out _) => TokenKind.Number,
            JsonValue v when v.TryGetValue<bool>(out _) => TokenKind.Flag,
            JsonValue v when v.TryGetValue<string>(out var s) => s.StartsWith('#') ? TokenKind.Color : TokenKind.String,
            JsonObject o when o.ContainsKey("components") || o.ContainsKey("hex") => TokenKind.Color,
            _ => null,
        },
    };

    /// <summary>A DTCG value as the Design Tokens view writes it; aliases are resolved after.</summary>
    private static string? DtcgValue(TokenKind kind, JsonNode? value)
    {
        switch (kind)
        {
            case TokenKind.Color when Str(value) is { } s:
                return s;
            case TokenKind.Color when value is JsonObject o:
                var alpha = Num(o["alpha"]) ?? 1;
                if (Str(o["hex"]) is { } hex)
                {
                    hex = hex.TrimStart('#').ToLowerInvariant();
                    return alpha < 1 ? $"#{Hex(alpha)}{hex}" : $"#{hex}";
                }
                return o["components"] is JsonArray parts
                    ? RgbaColor(Num(parts.ElementAtOrDefault(0)), Num(parts.ElementAtOrDefault(1)), Num(parts.ElementAtOrDefault(2)), alpha)
                    : null;
            case TokenKind.Number when Num(value) is { } n:
                return NumberText(n);
            case TokenKind.Number when Str(value) is { } s:
                var digits = s.Trim().TrimEnd('%').TrimEnd("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ".ToCharArray());
                return double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? NumberText(d) : null;
            case TokenKind.Number when value is JsonObject o:
                return Num(o["value"]) is { } v ? NumberText(v) : null;
            case TokenKind.String when Str(value) is { } s:
                return s;
            case TokenKind.String when value is JsonArray a:
                return Str(a.FirstOrDefault());
            case TokenKind.Flag when Bool(value) is { } b:
                return b ? "true" : "false";
            default:
                return null;
        }
    }

    private sealed record Token(List<string> Path, TokenKind Kind, JsonNode? Value);

    private static void Walk(JsonObject group, string? inherited, List<string> path, List<Token> output)
    {
        var type = Str(group["$type"]) ?? inherited;
        foreach (var (key, node) in group)
        {
            if (key.StartsWith('$') || node is not JsonObject child)
                continue;
            path.Add(key);
            static bool IsToken(JsonNode? n) => n is JsonObject o && (o.ContainsKey("$value") || o.ContainsKey("value"));
            var value = child.ContainsKey("$value") ? child["$value"] : child.ContainsKey("value") && !IsToken(child["value"]) ? child["value"] : null;
            if (child.ContainsKey("$value") || (child.ContainsKey("value") && !IsToken(child["value"])))
            {
                var own = Str(child["$type"]) ?? Str(child["type"]) ?? type;
                var alias = Str(value) is { } s && s.StartsWith('{');
                if ((DtcgKind(own, alias ? null : value) ?? (alias ? TokenKind.String : null)) is { } kind)
                    output.Add(new Token([.. path], kind, value));
            }
            else
                Walk(child, type, path, output);
            path.RemoveAt(path.Count - 1);
        }
    }

    /// <summary>Reads DTCG token files into a collection per collection name, with a mode per file. Figma names them
    /// <c>Collection.Mode.tokens.json</c> (or <c>Mode.tokens.json</c>), and its <c>$extensions</c> may name the mode.</summary>
    public static List<TokenCollection> ReadDtcgFiles(IEnumerable<(string Name, JsonObject Json)> files)
    {
        var grouped = new List<(string Collection, List<(string Mode, List<Token> Tokens)> Modes)>();
        foreach (var (file, root) in files)
        {
            var stem = Path.GetFileName(file);
            if (stem.EndsWith(".json", StringComparison.Ordinal))
                stem = stem[..^5];
            if (stem.EndsWith(".tokens", StringComparison.Ordinal))
                stem = stem[..^7];
            var parts = stem.Split('.');
            var (collection, mode) = parts.Length >= 2
                ? (CollectionName(parts[^2]), CollectionName(parts[^1]))
                : ("Tokens", parts[0].Length > 0 ? CollectionName(parts[0]) : "Default");
            if ((root["$extensions"] as JsonObject)?["com.figma.modeName"] is { } figmaMode && Str(figmaMode) is { } named)
                mode = CollectionName(named);
            var tokens = new List<Token>();
            Walk(root, null, [], tokens);
            var at = grouped.FindIndex(g => g.Collection == collection);
            if (at >= 0)
                grouped[at].Modes.Add((mode, tokens));
            else
                grouped.Add((collection, [(mode, tokens)]));
        }
        var output = new List<TokenCollection>();
        foreach (var (name, modes) in grouped)
        {
            var collection = new TokenCollection { Name = name, Modes = modes.Select(m => m.Mode).ToList(), Active = 0, Variables = [] };
            var index = new Dictionary<string, int>();
            var taken = new List<string>();
            foreach (var token in modes.SelectMany(m => m.Tokens))
            {
                var key = string.Join('.', token.Path);
                if (index.ContainsKey(key))
                    continue;
                index[key] = collection.Variables.Count;
                collection.Variables.Add(new TokenVariable
                {
                    Name = Unique(VariableName(string.Join('_', token.Path)), taken),
                    Kind = token.Kind,
                    Values = Enumerable.Repeat(token.Kind.DefaultValue(), modes.Count).ToList(),
                });
            }
            for (var mi = 0; mi < modes.Count; mi++)
            {
                foreach (var token in modes[mi].Tokens)
                {
                    var variable = collection.Variables[index[string.Join('.', token.Path)]];
                    var text = Str(token.Value) is { } s && s.StartsWith('{')
                        ? index.TryGetValue(s.Trim('{', '}'), out var target)
                            ? $"{name}.{collection.Variables[target].Kind.Category()}.{collection.Variables[target].Name}"
                            : null
                        : DtcgValue(variable.Kind, token.Value);
                    if (text is not null)
                        variable.Values[mi] = text;
                }
            }
            output.Add(collection);
        }
        return output;
    }
}
