using System.Globalization;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using Jint;
using Jint.Native;
using Jint.Native.Function;

namespace DesignStudio.Runtime;

/// <summary>One line printed by the design's code, for the Output view.</summary>
public sealed record ConsoleMessage(string Level, string Text);

/// <summary>
/// Evaluates a design's bindings in an embedded JavaScript engine (Jint), with QML's helpers
/// (<c>qsTr</c>, <c>"%1".arg()</c>, <c>Qt.lighter</c>, ...) and every item reachable by its id.
/// </summary>
public sealed class ScriptRuntime : IBindingEvaluator
{
    private readonly Engine _engine;
    private readonly Dictionary<string, Function> _compiled = new();
    private readonly Dictionary<ItemId, ItemObject> _objects = new();
    private SceneDocument? _namesFor;
    private long _namesRevision = -1;

    public ScriptRuntime() : this(null)
    {
    }

    /// <param name="debugger">Runs the design's code under the debugger: handlers and functions compiled at their
    /// lines, with no time limit, as a pause can last.</param>
    public ScriptRuntime(ScriptDebugger? debugger)
    {
        Debugger = debugger;
        _engine = new Engine(options =>
        {
            options.Strict(false).MaxStatements(100_000).LimitRecursion(256);
            if (debugger is null)
                options.TimeoutInterval(TimeSpan.FromMilliseconds(250));
            else
                options.DebugMode().InitialStepMode(Jint.Runtime.Debugger.StepMode.Into);
        });
        if (debugger is not null)
            _engine.Debugger.Step += (_, info) => debugger.OnStep(_engine, info);
        _engine.SetValue("__print", new Action<string, string>((level, text) => Output.Add(new ConsoleMessage(level, text))));
        _engine.SetValue("__parseColor", new Func<string, double[]?>(ParseColor));
        using var stream = typeof(ScriptRuntime).Assembly.GetManifestResourceStream("prelude.js")!;
        using var reader = new StreamReader(stream);
        _engine.Execute(reader.ReadToEnd());
    }

    /// <summary>The debugger the design's code runs under, if any.</summary>
    public ScriptDebugger? Debugger { get; }

    /// <summary>What <c>console.log</c> and friends printed.</summary>
    public List<ConsoleMessage> Output { get; } = [];

    /// <summary>The running design that code writes to; null while only bindings are evaluated.</summary>
    public PlaySession? Session { get; internal set; }

    /// <summary>The layout being evaluated; items read their values from it.</summary>
    internal SceneLayout? Layout { get; private set; }

    /// <summary>The time spent running bindings and handlers so far, for the Performance view.</summary>
    public TimeSpan ScriptTime => System.Diagnostics.Stopwatch.GetElapsedTime(0, _scriptTicks);

    private long _scriptTicks;
    private int _scriptDepth;
    private long _scriptStart;

    private void Enter()
    {
        if (_scriptDepth++ == 0)
            _scriptStart = System.Diagnostics.Stopwatch.GetTimestamp();
    }

    private void Leave()
    {
        if (--_scriptDepth == 0)
            _scriptTicks += System.Diagnostics.Stopwatch.GetTimestamp() - _scriptStart;
    }

    public object? Evaluate(SceneLayout layout, ItemId self, string source)
    {
        var previous = Layout;
        Layout = layout;
        Enter();
        try
        {
            BindNames(layout);
            SyncGlobals(layout.Globals);
            var fn = Compile(source);
            var result = _engine.Call(fn, JsValue.Undefined, [ObjectFor(layout.Document.RootId), ObjectFor(self)]);
            return FromJs(result);
        }
        finally
        {
            Leave();
            Layout = previous;
            // A component's file evaluated inside another binding names its own items: name the outer ones again.
            if (previous is not null)
            {
                BindNames(previous);
                SyncGlobals(previous.Globals);
            }
        }
    }

    /// <summary>Runs a script, such as a handler body, with <paramref name="self"/> in scope.</summary>
    public void Run(SceneLayout layout, ItemId self, string script)
    {
        var previous = Layout;
        Layout = layout;
        Enter();
        try
        {
            RunCore(layout, self, script);
        }
        finally
        {
            Leave();
            Layout = previous;
            if (previous is not null)
            {
                BindNames(previous);
                SyncGlobals(previous.Globals);
            }
        }
    }

