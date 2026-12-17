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
    public const string Effects = "QtQuick.Effects";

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
        copy.Placeholders = Placeholders;
        copy.Tokens = Tokens;
        copy.Translation = Translation;
        return copy;
    }

    /// <summary>The project's singletons, such as <c>Constants</c>, which bindings read as globals.</summary>
    public IReadOnlyList<Projects.Singleton> Singletons { get; set; } = [];

    /// <summary>The placeholder data from the project's <c>dummydata</c> folders that the file sees.</summary>
    public Projects.PlaceholderData Placeholders { get; set; } = Projects.PlaceholderData.Empty;

    /// <summary>The project's design tokens in their active modes, by path such as <c>Brand.colors.primary</c>.</summary>
    public IReadOnlyDictionary<string, PropValue> Tokens { get; set; } = new Dictionary<string, PropValue>();

    /// <summary>The previewed language's translations, by <c>qsTr</c> source text or <c>qsTrId</c> id; empty shows the
    /// source text.</summary>
    public IReadOnlyDictionary<string, string> Translation { get; set; } = new Dictionary<string, string>();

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
        var textFormat = PropKind.Enum("Text.AutoText", "Text.PlainText", "Text.RichText", "Text.StyledText", "Text.MarkdownText");
        Add("Text", QtQuick, "Basic", container: false, [.. TextProps("Text", "Text"),
            S("Text", "textFormat", "Format", textFormat, E("Text.AutoText"))]);
        Add("Image", QtQuick, "Basic", container: false,
            S("Image", "source", "Source", PropKind.Url, new PropValue.Url("")),
            S("Image", "fillMode", "Fill mode", PropKind.Enum("Stretch", "PreserveAspectFit",
                "PreserveAspectCrop", "Tile", "Pad"), E("Stretch")));
        var fillMode = PropKind.Enum("Stretch", "PreserveAspectFit", "PreserveAspectCrop", "Tile", "Pad");
        Add("AnimatedImage", QtQuick, "Basic", container: false,
            S("Animated Image", "source", "Source", PropKind.Url, new PropValue.Url("")),
            S("Animated Image", "fillMode", "Fill mode", fillMode, E("Stretch")),
            S("Animated Image", "playing", "Playing", PropKind.Bool, B(true)),
            S("Animated Image", "paused", "Paused", PropKind.Bool, B(false)),
            S("Animated Image", "speed", "Speed", PropKind.Number, N(1)),
            S("Animated Image", "currentFrame", "Current frame", PropKind.Int, new PropValue.Int(0)));
        var tile = PropKind.Enum("BorderImage.Stretch", "BorderImage.Repeat", "BorderImage.Round");
        Add("BorderImage", QtQuick, "Basic", container: false,
            S("Border Image", "source", "Source", PropKind.Url, new PropValue.Url("")),
            S("Border Image", "border.left", "Border left", PropKind.Int, new PropValue.Int(0)),
            S("Border Image", "border.right", "Border right", PropKind.Int, new PropValue.Int(0)),
            S("Border Image", "border.top", "Border top", PropKind.Int, new PropValue.Int(0)),
            S("Border Image", "border.bottom", "Border bottom", PropKind.Int, new PropValue.Int(0)),
            S("Border Image", "horizontalTileMode", "Tile mode H", tile, E("BorderImage.Stretch")),
            S("Border Image", "verticalTileMode", "Tile mode V", tile, E("BorderImage.Stretch")));
        Add("TextInput", QtQuick, "Basic", container: false, [.. TextProps("Text Input", "Text Input"),
            S("Text Input", "readOnly", "Read only", PropKind.Bool, B(false)),
            S("Text Input", "echoMode", "Echo mode", PropKind.Enum("TextInput.Normal", "TextInput.Password", "TextInput.NoEcho", "TextInput.PasswordEchoOnEdit"), E("TextInput.Normal")),
            S("Text Input", "maximumLength", "Maximum length", PropKind.Int, new PropValue.Int(32767))]);
        Add("TextEdit", QtQuick, "Basic", container: false, [.. TextProps("Text Edit", "Text Edit"),
            S("Text Edit", "textFormat", "Format", textFormat, E("Text.AutoText")),
            S("Text Edit", "readOnly", "Read only", PropKind.Bool, B(false))]);
        Add("MouseArea", QtQuick, "Basic", container: true,
            S("Mouse Area", "enabled", "Enabled", PropKind.Bool, B(true)),
            S("Mouse Area", "hoverEnabled", "Hover enabled", PropKind.Bool, B(false)));

        foreach (var helper in LogicHelpers.TypeInfos())
            registry.Register(helper);

        // Qt Quick's MultiEffect (QtQuick.Effects): the canvas draws an approximation of its shadow, blur and color
        // effects; its source and mask, which name items, show under Other.
        Add("MultiEffect", Effects, "Effects", container: false,
            S("Effect", "autoPaddingEnabled", "Auto padding", PropKind.Bool, B(true)),
            S("Color", "brightness", "Brightness", PropKind.Number, N(0)),
            S("Color", "contrast", "Contrast", PropKind.Number, N(0)),
            S("Color", "saturation", "Saturation", PropKind.Number, N(0)),
            S("Color", "colorization", "Colorization", PropKind.Number, N(0)),
            S("Color", "colorizationColor", "Colorize to", PropKind.Color, C(0xff0000)),
            S("Blur", "blurEnabled", "Enabled", PropKind.Bool, B(false)),
            S("Blur", "blur", "Amount", PropKind.Number, N(0)),
            S("Blur", "blurMax", "Max radius", PropKind.Number, N(32)),
            S("Blur", "blurMultiplier", "Multiplier", PropKind.Number, N(0)),
            S("Shadow", "shadowEnabled", "Enabled", PropKind.Bool, B(false)),
            S("Shadow", "shadowColor", "Color", PropKind.Color, C(0x000000)),
            S("Shadow", "shadowBlur", "Blur", PropKind.Number, N(1)),
            S("Shadow", "shadowOpacity", "Opacity", PropKind.Number, N(1)),
            S("Shadow", "shadowHorizontalOffset", "X offset", PropKind.Number, N(0)),
            S("Shadow", "shadowVerticalOffset", "Y offset", PropKind.Number, N(0)),
            S("Shadow", "shadowScale", "Scale", PropKind.Number, N(1)),
            S("Mask", "maskEnabled", "Enabled", PropKind.Bool, B(false)),
            S("Mask", "maskThresholdMin", "Threshold min", PropKind.Number, N(0)),
            S("Mask", "maskThresholdMax", "Threshold max", PropKind.Number, N(1)),
            S("Mask", "maskInverted", "Inverted", PropKind.Bool, B(false)));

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

        var orientation = PropKind.Enum("Qt.Horizontal", "Qt.Vertical");
        PropSpec Text(string group, string def) => S(group, "text", "Text", PropKind.String, Str(def));
        PropSpec Checked(string group) => S(group, "checked", "Checked", PropKind.Bool, B(false));
        PropSpec Enabled(string group) => S(group, "enabled", "Enabled", PropKind.Bool, B(true));
        PropSpec[] Range(string group, double to, double value) =>
        [
            S(group, "from", "From", PropKind.Number, N(0)),
            S(group, "to", "To", PropKind.Number, N(to)),
            S(group, "value", "Value", PropKind.Number, N(value)),
        ];

        // Buttons
        Add("Button", QtQuickControls, "Controls", container: false, Text("Button", "Button"),
            S("Button", "checkable", "Checkable", PropKind.Bool, B(false)), Checked("Button"), Enabled("Button"),
            S("Button", "flat", "Flat", PropKind.Bool, B(false)), S("Button", "highlighted", "Highlighted", PropKind.Bool, B(false)));
        Add("DelayButton", QtQuickControls, "Controls", container: false, Text("Delay Button", "Delay Button"),
            S("Delay Button", "delay", "Delay", PropKind.Int, new PropValue.Int(300)), Checked("Delay Button"), Enabled("Delay Button"));
        Add("RoundButton", QtQuickControls, "Controls", container: false, Text("Round Button", "+"),
            S("Round Button", "radius", "Radius", PropKind.Number, N(20)), Checked("Round Button"), Enabled("Round Button"));
        Add("ToolButton", QtQuickControls, "Controls", container: false, Text("Tool Button", "Tool Button"),
            S("Tool Button", "checkable", "Checkable", PropKind.Bool, B(false)), Checked("Tool Button"), Enabled("Tool Button"));
        Add("TabButton", QtQuickControls, "Controls", container: false, Text("Tab Button", "Tab Button"), Checked("Tab Button"), Enabled("Tab Button"));
        Add("CheckBox", QtQuickControls, "Controls", container: false, Text("Check Box", "Check Box"), Checked("Check Box"),
            S("Check Box", "tristate", "Tristate", PropKind.Bool, B(false)), Enabled("Check Box"));
        Add("RadioButton", QtQuickControls, "Controls", container: false, Text("Radio Button", "Radio Button"), Checked("Radio Button"), Enabled("Radio Button"));
        Add("Switch", QtQuickControls, "Controls", container: false, Text("Switch", "Switch"), Checked("Switch"), Enabled("Switch"));

        // Delegates
        Add("ItemDelegate", QtQuickControls, "Delegates", container: false, Text("Delegate", "Item Delegate"),
            S("Delegate", "highlighted", "Highlighted", PropKind.Bool, B(false)), Enabled("Delegate"));
        Add("SwipeDelegate", QtQuickControls, "Delegates", container: false, Text("Delegate", "Swipe Delegate"), Enabled("Delegate"));
        Add("CheckDelegate", QtQuickControls, "Delegates", container: false, Text("Delegate", "Check Delegate"), Checked("Delegate"), Enabled("Delegate"));
        Add("RadioDelegate", QtQuickControls, "Delegates", container: false, Text("Delegate", "Radio Delegate"), Checked("Delegate"), Enabled("Delegate"));
        Add("SwitchDelegate", QtQuickControls, "Delegates", container: false, Text("Delegate", "Switch Delegate"), Checked("Delegate"), Enabled("Delegate"));

        // Input
        Add("Label", QtQuickControls, "Controls", container: false, [.. TextProps("Label", "Label"),
            S("Label", "textFormat", "Format", PropKind.Enum("Text.AutoText", "Text.PlainText", "Text.RichText", "Text.StyledText", "Text.MarkdownText"), E("Text.AutoText"))]);
        Add("TextField", QtQuickControls, "Controls", container: false,
            S("Text Field", "text", "Text", PropKind.String, Str("")),
            S("Text Field", "placeholderText", "Placeholder", PropKind.String, Str("Text Field")),
            S("Text Field", "readOnly", "Read only", PropKind.Bool, B(false)), Enabled("Text Field"));
        Add("TextArea", QtQuickControls, "Controls", container: false,
            S("Text Area", "text", "Text", PropKind.String, Str("")),
            S("Text Area", "placeholderText", "Placeholder", PropKind.String, Str("Text Area")),
            S("Text Area", "wrapMode", "Wrap mode", PropKind.Enum("NoWrap", "WordWrap", "Wrap", "WrapAnywhere"), E("NoWrap")),
            S("Text Area", "readOnly", "Read only", PropKind.Bool, B(false)), Enabled("Text Area"));
        Add("Slider", QtQuickControls, "Controls", container: false, [.. Range("Slider", 1, 0),
            S("Slider", "stepSize", "Step size", PropKind.Number, N(0)),
            S("Slider", "orientation", "Orientation", orientation, E("Qt.Horizontal")), Enabled("Slider")]);
        Add("RangeSlider", QtQuickControls, "Controls", container: false,
            S("Range Slider", "from", "From", PropKind.Number, N(0)),
            S("Range Slider", "to", "To", PropKind.Number, N(1)),
            S("Range Slider", "first.value", "First value", PropKind.Number, N(0)),
            S("Range Slider", "second.value", "Second value", PropKind.Number, N(1)),
            S("Range Slider", "orientation", "Orientation", orientation, E("Qt.Horizontal")), Enabled("Range Slider"));
        Add("Dial", QtQuickControls, "Controls", container: false, [.. Range("Dial", 1, 0), Enabled("Dial")]);
        Add("SpinBox", QtQuickControls, "Controls", container: false,
            S("Spin Box", "from", "From", PropKind.Int, new PropValue.Int(0)),
            S("Spin Box", "to", "To", PropKind.Int, new PropValue.Int(99)),
            S("Spin Box", "value", "Value", PropKind.Int, new PropValue.Int(0)),
            S("Spin Box", "stepSize", "Step size", PropKind.Int, new PropValue.Int(1)),
            S("Spin Box", "editable", "Editable", PropKind.Bool, B(false)), Enabled("Spin Box"));
        Add("ComboBox", QtQuickControls, "Controls", container: false,
            S("Combo Box", "model", "Model", PropKind.String, Str("")),
            S("Combo Box", "currentIndex", "Current index", PropKind.Int, new PropValue.Int(0)),
            S("Combo Box", "displayText", "Display text", PropKind.String, Str("")),
            S("Combo Box", "editable", "Editable", PropKind.Bool, B(false)), Enabled("Combo Box"));
        Add("Tumbler", QtQuickControls, "Controls", container: false,
            S("Tumbler", "model", "Model", PropKind.String, Str("")),
            S("Tumbler", "currentIndex", "Current index", PropKind.Int, new PropValue.Int(0)),
            S("Tumbler", "visibleItemCount", "Visible items", PropKind.Int, new PropValue.Int(5)),
            S("Tumbler", "wrap", "Wrap", PropKind.Bool, B(true)));

        // Indicators
        Add("ProgressBar", QtQuickControls, "Indicators", container: false, [.. Range("Progress Bar", 1, 0),
            S("Progress Bar", "indeterminate", "Indeterminate", PropKind.Bool, B(false))]);
        Add("BusyIndicator", QtQuickControls, "Indicators", container: false,
            S("Busy Indicator", "running", "Running", PropKind.Bool, B(true)));
        Add("ToolSeparator", QtQuickControls, "Indicators", container: false,
            S("Tool Separator", "orientation", "Orientation", orientation, E("Qt.Vertical")));

        // Views that show a model through a delegate.
        var model = S("View", "model", "Model", PropKind.String, Str(""));
        var current = S("View", "currentIndex", "Current index", PropKind.Int, new PropValue.Int(0));
        Add("ListView", QtQuick, "Views", container: false, model, current,
            S("View", "spacing", "Spacing", PropKind.Number, N(0)),
            S("View", "orientation", "Orientation", PropKind.Enum("ListView.Vertical", "ListView.Horizontal"), E("ListView.Vertical")),
            S("View", "clip", "Clip", PropKind.Bool, B(false)));
        Add("GridView", QtQuick, "Views", container: false, model, current,
            S("View", "cellWidth", "Cell width", PropKind.Number, N(100)),
            S("View", "cellHeight", "Cell height", PropKind.Number, N(100)),
            S("View", "flow", "Flow", PropKind.Enum("GridView.FlowLeftToRight", "GridView.FlowTopToBottom"), E("GridView.FlowLeftToRight")),
            S("View", "clip", "Clip", PropKind.Bool, B(false)));
        Add("Repeater", QtQuick, "Views", container: false, model);
        Add("PathView", QtQuick, "Views", container: false, model, current,
            S("View", "offset", "Offset", PropKind.Number, N(0)),
            S("View", "interactive", "Interactive", PropKind.Bool, B(true)));
        Add("Loader", QtQuick, "Views", container: false,
            S("Loader", "source", "Source", PropKind.Url, new PropValue.Url("")),
            S("Loader", "active", "Active", PropKind.Bool, B(true)));
        Add("Flickable", QtQuick, "Views", container: true,
            S("Flickable", "contentWidth", "Content width", PropKind.Number, N(-1)),
            S("Flickable", "contentHeight", "Content height", PropKind.Number, N(-1)),
            S("Flickable", "contentX", "Content x", PropKind.Number, N(0)),
            S("Flickable", "contentY", "Content y", PropKind.Number, N(0)),
            S("Flickable", "interactive", "Interactive", PropKind.Bool, B(true)),
            S("Flickable", "clip", "Clip", PropKind.Bool, B(false)));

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
        Add("TabBar", QtQuickControls, "Containers", container: true,
            S("Tab Bar", "currentIndex", "Current index", PropKind.Int, new PropValue.Int(0)));
        Add("GroupBox", QtQuickControls, "Containers", container: true,
            S("Group Box", "title", "Title", PropKind.String, Str("Group Box")));
        Add("PageIndicator", QtQuickControls, "Indicators", container: false,
            S("Page Indicator", "count", "Count", PropKind.Int, new PropValue.Int(0)),
            S("Page Indicator", "currentIndex", "Current index", PropKind.Int, new PropValue.Int(0)));

        foreach (var (name, container, props) in StudioShapes.Types())
            Add(name, StudioShapes.Module, StudioShapes.Category, container, props);
        return registry;
    }
}
