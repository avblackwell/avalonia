using Jint;
using Jint.Native;
using Jint.Runtime.Debugger;

namespace DesignStudio.Runtime;

/// <summary>A frame of the call stack while paused: the function and the file line (from 1) it is at.</summary>
public sealed record DebugFrame(string Function, int Line);

/// <summary>A variable in scope while paused, with its value as text.</summary>
public sealed record DebugVariable(string Name, string Value);

/// <summary>What the debugger does after a pause.</summary>
public enum DebugAction
{
    Continue,
    StepOver,
    StepInto,
    StepOut,
    /// <summary>Runs on without pausing again, so the design can stop.</summary>
    Detach,
}

/// <summary>Where code paused and what it sees: the stack, the variables in scope, and a way to evaluate an
/// expression there.</summary>
public sealed class DebugPause(int line, string function, IReadOnlyList<DebugFrame> stack, IReadOnlyList<DebugVariable> locals,
    Func<string, string> evaluate)
{
    /// <summary>The file line, from 1.</summary>
    public int Line { get; } = line;
    public string Function { get; } = function;
    public IReadOnlyList<DebugFrame> Stack { get; } = stack;
    public IReadOnlyList<DebugVariable> Locals { get; } = locals;

    /// <summary>Evaluates an expression where the code paused, as text; an error reads <c>Error: ...</c>.</summary>
    public string Evaluate(string expression) => evaluate(expression);
}

/// <summary>
/// The QML debugger for Play mode, ported from the Rust editor's <c>debugger</c> module. That one drives Qt's runtime;
/// here the design's handlers and functions run in Jint, so they are compiled at their lines in the file, and Jint's
/// stepping stops at breakpoints set on those lines. A pause calls <see cref="Paused"/>, which returns once the user
/// chooses to continue or step: the editor runs its own message loop meanwhile.
/// </summary>
public sealed class ScriptDebugger
{
    /// <summary>The name the design's code is compiled under.</summary>
    public const string Source = "design.qml";

    private readonly HashSet<int> _breakpoints = [];
    private StepMode _mode = StepMode.None;
    private int _depth;
    private (int Line, int Depth)? _leaving;
    private bool _paused;

    /// <summary>The file's text, which code is found in to know its line.</summary>
    public string Text { get; set; } = "";

    /// <summary>The lines (from 1) to stop at.</summary>
    public IReadOnlyCollection<int> Breakpoints => _breakpoints;

    /// <summary>Called on the engine's thread when code pauses; returns what to do next.</summary>
    public Func<DebugPause, DebugAction>? Paused { get; set; }

    /// <summary>True after <see cref="DebugAction.Detach"/>: code runs on without stopping.</summary>
    public bool Detached { get; private set; }

    public bool IsPaused => _paused;

    public void SetBreakpoint(int line, bool on)
    {
        if (on)
            _breakpoints.Add(line);
        else
            _breakpoints.Remove(line);
    }

    public void ToggleBreakpoint(int line) => SetBreakpoint(line, !_breakpoints.Contains(line));

    /// <summary>Stops at the next statement of the design's code, as Step Into does from a pause.</summary>
    public void BreakAtNext() => _mode = StepMode.Into;

    /// <summary>The line (from 1) where <paramref name="code"/>'s first character is in the file, or null when it is
    /// not there word for word.</summary>
    public int? LineOf(string code)
    {
        var trimmed = code.TrimStart();
        if (trimmed.Length == 0 || Text.Length == 0)
            return null;
        var leading = code[..(code.Length - trimmed.Length)].Count(c => c == '\n');
        var candidates = new List<string> { trimmed.TrimEnd() };
        var first = trimmed.Split('\n')[0].Trim();
        candidates.Add(first);
        if (first.StartsWith('('))
            candidates.Add(first[1..]);
        foreach (var candidate in candidates.Where(c => c.Length > 0))
        {
            var at = Text.IndexOf(candidate, StringComparison.Ordinal);
            if (at >= 0)
            {
                var line = 1 + Text.AsSpan(0, at).Count('\n');
                return Math.Max(1, line - leading);
            }
        }
        return null;
    }