    private void RunCore(SceneLayout layout, ItemId self, string script)
    {
        BindNames(layout);
        SyncGlobals(layout.Globals);
        var fn = (Debugger is { } debugger
            ? _engine.Evaluate(debugger.Place("(function (__root, __self) { with (__root) with (__self) { ", script, "\n } })"), ScriptDebugger.Source)
            : _engine.Evaluate($"(function (__root, __self) {{ with (__root) with (__self) {{ {script}\n }} }})")).AsFunctionInstance();
        _engine.Call(fn, JsValue.Undefined, [ObjectFor(layout.Document.RootId), ObjectFor(self)]);
    }

    internal ItemObject ObjectFor(ItemId id)
    {
        if (!_objects.TryGetValue(id, out var obj))
            _objects[id] = obj = new ItemObject(_engine, this, id);
        return obj;
    }

    /// <summary>Makes every item reachable by its id, as QML's scope does.</summary>
    private void BindNames(SceneLayout layout)
    {
        var doc = layout.Document;
        // Each checks its own inputs: simulated data changes the singletons without a document change.
        DefineSingletons(doc.Types.Singletons, doc.Types.Placeholders);
        DefineTokens(doc.Types.Tokens);
        DefineTranslation(doc.Types.Translation);
        if (ReferenceEquals(doc, _namesFor) && doc.Revision == _namesRevision && ReferenceEquals(layout.Outer, _namesOuter))
            return;
        foreach (var name in _boundNames)
            _engine.Global.Delete(name);
        _boundNames.Clear();
        // A delegate sees the ids of the file its view is in, and its own over them.
        var outers = new List<SceneLayout>();
        for (var o = layout.Outer; o is not null; o = o.Outer)
            outers.Insert(0, o);
        foreach (var outer in outers)
            foreach (var item in outer.Document.AllItems())
                Bind(item.Name, new ItemObject(_engine, this, item.Id, outer));
        foreach (var item in doc.AllItems())
            Bind(item.Name, ObjectFor(item.Id));
        _namesFor = doc;
        _namesRevision = doc.Revision;
        _namesOuter = layout.Outer;

        void Bind(string name, ItemObject obj)
        {
            _engine.SetValue(name, obj);
            _boundNames.Add(name);
        }
    }

    private SceneLayout? _namesOuter;
    private readonly HashSet<string> _boundNames = [];

    /// <summary>Names an object kept as code, such as a timeline, whose members the session reads and writes.</summary>
    public void DefineHostObject(string name, Func<string, object?> get, Action<string, object?> set, IReadOnlyDictionary<string, Action> methods,
        IReadOnlyDictionary<string, Func<object?[], object?>>? functions = null) =>
        _engine.SetValue(name, new HostObject(_engine, get, set, methods, functions, ToJsDeep));

    /// <summary>Defines a plain global value, such as a kept Component's id naming itself for a Loader.</summary>
    public void DefineGlobal(string name, object? value) => _engine.SetValue(name, ToJs(value));

    /// <summary>Sets a global such as <c>mouse</c> or <c>event</c> that a handler reads, as a plain object.</summary>
    public void SetEventGlobal(string name, IReadOnlyDictionary<string, object?> values) => _engine.SetValue(name, ToJsDeep(values));

    /// <summary>Sets a global, such as a signal's parameter for its handler.</summary>
    public void SetGlobal(string name, object? value) => _engine.SetValue(name, ToJs(value));

    /// <summary>Reads back a field of a global set by <see cref="SetEventGlobal"/>, such as <c>event.accepted</c>.</summary>
    public object? ReadEventGlobal(string name, string field) =>
        _engine.Global.Get(name) is { } obj && obj.IsObject() ? FromJs(obj.AsObject().Get(field)) : null;

    private IReadOnlyDictionary<string, object?>? _globals;

    /// <summary>Defines the names a delegate sees, such as its row's roles, <c>index</c> and <c>model</c>, and removes
    /// those of the last layout.</summary>
    private void SyncGlobals(IReadOnlyDictionary<string, object?>? globals)
    {
        if (ReferenceEquals(globals, _globals))
            return;
        if (_globals is { } old)
            foreach (var name in old.Keys)
                _engine.Global.Delete(name);
        _globals = globals;
        if (globals is null)
            return;
        foreach (var (name, value) in globals)
            _engine.SetValue(name, ToJsDeep(value));
    }

