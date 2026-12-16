using System.Text.RegularExpressions;

namespace DesignStudio.Scene;

public enum Severity
{
    Error,
    Warning,
}

/// <summary>A problem the Issues view lists.</summary>
/// <param name="Item">The item the problem is on, to select it.</param>
public sealed record Diagnostic(Severity Severity, ItemId? Item, string Message);

/// <summary>Problems in a scene that the editor lists in its Issues view: bindings that read names nothing defines,
/// and types the editor does not know, which it keeps as code and does not draw.</summary>
public static partial class Diagnostics
{
    /// <summary>QML types the editor keeps as code that draw nothing, so leaving them off the 2D view is fine.</summary>
    private static readonly HashSet<string> NonVisual =
    [
        "Timer", "Behavior", "Binding", "Component", "Connections", "QtObject", "FontLoader", "Shortcut", "Instantiator",
        "NumberAnimation", "ColorAnimation", "PropertyAnimation", "RotationAnimation", "SequentialAnimation",
        "ParallelAnimation", "PauseAnimation", "ScriptAction", "PropertyAction", "SmoothedAnimation", "SpringAnimation",
        "Keys", "Popup", "Dialog", "Menu", "Drawer", "ToolTip", "MessageDialog", "FileDialog", "FolderDialog",
        "ColorDialog", "FontDialog", "TapHandler", "DragHandler", "HoverHandler", "PointHandler", "WheelHandler",
        "PinchHandler", "ButtonGroup", "Action", "ActionGroup", "Settings", "SoundEffect", "MediaPlayer", "Gradient",
        "GradientStop", "ListModel", "ListElement", "XmlListModel", "PositionSource", "DropArea", "State", "Transition",
        "Timeline", "TimelineAnimation", "KeyframeGroup", "Keyframe",
    ];

    public static bool IsNonVisual(string type) => NonVisual.Contains(type);

    /// <summary>Names any binding can read: QML's and JavaScript's globals.</summary>
    private static readonly HashSet<string> Builtins =
    [
        "parent", "model", "index", "modelData", "this", "arguments", "console", "palette", "qsTr", "qsTrId",
        "qsTranslate", "parseInt", "parseFloat", "isNaN", "isFinite", "NaN", "Infinity", "undefined", "null", "true",
        "false", "var", "let", "const", "function", "return", "if", "else", "for", "while", "do", "new", "typeof",
        "instanceof", "in", "of", "delete", "void", "switch", "case", "default", "break", "continue", "try", "catch",
        "finally", "throw",
    ];

    /// <summary>Properties every item or control has, beyond those the editor lists.</summary>
    private static readonly HashSet<string> CommonProps =
    [
        "implicitWidth", "implicitHeight", "children", "data", "resources", "state", "states", "transitions", "focus",
        "activeFocus", "pressed", "containsMouse", "containsPress", "hovered", "mouseX", "mouseY", "down", "count",
        "contentWidth", "contentHeight", "contentX", "contentY", "currentItem", "scale", "transform", "antialiasing",
        "layer", "objectName", "paintedWidth", "paintedHeight", "progress", "status", "position", "visualPosition",
        "background", "contentItem", "padding", "leftPadding", "rightPadding", "topPadding", "bottomPadding",
        "availableWidth", "availableHeight", "baselineOffset", "childrenRect", "lineCount", "truncated", "length",
        "window", "visibleChildren", "smooth", "clip", "z", "spacing",
    ];

    [GeneratedRegex(@"\b(?:var|let|const)\s+([A-Za-z_$][\w$]*)")]
    private static partial Regex Declared();

    [GeneratedRegex(@"function\s*[A-Za-z_$]*[\w$]*\s*\(([^)]*)\)")]
    private static partial Regex FunctionParams();

    [GeneratedRegex(@"(?:\(([^()]*)\)|([A-Za-z_$][\w$]*))\s*=>")]
    private static partial Regex ArrowParams();

    [GeneratedRegex(@"\bid\s*:\s*([A-Za-z_]\w*)")]
    private static partial Regex KeptId();

    [GeneratedRegex(@"^(?:\w+\s+)*(?:function|signal)\s+([A-Za-z_]\w*)")]
    private static partial Regex KeptMember();

