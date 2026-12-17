using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using Jint;
using Jint.Native;
using Jint.Native.Object;
using Jint.Runtime.Descriptors;

namespace DesignStudio.Runtime;

/// <summary>An item as JavaScript sees it: reading a property evaluates it in the current layout,
/// so bindings such as <c>parent.width / 2</c> or <c>root.online ? "lime" : "red"</c> work.</summary>
internal sealed class ItemObject : ObjectInstance
{
    private readonly ScriptRuntime _runtime;

    private readonly SceneLayout? _home;

    /// <param name="home">The layout the item is in, for an item of the file a delegate's view is in; null to read
    /// from the layout being evaluated.</param>
    public ItemObject(Engine engine, ScriptRuntime runtime, ItemId id, SceneLayout? home = null) : base(engine)
    {
        _runtime = runtime;
        Id = id;
        _home = home;
    }

    private SceneLayout? CurrentLayout => _home ?? _runtime.Layout;

    private ItemObject Wrap(ItemId id) => _home is null ? _runtime.ObjectFor(id) : new ItemObject(Engine, _runtime, id, _home);

    /// <summary>The running session, when this item is in its file; a delegate's items keep what code writes to
    /// themselves out of it.</summary>
    private PlaySession? Session =>
        _runtime.Session is { } session && CurrentLayout is { } layout && ReferenceEquals(layout.Document, session.Document) ? session : null;

    public ItemId Id { get; }

    /// <summary>The item as the Debugger shows it, such as <c>Rectangle card</c>.</summary>
    public override string ToString() =>
        CurrentLayout?.Document.Get(Id) is { } item ? $"{item.TypeName} {item.Name}".Trim() : "Item";

    private string? Name(JsValue property) => property.IsString() ? property.AsString() : null;

    private bool Knows(string name)
    {
        var layout = CurrentLayout;
        if (layout?.Document.Get(Id) is not { } item)
            return false;
        if (Function(item, name) is not null || PlaySession.SignalParameters(item, name) is not null)
            return true;
        if (name == "state" && Id == layout.Document.RootId)
            return true;
        if (LogicHelpers.IsOutput(item.TypeName, name))
            return true;
        if (PopupMethods.Contains(name) && Popups.IsPopup(item.TypeName))
            return true;
        if (StackMembers.Contains(name) && item.TypeName == "StackView")
            return true;
        if (ViewMembers.Contains(name) && Views.IsView(item.TypeName))
            return true;
        if (name is "containsMouse" or "hovered" or "pressed" && item.TypeName is "MouseArea" or "Button" or "CheckBox" or "Switch" or "Slider" or "TextField" or "MenuItem")
            return true;
        if (name is "parent" or "children" or "visibleChildren" or "objectName" or "implicitWidth" or "implicitHeight"
            || item.Custom.Any(c => c.Name == name))
            return true;
        if (layout.Document.Types.Get(item.TypeName) is { } type
            && type.Props.Any(p => p.Name == name || p.Name.StartsWith(name + ".", StringComparison.Ordinal)))
            return true;
        return item.Props.Keys.Any(k => k == name || k.StartsWith(name + ".", StringComparison.Ordinal));
    }

    private static readonly HashSet<string> StackMembers = ["push", "pop", "replace", "clear", "depth", "empty"];

    private static readonly HashSet<string> ViewMembers = ["count", "incrementCurrentIndex", "decrementCurrentIndex"];

    /// <summary>A view's <c>count</c>, and the methods that move its current item, wrapping as a PathView does.</summary>
    private JsValue ViewMember(SceneLayout layout, string name)
    {
        var count = layout.ViewCells(Id).Count;
        if (name == "count")
            return count;
        return new Jint.Runtime.Interop.ClrFunction(Engine, name, (_, _) =>
        {
            if (Session is { } session && count > 0)
            {
                var current = (int)layout.Number(Id, "currentIndex") + (name == "incrementCurrentIndex" ? 1 : -1);
                var wraps = layout.Document[Id].TypeName == "PathView";
                current = wraps ? ((current % count) + count) % count : Math.Clamp(current, 0, count - 1);
                session.Write(Id, "currentIndex", (double)current);
            }
            return JsValue.Undefined;
        });
    }

    private JsValue StackMember(PlaySession session, string name)
    {
        switch (name)
        {
            case "depth":
                return session.StackDepth(Id);
            case "empty":
                return session.StackDepth(Id) == 0;
        }
        return new Jint.Runtime.Interop.ClrFunction(Engine, name, (_, args) =>
        {
            var spec = args.Length > 0 && args[0].IsString() ? args[0].AsString() : null;
            switch (name)
            {
                case "push" when spec is not null: session.StackPush(Id, spec); break;
                case "replace" when spec is not null: session.StackReplace(Id, spec); break;
                case "pop": session.StackPop(Id); break;
                case "clear": session.StackClear(Id); break;
            }
            return JsValue.Undefined;
        });
    }

    private static readonly HashSet<string> PopupMethods = ["open", "close", "popup", "accept", "reject", "opened"];

