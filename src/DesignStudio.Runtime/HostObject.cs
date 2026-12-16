using Jint;
using Jint.Native;
using Jint.Native.Object;
using Jint.Runtime.Descriptors;
using Jint.Runtime.Interop;

namespace DesignStudio.Runtime;

/// <summary>An object the running design names but the editor keeps as code, such as a <c>Timeline</c> or a
/// <c>TimelineAnimation</c>: reading and writing its members goes to the session.</summary>
internal sealed class HostObject(Engine engine, Func<string, object?> get, Action<string, object?> set,
    IReadOnlyDictionary<string, Action> methods, IReadOnlyDictionary<string, Func<object?[], object?>>? functions = null,
    Func<object?, JsValue>? toJs = null) : ObjectInstance(engine)
{
    private static string? Name(JsValue property) => property.IsString() ? property.AsString() : null;

    public override JsValue Get(JsValue property, JsValue receiver)
    {
        if (Name(property) is { } name)
        {
            if (methods.TryGetValue(name, out var method))
                return new ClrFunction(Engine, name, (_, _) =>
                {
                    method();
                    return JsValue.Undefined;
                });
            if (functions is not null && functions.TryGetValue(name, out var function))
                return new ClrFunction(Engine, name, (_, args) =>
                    (toJs ?? ScriptRuntime.ToJs)(function(args.Select(ScriptRuntime.FromJsValue).ToArray())));
            if (get(name) is { } value)
                return ScriptRuntime.ToJs(value);
        }
        return base.Get(property, receiver);
    }

    public override PropertyDescriptor GetOwnProperty(JsValue property) =>
        Name(property) is { } name && (methods.ContainsKey(name) || (functions?.ContainsKey(name) ?? false) || get(name) is not null)
            ? new PropertyDescriptor(Get(property, this), writable: true, enumerable: true, configurable: true)
            : base.GetOwnProperty(property);

    public override bool Set(JsValue property, JsValue value, JsValue receiver)
    {
        if (Name(property) is { } name && get(name) is not null)
        {
            set(name, ScriptRuntime.FromJsValue(value));
            return true;
        }
        return base.Set(property, value, receiver);
    }
}
