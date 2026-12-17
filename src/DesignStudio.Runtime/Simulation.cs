using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DesignStudio.Scene;
using DesignStudio.Scene.Projects;
using DesignStudio.Scene.Qml;
using Jint;
using Jint.Native;

namespace DesignStudio.Runtime;

/// <summary>
/// Simulated data, ported from the Rust editor's <c>simulation.rs</c>: the project's singletons and placeholder objects
/// that have code, such as a <c>Timer</c>, a function, a change handler or an imported script, run in a JavaScript
/// engine against a clock the editor advances. Their properties' current values are published as literal singletons,
/// so a design that shows <c>Values.speed</c> moves while it is edited.
/// </summary>
public sealed partial class Simulation
{
    private readonly Engine _engine;
    private readonly IReadOnlyList<Singleton> _baseSingletons;
    private readonly PlaceholderData _basePlaceholders;
    private readonly List<string> _simulated;
    private Dictionary<string, List<(string Prop, string Source)>> _published = new();

    /// <summary>The time simulated so far, in milliseconds.</summary>
    public double Clock { get; private set; }

    /// <summary>Whether any timer can move the values; the editor shows its run button only then.</summary>
    public bool HasTimers { get; }

    /// <summary>The names of the objects that run, such as <c>Values</c>.</summary>
    public IReadOnlyList<string> Objects => _simulated;

    /// <summary>What failed while running, such as a handler that threw, without repeats.</summary>
    public List<string> Errors { get; } = [];

    /// <summary>The singletons as they are now: the simulated ones with literal values.</summary>
    public IReadOnlyList<Singleton> Singletons { get; private set; }

    /// <summary>The placeholder data as it is now: the simulated objects with literal values.</summary>
    public PlaceholderData Placeholders { get; private set; }

    private Simulation(IReadOnlyList<Singleton> singletons, PlaceholderData placeholders, List<Singleton> run)
    {
        _baseSingletons = singletons;
        _basePlaceholders = placeholders;
        _simulated = run.Select(s => s.Name).ToList();
        Singletons = singletons;
        Placeholders = placeholders;
        _engine = new Engine(options => options
            .Strict(false)
            .TimeoutInterval(TimeSpan.FromMilliseconds(250))
            .MaxStatements(200_000)
            .LimitRecursion(256));
        _engine.SetValue("__print", new Action<string, string>((_, _) => { }));
        _engine.SetValue("__parseColor", new Func<string, double[]?>(ScriptRuntime.ParseColor));
        _engine.SetValue("__simError", new Action<string>(Error));
        using (var stream = typeof(ScriptRuntime).Assembly.GetManifestResourceStream("prelude.js")!)
        using (var reader = new StreamReader(stream))
            _engine.Execute(reader.ReadToEnd());
        _engine.Execute(Helpers);

        // The others read like plain objects, so a script can use Constants.
        var names = run.Select(s => s.Name).ToHashSet();
        var all = singletons.Concat(placeholders.Objects.Where(o => singletons.All(s => s.Name != o.Name))).ToList();
        foreach (var plain in all.Where(s => !names.Contains(s.Name)))
            _engine.Execute($"var {plain.Name} = {{}};");
        foreach (var plain in all.Where(s => !names.Contains(s.Name)))
            foreach (var (prop, source) in plain.Properties)
                Try($"{plain.Name}.{prop}", () => _engine.Execute(
                    $"(function () {{ with ({plain.Name}) {{ {plain.Name}[{Js(prop)}] = ({source}\n); }} }})();"));

        foreach (var singleton in run)
            _engine.Execute($"var {singleton.Name} = __sim.self({Js(singleton.Name)}, false);");
        foreach (var singleton in run)
            Try(singleton.Name, () => Build(singleton));
        Try("Component.onCompleted", () => _engine.Execute("__sim.start();"));
        HasTimers = _engine.Evaluate("__sim.timers.length").AsNumber() > 0;
        Publish();
    }

    /// <summary>The simulation for a file's types, or null when no singleton or placeholder object has code to run.</summary>
    public static Simulation? For(TypeRegistry types) => For(types.Singletons, types.Placeholders);

    public static Simulation? For(IReadOnlyList<Singleton> singletons, PlaceholderData placeholders)
    {
        var run = singletons.Concat(placeholders.Objects.Where(o => singletons.All(s => s.Name != o.Name)))
            .Where(s => s.File is { } file && IsIdentifier(s.Name) && Runs(file)).ToList();
        return run.Count == 0 ? null : new Simulation(singletons, placeholders, run);
    }