    /// <summary>Code to compile so that <paramref name="code"/>, inside <paramref name="prefix"/>, sits at its line
    /// in the file.</summary>
    internal string Place(string prefix, string code, string suffix) =>
        LineOf(code) is { } line ? new string('\n', line - 1) + prefix + code + suffix : prefix + code + suffix;

    internal StepMode OnStep(Engine engine, DebugInformation info)
    {
        if (Detached || Paused is null || info.Location.SourceFile != Source)
            return StepMode.Into;
        // The wrappers that give code its scope are not the design's statements.
        // A null node is a function returning.
        if (info.CurrentNode is null or Acornima.Ast.WithStatement or Acornima.Ast.ReturnStatement { Argument: Acornima.Ast.FunctionExpression }
            or Acornima.Ast.NonSpecialExpressionStatement { Expression: Acornima.Ast.FunctionExpression })
            return StepMode.Into;
        var line = info.Location.Start.Line;
        var depth = info.CallStack.Count;
        // Several statements on one line pause once.
        if (_leaving is { } leaving && leaving.Line == line && leaving.Depth == depth)
            return StepMode.Into;
        _leaving = null;
        var stop = _mode switch
        {
            StepMode.Into => true,
            StepMode.Over => depth <= _depth,
            StepMode.Out => depth < _depth,
            _ => false,
        } || _breakpoints.Contains(line);
        if (!stop)
            return StepMode.Into;
        var pause = Describe(engine, info, line);
        _paused = true;
        DebugAction action;
        try
        {
            action = Paused(pause);
        }
        finally
        {
            _paused = false;
        }
        _depth = depth;
        _leaving = (line, depth);
        _mode = action switch
        {
            DebugAction.StepOver => StepMode.Over,
            DebugAction.StepInto => StepMode.Into,
            DebugAction.StepOut => StepMode.Out,
            _ => StepMode.None,
        };
        if (action == DebugAction.Detach)
            Detached = true;
        return StepMode.Into;
    }

    private static DebugPause Describe(Engine engine, DebugInformation info, int line)
    {
        var stack = new List<DebugFrame>();
        foreach (var frame in info.CallStack)
        {
            // Jint's frame for the script that defined the code is not a call.
            if (frame.Location.SourceFile != Source || frame.FunctionName == "(anonymous)")
                continue;
            var name = string.IsNullOrEmpty(frame.FunctionName) ? "(handler)" : frame.FunctionName;
            stack.Add(new DebugFrame(name, frame.Location.Start.Line));
        }
        // The innermost frame is where it stopped.
        if (stack.Count > 0)
            stack[0] = stack[0] with { Line = line };
        var locals = new List<DebugVariable>();
        foreach (var scope in info.CurrentScopeChain)
        {
            if (scope.ScopeType is not (DebugScopeType.Local or DebugScopeType.Block or DebugScopeType.Closure or DebugScopeType.Catch))
                continue;
            foreach (var name in scope.BindingNames)
            {
                if (name is "arguments" or "__root" or "__self" || locals.Any(l => l.Name == name))
                    continue;
                locals.Add(new DebugVariable(name, ValueText(engine, scope.GetBindingValue(name) ?? JsValue.Undefined)));
            }
        }
        string Evaluate(string expression)
        {
            try
            {
                return ValueText(engine, engine.Debugger.Evaluate(expression));
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                return $"Error: {(e is DebugEvaluationException { InnerException: { } inner } ? inner.Message : e.Message)}";
            }
        }
        return new DebugPause(line, stack.FirstOrDefault()?.Function ?? "(handler)", stack, locals, Evaluate);
    }

    /// <summary>A value as the Debugger view shows it: strings quoted, objects as JSON, items by their id.</summary>
    internal static string ValueText(Engine engine, JsValue value)
    {
        if (value is ItemObject item)
            return item.ToString();
        if (value.IsString())
            return System.Text.Json.JsonSerializer.Serialize(value.AsString());
        if (value.IsObject() && !value.IsArray() && value.AsObject() is Jint.Native.Function.Function)
            return "function";
        if (value.IsObject())
        {
            try
            {
                var json = new Jint.Native.Json.JsonSerializer(engine).Serialize(value);
                if (!json.IsUndefined())
                    return json.AsString();
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // Cycles and items inside fall back to the plain text below.
            }
        }
        return value.ToString();
    }
}
