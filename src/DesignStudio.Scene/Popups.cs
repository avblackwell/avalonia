using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene;

/// <summary>
/// Popups for running. In the editor a <c>Popup</c>, <c>Dialog</c>, <c>Menu</c>, <c>Drawer</c> or
/// <c>ToolTip</c> inside an item is kept as code, since it is hidden until opened. A running design
/// needs them as items, so <see cref="WithPopups"/> reads each one and adds it, hidden, as the last
/// child of the item it is in.
/// </summary>
public static class Popups
{
    public const string Module = "QtQuick.Controls";

    /// <summary>Space a popup leaves around its content, as Qt's Basic style does.</summary>
    public const double Padding = 12;

    /// <summary>Height of a dialog's title bar and of its button box.</summary>
    public const double HeaderHeight = 48, FooterHeight = 56;

    public static bool IsPopup(string typeName) =>
        QmlReader.Unqualified(typeName) is "Popup" or "Dialog" or "Menu" or "Drawer" or "ToolTip";

    /// <summary>A copy of <paramref name="types"/> that also knows the popup types and what goes in them.</summary>
    public static TypeRegistry Types(TypeRegistry types)
    {
        var copy = types.Clone();
        static PropSpec S(string group, string name, string label, PropKind kind, PropValue def) => new(name, label, group, kind, def);
        static List<PropSpec> Common(params PropSpec[] own)
        {
            var props = new List<PropSpec>
            {
                S("Geometry - 2D", "x", "X", PropKind.Number, new PropValue.Number(0)),
                S("Geometry - 2D", "y", "Y", PropKind.Number, new PropValue.Number(0)),
                S("Geometry - 2D", "width", "Width", PropKind.Number, new PropValue.Number(0)),
                S("Geometry - 2D", "height", "Height", PropKind.Number, new PropValue.Number(0)),
                S("Geometry - 2D", "z", "Z", PropKind.Number, new PropValue.Number(0)),
                S("Visibility", "visible", "Visible", PropKind.Bool, new PropValue.Bool(true)),
                S("Visibility", "opacity", "Opacity", PropKind.Number, new PropValue.Number(1)),
            };
            props.AddRange(own);
            return props;
        }
        PropSpec[] PopupProps(bool modal) =>
        [
            S("Popup", "modal", "Modal", PropKind.Bool, new PropValue.Bool(modal)),
            S("Popup", "dim", "Dim", PropKind.Bool, new PropValue.Bool(modal)),
            S("Popup", "padding", "Padding", PropKind.Number, new PropValue.Number(Padding)),
            S("Popup", "closePolicy", "Close policy", PropKind.String, new PropValue.Enum("Popup.CloseOnEscape | Popup.CloseOnPressOutside")),
        ];
        void Add(string name, bool container, params PropSpec[] own) =>
            copy.Register(new TypeInfo(name, Module, container, Visual: true, "Popups", Common(own)));
        Add("Popup", true, PopupProps(false));
        Add("Dialog", true, [.. PopupProps(false),
            S("Dialog", "title", "Title", PropKind.String, new PropValue.String("")),
            S("Dialog", "standardButtons", "Standard buttons", PropKind.String, new PropValue.Enum("Dialog.NoButton"))]);
        Add("Menu", true, [.. PopupProps(true),
            S("Menu", "title", "Title", PropKind.String, new PropValue.String(""))]);
        Add("Drawer", true, [.. PopupProps(true),
            S("Drawer", "edge", "Edge", PropKind.Enum("Qt.LeftEdge", "Qt.RightEdge", "Qt.TopEdge", "Qt.BottomEdge"), new PropValue.Enum("Qt.LeftEdge")),
            S("Drawer", "position", "Position", PropKind.Number, new PropValue.Number(0))]);
        Add("ToolTip", false, [.. PopupProps(false),
            S("Tool Tip", "text", "Text", PropKind.String, new PropValue.String("")),
            S("Tool Tip", "delay", "Delay", PropKind.Number, new PropValue.Number(0)),
            S("Tool Tip", "timeout", "Timeout", PropKind.Number, new PropValue.Number(-1))]);
        Add("MenuItem", false,
            S("Menu Item", "text", "Text", PropKind.String, new PropValue.String("")),
            S("Menu Item", "checkable", "Checkable", PropKind.Bool, new PropValue.Bool(false)),
            S("Menu Item", "checked", "Checked", PropKind.Bool, new PropValue.Bool(false)),
            S("Menu Item", "enabled", "Enabled", PropKind.Bool, new PropValue.Bool(true)));
        Add("MenuSeparator", false);
        return copy;
    }

    /// <summary>The popup type an object kept as code starts with, as in <c>Dialog { ... }</c>.</summary>
    public static string? TypeOf(string text)
    {
        var head = text.TrimStart();
        var name = new string(head.TakeWhile(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '.').ToArray());
        return name.Length > 0 && head[name.Length..].TrimStart().StartsWith('{') && IsPopup(name) ? name : null;
    }

    /// <summary>Whether any item holds a popup kept as code.</summary>
    public static bool HasPopups(SceneDocument doc) =>
        doc.AllItems().Any(i => i.Preserved.Any(p => TypeOf(p) is not null));