    /// <summary>Whether a file has code to run: a timer, a function, a handler or an imported script.</summary>
    public static bool Runs(QmlFile file) => ScriptImports(file.Header).Any() || Runs(file.Root);

    private static bool Runs(QmlObject obj) => obj.Members.Any(m => m.Kind switch
    {
        QmlMemberKind.Object { Value: var child } => child.TypeName == "Timer" || Runs(child),
        QmlMemberKind.Property { Value: QmlValue.Object { Value: var child } } => child.TypeName == "Timer" || Runs(child),
        QmlMemberKind.Property { Name: var name } => IsHandler(name),
        QmlMemberKind.Other => Function().IsMatch(m.Text) || DeclaredObject(m.Text) is { } value && (value.TypeName == "Timer" || Runs(value)),
        _ => false,
    });

    /// <summary>Moves the clock on: timers fire and handlers run. True when a published value changed.</summary>
    public bool Advance(double milliseconds)
    {
        if (milliseconds <= 0)
            return false;
        Clock += milliseconds;
        Try("Timer", () => _engine.Invoke("__simAdvance", milliseconds));
        return Publish();
    }

    /// <summary>The current values of one simulated object, as JavaScript literals, by property.</summary>
    public IReadOnlyList<(string Prop, string Source)> Values(string name) =>
        _published.TryGetValue(name, out var values) ? values : [];

    private bool Publish()
    {
        var now = new Dictionary<string, List<(string, string)>>();
        foreach (var name in _simulated)
        {
            var values = new List<(string, string)>();
            string json;
            try
            {
                json = _engine.Invoke("__simValues", name).AsString();
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Error($"{name}: {e.Message}");
                continue;
            }
            foreach (var line in json.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var tab = line.IndexOf('\t');
                values.Add((line[..tab], line[(tab + 1)..]));
            }
            now[name] = values;
        }
        var changed = now.Count != _published.Count
            || now.Any(kv => !_published.TryGetValue(kv.Key, out var old) || !old.SequenceEqual(kv.Value));
        if (!changed)
            return false;
        _published = now;
        Singleton Literal(Singleton s) => now.TryGetValue(s.Name, out var values)
            // A property whose value can't be written as a literal, such as a Timer, keeps its source.
            ? s with { Properties = [.. values, .. s.Properties.Where(p => values.All(v => v.Item1 != p.Prop))] }
            : s;
        Singletons = _baseSingletons.Select(Literal).ToList();
        Placeholders = _basePlaceholders with { Objects = _basePlaceholders.Objects.Select(Literal).ToList() };
        return true;
    }