    /// <summary>The names read at the start of a reference in JavaScript <paramref name="source"/>, such as
    /// <c>root</c> in <c>root.width / 2</c>, less those the code declares itself.</summary>
    public static List<string> RootNames(string source)
    {
        var declared = new HashSet<string>(Declared().Matches(source).Select(m => m.Groups[1].Value));
        foreach (Match m in FunctionParams().Matches(source))
            foreach (var p in m.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                declared.Add(p.Split('=')[0].Trim());
        foreach (Match m in ArrowParams().Matches(source))
            foreach (var p in (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                declared.Add(p.Split('=')[0].Trim());

        var names = new List<string>();
        var i = 0;
        char previous = '\0';
        while (i < source.Length)
        {
            var c = source[i];
            if (c is '"' or '\'' or '`')
            {
                // Skips a string, with its escapes.
                i++;
                while (i < source.Length && source[i] != c)
                    i += source[i] == '\\' ? 2 : 1;
                i++;
                previous = c;
                continue;
            }
            if (c == '/' && i + 1 < source.Length && source[i + 1] is '/' or '*')
            {
                var end = source[i + 1] == '/' ? source.IndexOf('\n', i) : source.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? source.Length : end + (source[i + 1] == '/' ? 1 : 2);
                continue;
            }
            if (char.IsAsciiLetter(c) || c is '_' or '$')
            {
                var start = i;
                while (i < source.Length && (char.IsAsciiLetterOrDigit(source[i]) || source[i] is '_' or '$'))
                    i++;
                var name = source[start..i];
                var rest = source.AsSpan(i).TrimStart();
                // `a.b` reads b from a, and `{ key: value }` names a key, not a variable.
                var isKey = rest.StartsWith(":") && previous is '{' or ',';
                if (previous != '.' && !isKey && !declared.Contains(name))
                    names.Add(name);
                previous = 'a';
                continue;
            }
            if (char.IsAsciiDigit(c))
            {
                while (i < source.Length && (char.IsAsciiLetterOrDigit(source[i]) || source[i] == '.'))
                    i++;
                previous = '0';
                continue;
            }
            if (!char.IsWhiteSpace(c))
                previous = c;
            i++;
        }
        return names.Distinct().ToList();
    }

    /// <summary>Every problem found in <paramref name="doc"/>, errors first, in file order within each severity.</summary>
    public static List<Diagnostic> Check(SceneDocument doc)
    {
        var output = new List<Diagnostic>();
        var itemNames = new HashSet<string>(doc.AllItems().Select(i => i.Name));
        var kept = new HashSet<string>();
        foreach (var text in doc.AllItems().SelectMany(i => i.Preserved))
        {
            foreach (Match m in KeptId().Matches(text))
                kept.Add(m.Groups[1].Value);
            if (KeptMember().Match(text) is { Success: true } member)
                kept.Add(member.Groups[1].Value);
        }
        var singletons = new HashSet<string>(doc.Types.Singletons.Select(s => s.Name)
            .Concat(doc.Types.Placeholders.Objects.Select(o => o.Name)).Concat(doc.Types.Placeholders.Models.Select(m => m.Name)));
        var anyProp = new HashSet<string>(doc.Types.Types.SelectMany(t => t.Props).SelectMany(p => new[] { p.Name, p.Name.Split('.')[0] }));

        bool HasProp(Item item, string name) =>
            doc.Types.Get(item.TypeName)?.Props.Any(p => p.Name == name || p.Name.StartsWith(name + ".", StringComparison.Ordinal)) == true
            || item.Custom.Any(c => c.Name == name) || item.Props.ContainsKey(name);

        bool Resolves(Item item, string name) =>
            Builtins.Contains(name) || char.IsAsciiLetterUpper(name[0]) || itemNames.Contains(name) || kept.Contains(name)
            || singletons.Contains(name) || CommonProps.Contains(name) || anyProp.Contains(name)
            || HasProp(item, name) || HasProp(doc.Root, name);

        foreach (var item in doc.AllItems())
        {
            var label = item.Name.Length > 0 ? item.Name : item.TypeName;
            foreach (var text in item.Preserved)
            {
                var type = text.Length > 0 && char.IsAsciiLetterUpper(text[0]) ? new string(text.TakeWhile(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.').ToArray()) : null;
                if (type is null)
                    continue;
                var unqualified = type[(type.LastIndexOf('.') + 1)..];
                if (!IsNonVisual(unqualified) && doc.Types.Get(unqualified) is null)
                    output.Add(new Diagnostic(Severity.Warning, item.Id,
                        $"{type} in {label} is not a type the editor knows, so it is kept as code and the 2D view does not draw it."));
            }
            var bindings = item.Props.Where(p => p.Value is PropValue.Binding && !IsHandler(p.Key))
                .Select(p => (p.Key, ((PropValue.Binding)p.Value).Source)).ToList();
            bindings.AddRange(item.Custom.Where(c => c.Value is not null && c.Type != "alias").Select(c => (c.Name, c.Value!)));
            foreach (var state in doc.States)
                foreach (var ((target, prop), value) in state.Overrides)
                    if (target == item.Id && value is PropValue.Binding b)
                        bindings.Add(($"{prop} in {state.Name}", b.Source));
            foreach (var (prop, source) in bindings)
                foreach (var name in RootNames(source).Where(n => !Resolves(item, n)))
                    output.Add(new Diagnostic(Severity.Error, item.Id, $"{label}.{prop}: {name} is not defined."));
        }
        return output.OrderBy(d => d.Severity).ToList();
    }

    /// <summary>Whether <paramref name="name"/> is a signal handler such as <c>onClicked</c>, whose body is not a binding.</summary>
    private static bool IsHandler(string name)
    {
        var last = name[(name.LastIndexOf('.') + 1)..];
        return last.Length > 2 && last.StartsWith("on", StringComparison.Ordinal) && char.IsAsciiLetterUpper(last[2]);
    }
}