    /// <summary>
    /// A copy in which every popup kept as code is an item, the last child of the item it was in,
    /// with <c>visible: false</c> unless it says otherwise. Items keep their ids. For running only:
    /// the copy is not meant to be saved.
    /// </summary>
    public static SceneDocument WithPopups(SceneDocument doc)
    {
        if (!HasPopups(doc))
            return doc;
        var types = Types(doc.Types);
        var content = doc.Snapshot();
        var items = content.Items.ToDictionary(i => i.Id);
        var taken = new HashSet<string>(items.Values.Select(i => i.Name));
        foreach (var holder in content.Items.ToList())
        {
            foreach (var text in holder.Preserved.Where(p => TypeOf(p) is not null).ToList())
            {
                SceneDocument popup;
                try
                {
                    popup = QmlReader.Load(doc.Header + text + "\n", types);
                }
                catch (Exception e) when (e is QmlSyntaxException or QmlLoadException)
                {
                    continue;
                }
                holder.Preserved.Remove(text);
                // Fresh ids, and made-up names that do not clash with the design's.
                var map = popup.AllItems().ToDictionary(i => i.Id, _ => ItemId.New());
                foreach (var source in popup.AllItems())
                {
                    var item = source.WithId(map[source.Id], map);
                    if (item.ImplicitName && taken.Contains(item.Name))
                    {
                        var prefix = item.Name.TrimEnd("0123456789".ToCharArray());
                        var n = 1;
                        while (taken.Contains($"{prefix}{n}"))
                            n++;
                        item.Name = $"{prefix}{n}";
                    }
                    taken.Add(item.Name);
                    if (source.Id == popup.RootId)
                    {
                        item.Parent = holder.Id;
                        holder.Children.Add(item.Id);
                        if (QmlReader.Unqualified(item.TypeName) == "Drawer")
                            PlaceDrawer(item);
                    }
                    if (IsPopup(item.TypeName) && !item.Props.ContainsKey("visible"))
                        item.Props["visible"] = new PropValue.Bool(false);
                    items[item.Id] = item;
                }
            }
        }
        return SceneDocument.FromContent(content with { Items = items.Values.ToList() }, types);
    }

    /// <summary>Where a Drawer sits unless it says: along its <c>edge</c> of its parent, as long as that edge.</summary>
    private static void PlaceDrawer(Item item)
    {
        var edge = item.Props.GetValueOrDefault("edge")?.ToString() ?? "";
        var (x, y, w, h) = edge.Contains("RightEdge", StringComparison.Ordinal) ? ("parent.width - width", "0", null, "parent.height")
            : edge.Contains("TopEdge", StringComparison.Ordinal) ? ("0", "0", "parent.width", null)
            : edge.Contains("BottomEdge", StringComparison.Ordinal) ? ("0", "parent.height - height", "parent.width", (string?)null)
            : ("0", "0", (string?)null, "parent.height");
        foreach (var (name, source) in new[] { ("x", x), ("y", y), ("width", w), ("height", h) })
            if (source is not null && !item.Props.ContainsKey(name))
                item.Props[name] = new PropValue.Binding(source);
    }

    /// <summary>Where a popup's content starts and ends inside it: its padding, and a dialog's title and buttons.</summary>
    public static (double Left, double Top, double Right, double Bottom) Insets(SceneLayout layout, ItemId id)
    {
        var type = layout.Document[id].TypeName;
        if (type is "Menu")
            return (0, 0, 0, 0);
        var pad = layout.Number(id, "padding", Padding);
        var top = type == "Dialog" && layout.Text(id, "title").Length > 0 ? HeaderHeight : pad;
        var bottom = type == "Dialog" && Buttons(layout, id).Count > 0 ? FooterHeight : pad;
        return (pad, top, pad, bottom);
    }

    /// <summary>A property as written, such as <c>Dialog.Ok | Dialog.Cancel</c>: flags that bindings cannot evaluate.</summary>
    public static string Source(SceneDocument doc, ItemId id, string prop, StateId? state = null) => doc.Value(id, prop, state) switch
    {
        PropValue.Binding b => b.Source,
        PropValue.Enum e => e.Value,
        PropValue.String s => s.Value,
        _ => "",
    };

    /// <summary>A dialog's standard buttons, in Qt's order.</summary>
    public static List<string> Buttons(SceneLayout layout, ItemId id) =>
        Buttons(Source(layout.Document, id, "standardButtons", layout.State));

    /// <summary>The buttons a dialog's <c>standardButtons</c> names, such as <c>Dialog.Ok | Dialog.Cancel</c>, in Qt's order.</summary>
    public static List<string> Buttons(string standardButtons)
    {
        var named = standardButtons.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(b => b[(b.LastIndexOf('.') + 1)..]).ToHashSet();
        string[] order = ["Help", "Reset", "RestoreDefaults", "Discard", "Apply", "Yes", "YesToAll", "Ok", "Save", "SaveAll", "Open",
            "Retry", "Ignore", "No", "NoToAll", "Abort", "Cancel", "Close"];
        return order.Where(named.Contains).ToList();
    }

    /// <summary>Whether pressing a button accepts the dialog (rather than rejecting it).</summary>
    public static bool Accepts(string button) => button is "Ok" or "Yes" or "YesToAll" or "Save" or "SaveAll" or "Open" or "Apply" or "Retry" or "Ignore";

    /// <summary>The label Qt shows on a standard button.</summary>
    public static string Label(string button) => button switch
    {
        "Ok" => "OK",
        "YesToAll" => "Yes to All",
        "NoToAll" => "No to All",
        "SaveAll" => "Save All",
        "RestoreDefaults" => "Restore Defaults",
        _ => button,
    };

    /// <summary>Where each of a dialog's buttons is, in the dialog's coordinates: right-aligned in its button box.</summary>
    public static List<(string Button, Rect Rect)> ButtonRects(SceneLayout layout, ItemId id, double width, double height)
    {
        var buttons = Buttons(layout, id);
        const double w = 88, h = 36, gap = 8;
        var x = width - Padding - buttons.Count * w - (buttons.Count - 1) * gap;
        var y = height - (FooterHeight + h) / 2;
        return buttons.Select((b, i) => (b, new Rect(x + i * (w + gap), y, w, h))).ToList();
    }
}