    private void Try(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Error($"{what}: {e.Message}");
        }
    }

    private void Error(string message)
    {
        if (Errors.Count < 20 && !Errors.Contains(message))
            Errors.Add(message);
    }

    // ---- Building objects ----

    private int _next;

    private void Build(Singleton singleton)
    {
        var file = singleton.File!;
        var folder = singleton.Path is { } path ? System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)) : null;
        // Imported scripts are namespaces the object's code sees, such as JS.speedTimer().
        var scope = $"__scope{_next++}";
        _engine.Execute($"var {scope} = {{}};");
        foreach (var (script, alias) in ScriptImports(file.Header))
        {
            if (folder is null || Components.Read(System.IO.Path.Combine(folder, script)) is not { } text)
            {
                Error($"{singleton.Name}: cannot read {script}");
                continue;
            }
            Try(script, () => _engine.Execute($"{scope}[{Js(alias)}] = {ScriptNamespace(text)};"));
        }
        var objects = new List<(string Self, QmlObject Obj)>();
        Collect(singleton.Name, file.Root, scope, objects);
        foreach (var (self, obj) in objects)
            Try(singleton.Name, () => _engine.Execute(Define(self, obj, scope, singleton.Name)));
    }

    /// <summary>Makes a JavaScript object for <paramref name="obj"/> and each object inside it, named in the ids
    /// scope by their id.</summary>
    private void Collect(string self, QmlObject obj, string scope, List<(string, QmlObject)> objects)
    {
        objects.Add((self, obj));
        if (Id(obj) is { } id)
            _engine.Execute($"{scope}[{Js(id)}] = {self};");
        foreach (var member in obj.Members)
        {
            (QmlObject? child, string? prop) = member.Kind switch
            {
                QmlMemberKind.Object { Value: var o } => (o, null),
                QmlMemberKind.Property { Name: var n, Value: QmlValue.Object { Value: var o } } => (o, n),
                QmlMemberKind.Other when DeclaredObject(member.Text) is { } o =>
                    (o, QmlReader.PropertyDeclaration().Match(member.Text).Groups["name"].Value),
                _ => ((QmlObject?)null, (string?)null),
            };
            if (child is null)
                continue;
            var name = $"__obj{_next++}";
            _engine.Execute($"var {name} = __sim.self({Js(child.TypeName)}, {(child.TypeName == "Timer" ? "true" : "false")});");
            if (prop is not null)
                _engine.Execute($"__sim.prop({self}, {Js(prop)}, null, {name});");
            Collect(name, child, scope, objects);
        }
    }

    /// <summary>The code that gives an object its properties, bindings, functions, signals and handlers. Code runs in
    /// QML's scope: the object's own properties, then the root's, then ids and imported scripts.</summary>
    private static string Define(string self, QmlObject obj, string scope, string root)
    {
        var bindings = new List<(string Name, string Source)>();
        var declared = new List<(string Name, string Type)>();
        var functions = new List<string>();
        var signals = new List<(string Name, string Params)>();
        var handlers = new List<(string Name, string Source)>();
        foreach (var member in obj.Members)
        {
            switch (member.Kind)
            {
                case QmlMemberKind.Property { Name: "id" }:
                    break;
                case QmlMemberKind.Property { Name: var name, Value: QmlValue.Expr { Source: var source } } when IsHandler(name):
                    handlers.Add((name, source.Trim()));
                    break;
                case QmlMemberKind.Property { Name: var name, Value: QmlValue.Expr { Source: var source } } when !name.Contains('.'):
                    bindings.Add((name, source.Trim()));
                    break;
                case QmlMemberKind.Other:
                    if (QmlReader.PropertyDeclaration().Match(member.Text) is { Success: true } d)
                    {
                        var name = d.Groups["name"].Value;
                        declared.Add((name, d.Groups["type"].Value));
                        if (d.Groups["value"].Success && ObjectValue(d.Groups["value"].Value) is null)
                            bindings.Add((name, d.Groups["value"].Value.Trim()));
                    }
                    else if (Function().Match(member.Text) is { Success: true })
                        functions.Add(member.Text.Trim());
                    else if (Signal().Match(member.Text) is { Success: true } s)
                        signals.Add((s.Groups["name"].Value, s.Groups["params"].Value));
                    break;
            }
        }
        var js = new StringBuilder();
        js.Append("(function (__self, __root, __ids) { with (__ids) { with (__root) { with (__self) {\n");
        foreach (var (name, type) in declared)
            js.Append($"__sim.prop(__self, {Js(name)}, null, {Default(type)});\n");
        foreach (var (name, source) in bindings)
            js.Append($"__sim.prop(__self, {Js(name)}, function () {{ return ({source}\n); }});\n");
        foreach (var function in functions)
            js.Append($"__sim.method(__self, ({function}\n));\n");
        foreach (var (name, parameters) in signals)
        {
            var args = string.Join(", ", parameters.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "").Where(IsIdentifier));
            js.Append($"__sim.signal(__self, {Js(name)}, {Js(args)});\n");
        }
        foreach (var (name, source) in handlers)
        {
            var signal = name.StartsWith("Component.", StringComparison.Ordinal) ? name : char.ToLowerInvariant(name[2]) + name[3..];
            var args = signals.FirstOrDefault(s => s.Name == signal).Params is { Length: > 0 } p
                ? string.Join(", ", p.Split(',').Select(a => a.Trim().Split(' ').Last()).Where(IsIdentifier))
                : "";
            var body = FunctionLike().IsMatch(source)
                ? $"var __f = ({source}\n); if (typeof __f === 'function') return __f.apply(this, arguments);"
                : source.StartsWith('{') ? source : $"{source}\n;";
            js.Append($"__sim.handler(__self, {Js(name)}, function ({args}) {{ {body} }});\n");
        }
        js.Append($"}} }} }} }})({self}, {root}, {scope});\n");
        return js.ToString();
    }

    private static string Default(string type) => type switch
    {
        "int" or "real" or "double" or "float" => "0",
        "bool" => "false",
        "string" or "url" => "\"\"",
        "color" => "\"#000000\"",
        "list" => "[]",
        _ when type.StartsWith("list<", StringComparison.Ordinal) => "[]",
        _ => "undefined",
    };

    private static string? Id(QmlObject obj) => obj.Members.Select(m => m.Kind).OfType<QmlMemberKind.Property>()
        .FirstOrDefault(p => p.Name == "id")?.Value is QmlValue.Expr e && IsIdentifier(e.Source.Trim()) ? e.Source.Trim() : null;

    /// <summary>The object a declaration such as <c>property Timer t: Timer { ... }</c> holds.</summary>
    private static QmlObject? DeclaredObject(string text) =>
        QmlReader.PropertyDeclaration().Match(text) is { Success: true } d && d.Groups["value"].Success
            ? ObjectValue(d.Groups["value"].Value) : null;

    /// <summary>An object written as a property's value, such as <c>Timer { ... }</c>.</summary>
    private static QmlObject? ObjectValue(string source)
    {
        source = source.Trim();
        if (!ObjectStart().IsMatch(source))
            return null;
        try
        {
            return QmlParser.Parse(source).Root;
        }
        catch (QmlSyntaxException)
        {
            return null;
        }
    }

    private static bool IsHandler(string name) =>
        name == "Component.onCompleted" || (name.Length > 2 && name.StartsWith("on", StringComparison.Ordinal) && char.IsAsciiLetterUpper(name[2]) && !name.Contains('.'));

    private static bool IsIdentifier(string name) =>
        name.Length > 0 && (char.IsAsciiLetter(name[0]) || name[0] is '_' or '$') && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '$');

    /// <summary>The scripts a header imports, as <c>import "logic.js" as Logic</c>.</summary>
    public static IEnumerable<(string Script, string Alias)> ScriptImports(string header) =>
        ScriptImport().Matches(header).Select(m => (m.Groups["file"].Value, m.Groups["alias"].Value));

    /// <summary>A script's top-level functions and variables as an object, as QML imports it.</summary>
    private static string ScriptNamespace(string text)
    {
        text = Regex.Replace(text, @"^\s*\.(pragma|import)\b.*$", "", RegexOptions.Multiline);
        var names = TopLevel().Matches(text).Select(m => m.Groups["name"].Value).Distinct().ToList();
        // Getters, so the namespace sees a variable the script changes later.
        var getters = string.Join(", ", names.Select(n => $"get {n}() {{ return {n}; }}, set {n}(v) {{ {n} = v; }}"));
        return $"(function () {{\n{text}\n;return {{ {getters} }}; }})()";
    }

    private static string Js(string text) => System.Text.Json.JsonSerializer.Serialize(text);

    [GeneratedRegex(@"^function\s+\w+\s*\(")]
    private static partial Regex Function();

    [GeneratedRegex(@"^signal\s+(?<name>\w+)\s*(?:\((?<params>[^)]*)\))?")]
    private static partial Regex Signal();

    [GeneratedRegex(@"^(?:function\b|\([^)]*\)\s*=>|\w+\s*=>)")]
    private static partial Regex FunctionLike();

    [GeneratedRegex(@"^[A-Z][\w]*(?:\.[A-Z]\w*)*\s*\{")]
    private static partial Regex ObjectStart();

    [GeneratedRegex(@"^\s*import\s+""(?<file>[^""]+\.m?js)""\s+as\s+(?<alias>\w+)", RegexOptions.Multiline)]
    private static partial Regex ScriptImport();

    [GeneratedRegex(@"^(?:function\s+(?<name>\w+)|(?:var|let|const)\s+(?<name>\w+))", RegexOptions.Multiline)]
    private static partial Regex TopLevel();

    private const string Helpers = """
        if (!Qt.binding) Qt.binding = function (f) { f.__binding = true; return f; };
        var __sim = {
            objects: [], timers: [], watched: [], completed: [],
            self: function (type, timer) {
                var self = {};
                Object.defineProperty(self, "__props", { value: [], enumerable: false });
                __sim.objects.push(self);
                if (timer) {
                    __sim.prop(self, "interval", null, 1000);
                    __sim.prop(self, "running", null, false);
                    __sim.prop(self, "repeat", null, false);
                    __sim.prop(self, "triggeredOnStart", null, false);
                    Object.defineProperty(self, "__elapsed", { value: 0, writable: true, enumerable: false });
                    self.start = function () { if (!self.running) { self.__elapsed = 0; self.running = true; if (self.triggeredOnStart) __sim.fire(self); } };
                    self.stop = function () { self.running = false; self.__elapsed = 0; };
                    self.restart = function () { self.running = false; self.start(); };
                    __sim.signal(self, "triggered", "");
                    __sim.timers.push(self);
                }
                return self;
            },
            prop: function (self, name, binding, value) {
                var existing = Object.getOwnPropertyDescriptor(self, name);
                if (existing && existing.get && existing.get.__state) {
                    if (binding) existing.get.__state.b = binding; else if (value !== undefined) existing.get.__state.v = value;
                    return;
                }
                var s = { v: value, b: binding, busy: false };
                var get = function () {
                    if (s.b && !s.busy) {
                        s.busy = true;
                        try { s.v = s.b.call(self); } catch (e) { __simError(name + ": " + e); } finally { s.busy = false; }
                    }
                    return s.v;
                };
                get.__state = s;
                Object.defineProperty(self, name, {
                    enumerable: true, configurable: true, get: get,
                    set: function (v) {
                        if (typeof v === "function" && v.__binding) { s.b = v; return; }
                        s.b = null; s.v = v;
                    }
                });
                self.__props.push(name);
                __sim.watched.push({ self: self, name: name, last: undefined, handler: null });
            },
            method: function (self, f) {
                Object.defineProperty(self, f.name, { value: f, enumerable: false, writable: true, configurable: true });
            },
            signal: function (self, name, args) {
                var handlerName = "on" + name.charAt(0).toUpperCase() + name.slice(1);
                var emit = function () {
                    var h = self["__" + handlerName];
                    if (h) h.apply(self, arguments);
                };
                Object.defineProperty(self, name, { value: emit, enumerable: false, writable: true, configurable: true });
            },
            handler: function (self, name, f) {
                if (name === "Component.onCompleted") { __sim.completed.push({ self: self, f: f }); return; }
                Object.defineProperty(self, "__" + name, { value: f, enumerable: false, writable: true, configurable: true });
                var prop = name.charAt(2).toLowerCase() + name.slice(3);
                if (/Changed$/.test(prop)) {
                    prop = prop.slice(0, -7);
                    for (var i = 0; i < __sim.watched.length; i++) {
                        var w = __sim.watched[i];
                        if (w.self === self && w.name === prop) w.handler = f;
                    }
                }
            },
            key: function (v) {
                if (v !== null && typeof v === "object") { try { return "o" + JSON.stringify(v); } catch (e) { return v; } }
                return v;
            },
            settle: function () {
                for (var pass = 0; pass < 8; pass++) {
                    var fired = false;
                    for (var i = 0; i < __sim.watched.length; i++) {
                        var w = __sim.watched[i];
                        var k = __sim.key(w.self[w.name]);
                        if (k === w.last || (k !== k && w.last !== w.last)) continue;
                        w.last = k;
                        if (w.handler) {
                            fired = true;
                            try { w.handler.call(w.self); } catch (e) { __simError("on" + w.name + "Changed: " + e); }
                        }
                    }
                    if (!fired) return;
                }
            },
            fire: function (timer) {
                try { timer.triggered(); } catch (e) { __simError("onTriggered: " + e); }
                __sim.settle();
            },
            start: function () {
                // Values as they start are not changes.
                for (var i = 0; i < __sim.watched.length; i++) __sim.watched[i].last = __sim.key(__sim.watched[i].self[__sim.watched[i].name]);
                for (var j = 0; j < __sim.completed.length; j++) {
                    try { __sim.completed[j].f.call(__sim.completed[j].self); } catch (e) { __simError("Component.onCompleted: " + e); }
                }
                __sim.settle();
                for (var t = 0; t < __sim.timers.length; t++)
                    if (__sim.timers[t].running && __sim.timers[t].triggeredOnStart) __sim.fire(__sim.timers[t]);
            }
        };
        function __simAdvance(ms) {
            for (var i = 0; i < __sim.timers.length; i++) {
                var t = __sim.timers[i];
                if (!t.running) { t.__elapsed = 0; continue; }
                t.__elapsed += ms;
                for (var n = 0; n < 1000 && t.running; n++) {
                    var interval = Math.max(1, Number(t.interval) || 0);
                    if (t.__elapsed < interval) break;
                    t.__elapsed -= interval;
                    if (!t.repeat) t.running = false;
                    __sim.fire(t);
                }
            }
            __sim.settle();
        }
        function __simValues(name) {
            var self = globalThis[name], out = "";
            for (var i = 0; i < self.__props.length; i++) {
                var v = self[self.__props[i]];
                if (v === undefined || typeof v === "function" || (v !== null && typeof v === "object" && v.__props)) continue;
                var text;
                try { text = JSON.stringify(v); } catch (e) { continue; }
                if (text === undefined) continue;
                out += self.__props[i] + "\t" + text + "\n";
            }
            return out;
        }
        """;
}
