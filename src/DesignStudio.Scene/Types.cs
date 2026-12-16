namespace DesignStudio.Scene;

/// <summary>One property of a type: its kind, default and editor hints.</summary>
/// <param name="Group">Section of the property editor the property is listed under.</param>
public sealed record PropSpec(string Name, string Label, string Group, PropKind Kind, PropValue Default);

/// <summary>An item type as data. The property editor is generated from it, so a new type needs no panel code.</summary>
/// <param name="Module">The QML module that provides the type, such as QtQuick.Controls.</param>
/// <param name="Container">Whether the type is meant to hold child items.</param>
/// <param name="Visual">Whether instances are drawn and placed.</param>
/// <param name="Category">The group the Components library lists it under.</param>
public sealed record TypeInfo(
    string Name,
    string Module,
    bool Container,
    bool Visual,
    string Category,
    IReadOnlyList<PropSpec> Props)
{
    public PropSpec? Prop(string name) => Props.FirstOrDefault(p => p.Name == name);

    /// <summary>Property groups in the order they first appear.</summary>
    public IEnumerable<string> Groups() => Props.Select(p => p.Group).Distinct();
}

/// <summary>The QML a project component is read from. Its document is read once, on first use.</summary>
public sealed class ComponentSource(string text, string? path)
{
    private SceneDocument? _document;
    private bool _read;

    public string Text { get; } = text;
    public string? Path { get; } = path;

    /// <summary>The component's file as a document, with the types it was registered with; null if it does not read.</summary>
    public SceneDocument? Document(TypeRegistry types)
    {
        if (!_read)
        {
            _read = true;
            try
            {
                _document = Qml.QmlReader.Load(Text, types);
            }
            catch (Exception e) when (e is Qml.QmlSyntaxException or Qml.QmlLoadException)
            {
                _document = null;
            }
        }
        return _document;
    }
}

/// <summary>The item types the editor knows.</summary>
public sealed class TypeRegistry
{
    public const string QtQuick = "QtQuick";
    public const string QtQuickLayouts = "QtQuick.Layouts";
    public const string QtQuickControls = "QtQuick.Controls";

    private readonly List<TypeInfo> _types = [];
    private readonly Dictionary<string, ComponentSource> _sources = new();

    public static TypeRegistry Builtin { get; } = CreateBuiltin();

    public IReadOnlyList<TypeInfo> Types => _types;

    /// <summary>A copy that can take more types without changing this one.</summary>
    public TypeRegistry Clone()
    {
        var copy = new TypeRegistry();
        copy._types.AddRange(_types);
        foreach (var (name, source) in _sources)
            copy._sources[name] = source;
        copy.Singletons = Singletons;
        return copy;
    }

    /// <summary>The project's singletons, such as <c>Constants</c>, which bindings read as globals.</summary>
    public IReadOnlyList<Projects.Singleton> Singletons { get; set; } = [];

    /// <summary>Registers a project component: its type and the QML text it is read from.</summary>
    public void RegisterComponent(TypeInfo info, string text, string? path = null)
    {
        Register(info);
        _sources[info.Name] = new ComponentSource(text, path);
    }

    /// <summary>The file a project component is read from, or null for a built-in type.</summary>
    public ComponentSource? Source(string name) => _sources.GetValueOrDefault(name);

    public bool IsComponent(string name) => _sources.ContainsKey(name);

    public TypeInfo? Get(string name) => _types.FirstOrDefault(t => t.Name == name);

    public void Register(TypeInfo info)
    {
        _types.RemoveAll(t => t.Name == info.Name);
        _types.Add(info);
    }