    /// <summary>The item's <c>function name(...) { ... }</c> declaration, if it has one.</summary>
    private static string? Function(Item item, string name) =>
        item.Preserved.FirstOrDefault(p => p.StartsWith($"function {name}(", StringComparison.Ordinal)
                                           || p.StartsWith($"function {name} (", StringComparison.Ordinal));

    public override bool Set(JsValue property, JsValue value, JsValue receiver)
    {
        if (Name(property) is { } name && Session is { } session && (Knows(name) || name == "state"))
        {
            session.Write(Id, name, ScriptRuntime.FromJsValue(value));
            return true;
        }
        return base.Set(property, value, receiver);
    }

    public override bool HasProperty(JsValue property) =>
        Name(property) is { } name ? Knows(name) : base.HasProperty(property);

    public override PropertyDescriptor GetOwnProperty(JsValue property)
    {
        if (Name(property) is { } name && Knows(name))
            return new PropertyDescriptor(Read(name), writable: false, enumerable: true, configurable: true);
        return base.GetOwnProperty(property);
    }

    public override JsValue Get(JsValue property, JsValue receiver)
    {
        if (Name(property) is { } name && Knows(name))
            return Read(name);
        return base.Get(property, receiver);
    }

    private JsValue PopupMethod(PlaySession session, string name)
    {
        if (name == "opened")
            return ScriptRuntime.ToJs(CurrentLayout!.Get(Id, "visible"));
        return new Jint.Runtime.Interop.ClrFunction(Engine, name, (_, args) =>
        {
            switch (name)
            {
                case "open": session.Open(Id); break;
                case "close": session.Close(Id); break;
                case "accept": session.Accept(Id); break;
                case "reject": session.Reject(Id); break;
                case "popup":
                    // popup(x, y) or popup(item, x, y), in the menu's parent.
                    var numbers = args.Where(a => a.IsNumber()).Select(a => a.AsNumber()).ToList();
                    if (numbers.Count >= 2)
                        session.PopupAt(Id, numbers[^2], numbers[^1]);
                    else
                        session.PopupAt(Id);
                    break;
            }
            return JsValue.Undefined;
        });
    }

    private JsValue Read(string name)
    {
        var layout = CurrentLayout!;
        var item = layout.Document[Id];
        if (Session is { } session && session.TryRead(Id, name, out var written))
            return ScriptRuntime.ToJs(written);
        if (Function(item, name) is { } declaration)
            return _runtime.FunctionFor(Id, declaration);
        if (_runtime.Session is { } emitting && PlaySession.SignalParameters(item, name) is not null)
            return new Jint.Runtime.Interop.ClrFunction(Engine, name, (_, args) =>
            {
                emitting.Emit(layout, Id, name, args.Select(ScriptRuntime.FromJsValue).ToList());
                return JsValue.Undefined;
            });
        if (Session is { } running && Popups.IsPopup(item.TypeName) && PopupMethods.Contains(name))
            return PopupMethod(running, name);
        if (Session is { } stacking && item.TypeName == "StackView" && StackMembers.Contains(name))
            return StackMember(stacking, name);
        if (Views.IsView(item.TypeName) && ViewMembers.Contains(name))
            return ViewMember(layout, name);
        switch (name)
        {
            case "state":
                return layout.State is { } sid ? layout.Document.GetState(sid)?.Name ?? "" : "";
            case "parent":
                if (item.Parent is { } p)
                    return Wrap(p);
                // A delegate's root sits in its view.
                if (layout.ParentSize is { } size)
                {
                    var holder = new JsObject(Engine);
                    holder.Set("width", size.X);
                    holder.Set("height", size.Y);
                    return holder;
                }
                return JsValue.Null;
            case "children" or "visibleChildren":
                return new Jint.Native.JsArray(Engine, item.Children.Select(c => (JsValue)Wrap(c)).ToArray());
            case "objectName":
                return item.Name;
            case "implicitWidth":
                return layout.Implicit(Id).X;
            case "implicitHeight":
                return layout.Implicit(Id).Y;
            case "containsMouse" or "hovered" or "pressed" when !item.Props.ContainsKey(name):
                return JsBoolean.False;
        }
        // A group such as `font` or `anchors`: an object of its sub-properties.
        var prefix = name + ".";
        var type = layout.Document.Types.Get(item.TypeName);
        var isLeaf = type?.Prop(name) is not null || item.Props.ContainsKey(name) || item.Custom.Any(c => c.Name == name)
            || LogicHelpers.IsOutput(item.TypeName, name);
        if (!isLeaf)
        {
            var group = new JsObject(Engine);
            var subs = (type?.Props.Select(p => p.Name) ?? []).Concat(item.Props.Keys)
                .Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).Distinct();
            foreach (var sub in subs)
                group.Set(sub[prefix.Length..], ScriptRuntime.ToJs(layout.Get(Id, sub)));
            return group;
        }
        return ScriptRuntime.ToJs(layout.Get(Id, name));
    }
}