    private JsValue ToJsDeep(object? value) => value switch
    {
        IReadOnlyDictionary<string, object?> map => ObjectOf(map),
        IEnumerable<object?> list when value is not string => new JsArray(_engine, list.Select(ToJsDeep).ToArray()),
        _ => ToJs(value),
    };

    private JsObject ObjectOf(IEnumerable<KeyValuePair<string, object?>> map)
    {
        var obj = new JsObject(_engine);
        foreach (var (key, v) in map)
            // A row's `model` is the row itself; other nested maps, such as wheel.angleDelta, are objects.
            if (!ReferenceEquals(v, map))
                obj.Set(key, ToJsDeep(v));
        return obj;
    }

    private IReadOnlyList<DesignStudio.Scene.Projects.Singleton>? _singletons;
    private IReadOnlyList<DesignStudio.Scene.Projects.Singleton>? _projectSingletons;
    private DesignStudio.Scene.Projects.PlaceholderData? _placeholders;

    /// <summary>Makes the project's singletons, such as <c>Constants</c>, globals. Each property is evaluated in the
    /// singleton's scope; twice, so one singleton can read another.</summary>
    private void DefineSingletons(IReadOnlyList<DesignStudio.Scene.Projects.Singleton> projectSingletons, DesignStudio.Scene.Projects.PlaceholderData placeholders)
    {
        if (ReferenceEquals(projectSingletons, _projectSingletons) && ReferenceEquals(placeholders, _placeholders))
            return;
        if (_singletons is { } old)
            foreach (var s in old)
                _engine.Global.Delete(s.Name);
        if (_placeholders is { } oldData)
            foreach (var m in oldData.Models)
                _engine.Global.Delete(m.Name);
        _projectSingletons = projectSingletons;
        _placeholders = placeholders;
        // Tokens are defined again after, over any generated singleton of the same name.
        _tokens = null;
        // Placeholder objects from dummydata/ read like singletons; a project singleton wins.
        IReadOnlyList<DesignStudio.Scene.Projects.Singleton> singletons =
            [.. projectSingletons, .. placeholders.Objects.Where(o => projectSingletons.All(s => s.Name != o.Name))];
        _singletons = singletons;
        foreach (var model in placeholders.Models)
        {
            if (_engine.Global.Get(model.Name) is HostObject)
                continue;
            // A placeholder ListModel's count, for bindings such as `people.count`; Play mode makes it a live model.
            var holder = new JsObject(_engine);
            holder.Set("count", model.Elements.Count);
            _engine.SetValue(model.Name, holder);
        }
        foreach (var singleton in singletons)
            _engine.SetValue(singleton.Name, new JsObject(_engine));
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var singleton in singletons)
            {
                var target = _engine.Global.Get(singleton.Name);
                foreach (var (prop, source) in singleton.Properties)
                {
                    try
                    {
                        var fn = _engine.Evaluate($"(function (__s) {{ with (__s) {{ return ({source}\n); }} }})").AsFunctionInstance();
                        target.AsObject().Set(prop, _engine.Call(fn, JsValue.Undefined, [target]));
                    }
                    catch (Exception e) when (e is not OutOfMemoryException)
                    {
                        // Left unset: bindings that read it fail as they would for any unknown value.
                    }
                }
            }
        }
    }

    private IReadOnlyDictionary<string, PropValue>? _tokens;
    private IReadOnlyDictionary<string, string>? _translation;

    /// <summary>What <c>qsTr</c> returns for each source text while a language is previewed.</summary>
    private void DefineTranslation(IReadOnlyDictionary<string, string> translation)
    {
        if (ReferenceEquals(translation, _translation))
            return;
        _translation = translation;
        var obj = new JsObject(_engine);
        foreach (var (key, text) in translation)
            obj.Set(key, text);
        _engine.SetValue("__translations", obj);
    }

    /// <summary>Makes design tokens globals: <c>Brand.colors.primary</c> reads the active mode's value. They win
    /// over the generated singletons, whose values switch on a theme the editor does not run.</summary>
    private void DefineTokens(IReadOnlyDictionary<string, PropValue> tokens)
    {
        if (ReferenceEquals(tokens, _tokens))
            return;
        if (_tokens is { } old)
            foreach (var name in old.Keys.Select(k => k.Split('.')[0]).Distinct())
                _engine.Global.Delete(name);
        _tokens = tokens;
        foreach (var collection in tokens.GroupBy(t => t.Key.Split('.')[0]))
        {
            var holder = new JsObject(_engine);
            foreach (var category in collection.GroupBy(t => t.Key.Split('.')[1]))
            {
                var group = new JsObject(_engine);
                foreach (var (path, value) in category)
                    group.Set(path.Split('.')[2], ToJs(value switch
                    {
                        PropValue.Color c => c.Value.ToHex(),
                        PropValue.Number n => n.Value,
                        PropValue.Bool b => b.Value,
                        _ => value.Display(),
                    }));
                holder.Set(category.Key, group);
            }
            _engine.SetValue(collection.Key, holder);
        }
    }

    private Function Compile(string source)
    {
        if (_compiled.TryGetValue(source, out var fn))
            return fn;
        var trimmed = source.Trim();
        // `{ ... return x }` is a block binding; anything else is an expression.
        var body = trimmed.StartsWith('{') ? trimmed : $"return ({trimmed}\n);";
        // The file's root comes after the item in scope, as in a QML component.
        fn = _engine.Evaluate($"(function (__root, __self) {{ with (__root) with (__self) {body} }})").AsFunctionInstance();
        _compiled[source] = fn;
        return fn;
    }

    internal static object? FromJsValue(JsValue value) => FromJs(value);

    /// <summary>A function the item declares, such as <c>function greet() { ... }</c>, bound to its scope.</summary>
    internal JsValue FunctionFor(ItemId id, string declaration)
    {
        var key = $"{id}\n{declaration}";
        if (!_functions.TryGetValue(key, out var fn))
        {
            var factory = (Debugger is { } debugger
                ? _engine.Evaluate(debugger.Place("(function (__root, __self) { with (__root) with (__self) return (", declaration, "\n); })"), ScriptDebugger.Source)
                : _engine.Evaluate($"(function (__root, __self) {{ with (__root) with (__self) return ({declaration}\n); }})")).AsFunctionInstance();
            fn = _engine.Call(factory, JsValue.Undefined, [ObjectFor(Layout!.Document.RootId), ObjectFor(id)]);
            _functions[key] = fn;
        }
        return fn;
    }

    private readonly Dictionary<string, JsValue> _functions = new();

    internal static JsValue ToJs(object? value) => value switch
    {
        null => JsValue.Undefined,
        double d => d,
        bool b => b,
        string s => s,
        Rgba c => c.ToHex(),
        _ => value.ToString() ?? "",
    };

    private static object? FromJs(JsValue value)
    {
        if (value.IsNumber())
            return value.AsNumber();
        if (value.IsBoolean())
            return value.AsBoolean();
        if (value.IsString())
            return value.AsString();
        if (value.IsNull() || value.IsUndefined())
            return null;
        if (value is ItemObject item)
            return item.Id;
        // An object such as `{ name: "Kiwi" }` passed to a model's append(): its fields.
        if (value is JsObject plain)
        {
            var map = new Dictionary<string, object?>();
            foreach (var key in plain.GetOwnPropertyKeys(Jint.Runtime.Types.String))
                map[key.AsString()] = FromJs(plain.Get(key));
            return map;
        }
        // A model such as ["Red", "Green"]: its entries.
        if (value.IsArray())
        {
            var array = value.AsArray();
            var list = new List<object?>((int)array.Length);
            for (uint i = 0; i < array.Length; i++)
                list.Add(FromJs(array[i]));
            return list;
        }
        return value.ToString();
    }

    internal static double[]? ParseColor(string text) =>
        Rgba.Parse(text) is { } c ? [c.R, c.G, c.B, c.A] : null;

    /// <summary>Formats a number as QML's <c>toString</c> does, for tests and the Output view.</summary>
    public static string Format(double d) => d.ToString(CultureInfo.InvariantCulture);
}