    private static TypeRegistry CreateBuiltin()
    {
        static PropSpec S(string group, string name, string label, PropKind kind, PropValue def) =>
            new(name, label, group, kind, def);
        static PropValue N(double v) => new PropValue.Number(v);
        static PropValue B(bool v) => new PropValue.Bool(v);
        static PropValue Str(string v) => new PropValue.String(v);
        static PropValue C(uint hex) => new PropValue.Color(Rgba.Rgb(hex));
        static PropValue E(string v) => new PropValue.Enum(v);

        // Every visual type inherits Item's properties, like QtQuick.
        static List<PropSpec> ItemProps() =>
        [
            S("Geometry - 2D", "x", "X", PropKind.Number, N(0)),
            S("Geometry - 2D", "y", "Y", PropKind.Number, N(0)),
            S("Geometry - 2D", "width", "Width", PropKind.Number, N(0)),
            S("Geometry - 2D", "height", "Height", PropKind.Number, N(0)),
            S("Geometry - 2D", "z", "Z", PropKind.Number, N(0)),
            S("Geometry - 2D", "rotation", "Rotation", PropKind.Number, N(0)),
            S("Visibility", "visible", "Visible", PropKind.Bool, B(true)),
            S("Visibility", "opacity", "Opacity", PropKind.Number, N(1)),
            S("Visibility", "clip", "Clip", PropKind.Bool, B(false)),
        ];

        var registry = new TypeRegistry();
        void Add(string name, string module, string category, bool container, params PropSpec[] own)
        {
            var props = ItemProps();
            props.AddRange(own);
            registry.Register(new TypeInfo(name, module, container, Visual: true, category, props));
        }

        var hAlign = PropKind.Enum("AlignLeft", "AlignHCenter", "AlignRight", "AlignJustify");
        var vAlign = PropKind.Enum("AlignTop", "AlignVCenter", "AlignBottom");
        var weight = PropKind.Enum("Font.Thin", "Font.Light", "Font.Normal", "Font.Medium",
            "Font.DemiBold", "Font.Bold", "Font.Black");
        PropSpec[] TextProps(string group, string text) =>
        [
            S(group, "text", "Text", PropKind.String, Str(text)),
            S(group, "color", "Color", PropKind.Color, C(0x000000)),
            S(group, "horizontalAlignment", "Alignment H", hAlign, E("AlignLeft")),
            S(group, "verticalAlignment", "Alignment V", vAlign, E("AlignTop")),
            S(group, "wrapMode", "Wrap mode", PropKind.Enum("NoWrap", "WordWrap", "WrapAnywhere", "Wrap"), E("NoWrap")),
            S("Font", "font.family", "Family", PropKind.String, Str("")),
            S("Font", "font.pixelSize", "Size", PropKind.Number, N(14)),
            S("Font", "font.bold", "Bold", PropKind.Bool, B(false)),
            S("Font", "font.italic", "Italic", PropKind.Bool, B(false)),
            S("Font", "font.weight", "Weight", weight, E("Font.Normal")),
        ];

        Add("Item", QtQuick, "Basic", container: true);
        Add("Rectangle", QtQuick, "Basic", container: true,
            S("Rectangle", "color", "Color", PropKind.Color, C(0xffffff)),
            S("Rectangle", "radius", "Radius", PropKind.Number, N(0)),
            S("Rectangle", "border.width", "Border width", PropKind.Number, N(0)),
            S("Rectangle", "border.color", "Border color", PropKind.Color, C(0x000000)));
        Add("Text", QtQuick, "Basic", container: false, TextProps("Text", "Text"));
        Add("Image", QtQuick, "Basic", container: false,
            S("Image", "source", "Source", PropKind.Url, new PropValue.Url("")),
            S("Image", "fillMode", "Fill mode", PropKind.Enum("Stretch", "PreserveAspectFit",
                "PreserveAspectCrop", "Tile", "Pad"), E("Stretch")));
        Add("MouseArea", QtQuick, "Basic", container: true,
            S("Mouse Area", "enabled", "Enabled", PropKind.Bool, B(true)),
            S("Mouse Area", "hoverEnabled", "Hover enabled", PropKind.Bool, B(false)));

        var window = new[]
        {
            S("Window", "color", "Color", PropKind.Color, C(0xffffff)),
            S("Window", "title", "Title", PropKind.String, Str("")),
        };
        Add("Window", QtQuick, "Basic", container: true, window);
        Add("ApplicationWindow", QtQuickControls, "Controls", container: true, window);

        var spacing = S("Positioner", "spacing", "Spacing", PropKind.Number, N(0));
        Add("Row", QtQuick, "Positioner", container: true, spacing);
        Add("Column", QtQuick, "Positioner", container: true, spacing);
        Add("Flow", QtQuick, "Positioner", container: true, spacing);
        Add("Grid", QtQuick, "Positioner", container: true, spacing,
            S("Positioner", "columns", "Columns", PropKind.Int, new PropValue.Int(4)));

        var layoutSpacing = S("Layout", "spacing", "Spacing", PropKind.Number, N(5));
        Add("RowLayout", QtQuickLayouts, "Layout", container: true, layoutSpacing);
        Add("ColumnLayout", QtQuickLayouts, "Layout", container: true, layoutSpacing);

        Add("Button", QtQuickControls, "Controls", container: false,
            S("Button", "text", "Text", PropKind.String, Str("Button")),
            S("Button", "checkable", "Checkable", PropKind.Bool, B(false)),
            S("Button", "enabled", "Enabled", PropKind.Bool, B(true)));
        Add("Label", QtQuickControls, "Controls", container: false, TextProps("Label", "Label"));
        Add("TextField", QtQuickControls, "Controls", container: false,
            S("Text Field", "text", "Text", PropKind.String, Str("")),
            S("Text Field", "placeholderText", "Placeholder", PropKind.String, Str("Text Field")));
        Add("CheckBox", QtQuickControls, "Controls", container: false,
            S("Check Box", "text", "Text", PropKind.String, Str("Check Box")),
            S("Check Box", "checked", "Checked", PropKind.Bool, B(false)));
        Add("Switch", QtQuickControls, "Controls", container: false,
            S("Switch", "text", "Text", PropKind.String, Str("Switch")),
            S("Switch", "checked", "Checked", PropKind.Bool, B(false)));
        Add("Slider", QtQuickControls, "Controls", container: false,
            S("Slider", "from", "From", PropKind.Number, N(0)),
            S("Slider", "to", "To", PropKind.Number, N(1)),
            S("Slider", "value", "Value", PropKind.Number, N(0)));
        Add("ProgressBar", QtQuickControls, "Controls", container: false,
            S("Progress Bar", "from", "From", PropKind.Number, N(0)),
            S("Progress Bar", "to", "To", PropKind.Number, N(1)),
            S("Progress Bar", "value", "Value", PropKind.Number, N(0)));

        // Containers of Qt Quick Controls, as the New Project presets use them.
        Add("Pane", QtQuickControls, "Containers", container: true);
        Add("Frame", QtQuickControls, "Containers", container: true);
        Add("Page", QtQuickControls, "Containers", container: true,
            S("Page", "title", "Title", PropKind.String, Str("")));
        Add("ToolBar", QtQuickControls, "Containers", container: true);
        Add("ScrollView", QtQuickControls, "Containers", container: true);
        Add("StackView", QtQuickControls, "Containers", container: true);
        Add("SwipeView", QtQuickControls, "Containers", container: true,
            S("Swipe View", "currentIndex", "Current index", PropKind.Int, new PropValue.Int(0)),
            S("Swipe View", "orientation", "Orientation", PropKind.Enum("Qt.Horizontal", "Qt.Vertical"), E("Qt.Horizontal")));
        Add("PageIndicator", QtQuickControls, "Controls", container: false,
            S("Page Indicator", "count", "Count", PropKind.Int, new PropValue.Int(0)),
            S("Page Indicator", "currentIndex", "Current index", PropKind.Int, new PropValue.Int(0)));
        return registry;
    }
}
