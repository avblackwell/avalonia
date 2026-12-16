using System.Globalization;

namespace DesignStudio.Scene.Eval;

/// <summary>
/// What a document shows in one state: every property's value with bindings evaluated, and
/// every item's geometry with anchors, positioners and layouts applied. Values are computed on
/// demand and cached, so build a new layout after each change.
/// </summary>
public sealed class SceneLayout
{
    private static readonly HashSet<string> Positioners = ["Row", "Column", "Flow", "Grid", "RowLayout", "ColumnLayout", "SwipeView", "TabBar", "Menu"];
    private static readonly HashSet<string> GeometryProps = ["x", "y", "width", "height"];

    private readonly Dictionary<(ItemId, string), object?> _values = new();
    private readonly HashSet<(ItemId, string)> _evaluating = [];
    private readonly Dictionary<ItemId, Rect> _geometry = new();
    private readonly HashSet<ItemId> _placing = [];
    private readonly HashSet<ItemId> _sizing = [];
    private readonly Dictionary<ItemId, Rect> _placedByParent = new();
    private readonly HashSet<ItemId> _arranged = [];

    public SceneLayout(SceneDocument doc, StateId? state = null, IBindingEvaluator? bindings = null, ISceneMetrics? metrics = null,
        IValueOverrides? overrides = null)
    {
        Overrides = overrides;
        Document = doc;
        State = state;
        Bindings = bindings;
        Metrics = metrics ?? ApproximateMetrics.Instance;
    }

    public SceneDocument Document { get; }
    public StateId? State { get; }
    public IBindingEvaluator? Bindings { get; }
    public ISceneMetrics Metrics { get; }
    /// <summary>Values a running design's code wrote, which win over the file's.</summary>
    public IValueOverrides? Overrides { get; }

    /// <summary>A timeline and the frame it shows: its keyframed values win over the file's.</summary>
    public (Timeline Timeline, double Frame)? TimelineFrame { get; init; }

    private PropValue? Animated(ItemId id, string prop) =>
        TimelineFrame is var (timeline, frame) && Document.Get(id) is { } item ? timeline.ValueAt(item.Name, prop, frame) : null;

    /// <summary>Whether the property has a value of its own: set or bound in the file, keyframed, or written by code.</summary>
    private bool HasOwn(ItemId id, string prop) =>
        Document.StateValue(id, prop, State) is not null || Document.BaseValue(id, prop) is not null
        || (Overrides?.TryGet(id, prop, out _) ?? false) || Animated(id, prop) is not null;

    // ---- Views ----

    /// <summary>Names a delegate sees besides its items, such as a model row's roles and <c>index</c>.</summary>
    public IReadOnlyDictionary<string, object?>? Globals { get; init; }

    /// <summary>The size of what holds this document's root when it has no item of its own above it, such as the
    /// view a delegate is shown in; <c>parent.width</c> on the root reads it.</summary>
    public Vec2? ParentSize
    {
        // The file's own root reads the stand-in parent from dummydata/context, when there is one.
        get => _parentSize ?? (Outer is null && Depth == 0 ? Document.Types.Placeholders.ParentSize : null);
        init => _parentSize = value;
    }

    private readonly Vec2? _parentSize;

    /// <summary>For a delegate, the layout of the view it is shown in, whose ids its code can name too.</summary>
    public SceneLayout? Outer { get; private init; }

    private readonly Dictionary<ItemId, List<(Rect Cell, SceneLayout Delegate)>> _cells = new();
    private readonly Dictionary<string, SceneDocument?> _delegates = new();

    /// <summary>What a ListView, GridView or Repeater shows: one delegate per model row, each laid out with the row's
    /// roles in scope, and the box it takes relative to the view. Empty for other items.</summary>
    public IReadOnlyList<(Rect Cell, SceneLayout Delegate)> ViewCells(ItemId id)
    {
        if (_cells.TryGetValue(id, out var cached))
            return cached;
        var cells = new List<(Rect, SceneLayout)>();
        _cells[id] = cells;
        var item = Document[id];
        if (!Views.IsView(item.TypeName) || Depth >= 4 || Views.DelegateText(Document, item) is not { } text)
            return cells;
        if (!_delegates.TryGetValue(text, out var file))
        {
            try
            {
                file = Qml.QmlReader.Load(Document.Header + text, Document.Types);
            }
            catch (Exception e) when (e is Qml.QmlSyntaxException or Qml.QmlLoadException)
            {
                file = null;
            }
            _delegates[text] = file;
        }
        if (file is null)
            return cells;
        var model = Views.ListModel(Document, item) is null ? Get(id, "model") : null;
        var rows = Overrides is ILiveModels live && Views.ModelName(item) is { } modelName && live.Rows(modelName) is { } changed
            ? changed.Take(Views.RowLimit).Select((r, i) => new Dictionary<string, object?>(r) { ["index"] = (double)i }).ToList()
            : Views.Rows(Document, item, source => Bindings?.Evaluate(this, id, source), model);
        var viewSize = item.TypeName == "Repeater" ? (Vec2?)null : new Vec2(Geometry(id).Width, Geometry(id).Height);
        var currentIndex = item.TypeName == "Repeater" ? -1 : (int)Number(id, "currentIndex");
        var delegates = rows.Select((row, index) =>
        {
            var globals = new Dictionary<string, object?>(row) { ["model"] = row };
            // The view's attached properties, such as ListView.isCurrentItem.
            if (item.TypeName != "Repeater")
                globals[item.TypeName] = new Dictionary<string, object?> { ["isCurrentItem"] = index == currentIndex };
            return new SceneLayout(file, null, Bindings, Metrics) { Depth = Depth + 1, Globals = globals, ParentSize = viewSize, Outer = this };
        }).ToList();
        var sizes = delegates.Select(d => d.Geometry(file.RootId)).Select(r => new Vec2(r.Width, r.Height)).ToList();
        switch (item.TypeName)
        {
            case "ListView":
            {
                var horizontal = Text(id, "orientation") == "ListView.Horizontal";
                var spacing = Number(id, "spacing");
                double at = 0;
                for (var i = 0; i < delegates.Count; i++)
                {
                    cells.Add((horizontal ? new Rect(at, 0, sizes[i].X, sizes[i].Y) : new Rect(0, at, sizes[i].X, sizes[i].Y), delegates[i]));
                    at += (horizontal ? sizes[i].X : sizes[i].Y) + spacing;
                }
                break;
            }
            case "GridView":
            {
                var (cw, ch) = (Number(id, "cellWidth", 100), Number(id, "cellHeight", 100));
                var view = Geometry(id);
                var topToBottom = Text(id, "flow") == "GridView.FlowTopToBottom";
                var per = Math.Max(1, (int)Math.Floor(topToBottom ? view.Height / Math.Max(ch, 1) : view.Width / Math.Max(cw, 1)));
                for (var i = 0; i < delegates.Count; i++)
                {
                    var (major, minor) = (i / per, i % per);
                    var (x, y) = topToBottom ? (major * cw, minor * ch) : (minor * cw, major * ch);
                    cells.Add((new Rect(x, y, sizes[i].X, sizes[i].Y), delegates[i]));
                }
                break;
            }
            case "PathView":
            {
                // Each delegate's center sits on the path, evenly spread, the current one at the start.
                var box = Geometry(id);
                var path = ViewPath.Of(item) ?? ViewPath.Ellipse(box.Width, box.Height);
                var offset = Number(id, "offset") - Number(id, "currentIndex");
                var at = path.ItemPositions(delegates.Count, offset);
                for (var i = 0; i < delegates.Count; i++)
                    cells.Add((new Rect(at[i].X - sizes[i].X / 2, at[i].Y - sizes[i].Y / 2, sizes[i].X, sizes[i].Y), delegates[i]));
                break;
            }
            default:
            {
                // A Repeater's delegates go one after another along a Row or Column parent, in cells of a Grid
                // parent, else at their own x and y.
                var parent = item.Parent is { } p ? Document[p] : null;
                var spacing = parent is null ? 0 : Number(parent.Id, "spacing");
                double at = 0;
                var columns = parent?.TypeName == "Grid" ? Math.Max(1, (int)Number(parent.Id, "columns", 4)) : 0;
                var (cellW, cellH) = (sizes.Select(s => s.X).DefaultIfEmpty().Max(), sizes.Select(s => s.Y).DefaultIfEmpty().Max());
                for (var i = 0; i < delegates.Count; i++)
                {
                    var size = sizes[i];
                    Rect cell;
                    switch (parent?.TypeName)
                    {
                        case "Row" or "RowLayout":
                            cell = new Rect(at, 0, size.X, size.Y);
                            at += size.X + spacing;
                            break;
                        case "Column" or "ColumnLayout":
                            cell = new Rect(0, at, size.X, size.Y);
                            at += size.Y + spacing;
                            break;
                        case "Grid":
                            cell = new Rect(i % columns * (cellW + spacing), i / columns * (cellH + spacing), size.X, size.Y);
                            break;
                        default:
                        {
                            var own = delegates[i].Geometry(file.RootId);
                            cell = new Rect(own.X, own.Y, size.X, size.Y);
                            break;
                        }
                    }
                    cells.Add((cell, delegates[i]));
                }
                break;
            }
        }
        var (scrollX, scrollY) = (Number(id, "contentX"), Number(id, "contentY"));
        if (item.TypeName != "Repeater" && (scrollX != 0 || scrollY != 0))
            for (var i = 0; i < cells.Count; i++)
                cells[i] = (cells[i].Item1 with { X = cells[i].Item1.X - scrollX, Y = cells[i].Item1.Y - scrollY }, cells[i].Item2);
        return cells;
    }

    // ---- Loader and StackView ----

    private readonly Dictionary<ItemId, SceneLayout?> _loaded = new();

    /// <summary>The property a running StackView's top page is kept in, as what <see cref="Loaded"/> loads.</summary>
    public const string StackTop = "__stackTop";

    /// <summary>What a Loader or StackView shows: a QML file of the project (<c>source: "Page2.qml"</c>) or a
    /// <c>Component</c> the file keeps (<c>sourceComponent: card</c>), filling the item when it has a size. Null when
    /// there is nothing to show.</summary>
    public SceneLayout? Loaded(ItemId id)
    {
        if (_loaded.TryGetValue(id, out var cached))
            return cached;
        _loaded[id] = null;
        var item = Document[id];
        if (Depth >= 4)
            return null;
        var spec = item.TypeName switch
        {
            "Loader" when Bool(id, "active", true) => Spec(id, "sourceComponent") ?? Spec(id, "source"),
            "StackView" => Raw(id, StackTop) is string top ? top : Spec(id, "initialItem"),
            _ => null,
        };
        var loaded = spec is { Length: > 0 } ? LoadPage(id, spec) : null;
        _loaded[id] = loaded;
        return loaded;
    }

    private readonly Dictionary<(ItemId, string), SceneLayout?> _pages = new();

    /// <summary>A page a StackView showed before, such as the one a transition slides out, at the view's size.</summary>
    public SceneLayout? LoadedPage(ItemId id, string spec)
    {
        if (!_pages.TryGetValue((id, spec), out var page))
            _pages[(id, spec)] = page = Depth >= 4 ? null : LoadPage(id, spec);
        return page;
    }

    private SceneLayout? LoadPage(ItemId id, string spec)
    {
        if (LoadSource(spec) is not { } file)
            return null;
        var size = Geometry(id);
        var values = new Dictionary<(ItemId, string), object?>();
        if (size.Width > 0 && size.Height > 0)
        {
            values[(file.RootId, "width")] = size.Width;
            values[(file.RootId, "height")] = size.Height;
        }
        var loaded = new SceneLayout(file, null, Bindings, Metrics, new FixedValues(values))
        {
            Depth = Depth + 1, ParentSize = new Vec2(size.Width, size.Height), Outer = this,
        };
        return loaded;
    }

    /// <summary>What a property names to load: its value when it is text, else the name it is bound to.</summary>
    public string? Spec(ItemId id, string prop) =>
        Get(id, prop) is string { Length: > 0 } text ? text
        : Document.Value(id, prop, State) is PropValue.Binding b ? b.Source.Trim() : null;

    /// <summary>A file to load: <c>Page2.qml</c> or <c>Page2</c> for a project component, or a kept Component's id.</summary>
    public SceneDocument? LoadSource(string spec)
    {
        spec = Qml.QmlReader.StringLiteral(spec) ?? spec.Trim();
        var name = spec.EndsWith(".qml", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileNameWithoutExtension(spec.Replace('\\', '/').Split('/')[^1])
            : spec;
        if (Views.ComponentText(Document, name) is { } text)
        {
            if (!_delegates.TryGetValue(text, out var parsed))
            {
                try
                {
                    parsed = Qml.QmlReader.Load(Document.Header + text, Document.Types);
                }
                catch (Exception e) when (e is Qml.QmlSyntaxException or Qml.QmlLoadException)
                {
                    parsed = null;
                }
                _delegates[text] = parsed;
            }
            return parsed;
        }
        return Document.Types.Source(name)?.Document(Document.Types);
    }

    /// <summary>Items whose children or delegates scroll: Flickable, ScrollView, ListView and GridView.</summary>
    public static bool Scrolls(string typeName) => typeName is "Flickable" or "ScrollView" or "ListView" or "GridView";

    /// <summary>How big what a scrolling item shows is: <c>contentWidth</c> and <c>contentHeight</c> when set, else
    /// the extent of its children or delegates, unscrolled.</summary>
    public Vec2 ScrollExtent(ItemId id)
    {
        var item = Document[id];
        var (scrollX, scrollY) = (Number(id, "contentX"), Number(id, "contentY"));
        double w = 0, h = 0;
        if (Views.IsView(item.TypeName))
        {
            foreach (var (cell, _) in ViewCells(id))
            {
                w = Math.Max(w, cell.X + cell.Width + scrollX);
                h = Math.Max(h, cell.Y + cell.Height + scrollY);
            }
        }
        else
        {
            foreach (var child in item.Children)
            {
                if (Document[child] is var c && (!IsVisual(c) || Popups.IsPopup(c.TypeName)))
                    continue;
                var r = Geometry(child);
                w = Math.Max(w, r.X + r.Width + scrollX);
                h = Math.Max(h, r.Y + r.Height + scrollY);
            }
        }
        var (cw, ch) = (Number(id, "contentWidth", -1), Number(id, "contentHeight", -1));
        return new Vec2(cw >= 0 ? cw : w, ch >= 0 ? ch : h);
    }

    // ---- Component instances ----

    private readonly Dictionary<ItemId, SceneLayout?> _instances = new();
    private readonly Dictionary<string, Vec2> _componentSizes = new();

    /// <summary>How many component files deep this layout is; instances stop at four, so a component that
    /// holds itself ends.</summary>
    public int Depth { get; private init; }

    /// <summary>The layout of a project component instance's file as the instance shows it: at the instance's
    /// size, with the values the instance sets. Null for an item that is not an instance.</summary>
    public SceneLayout? Instance(ItemId id)
    {
        if (_instances.TryGetValue(id, out var cached))
            return cached;
        _instances[id] = null;
        var item = Document[id];
        if (Depth >= 4 || Document.Types.Source(item.TypeName) is not { } source
            || source.Document(Document.Types) is not { } file || Document.Types.Get(item.TypeName) is not { } type)
            return null;
        var root = file.RootId;
        var size = Geometry(id);
        var values = new Dictionary<(ItemId, string), object?>
        {
            [(root, "width")] = size.Width,
            [(root, "height")] = size.Height,
        };
        foreach (var spec in type.Props)
        {
            if (GeometryProps.Contains(spec.Name) || spec.Name is "z" || spec.Name.StartsWith("anchors.", StringComparison.Ordinal)
                || spec.Name.StartsWith("Layout.", StringComparison.Ordinal) || !HasOwn(id, spec.Name))
                continue;
            var value = Get(id, spec.Name);
            if (Components.AliasTarget(file, spec.Name) is var (target, prop))
                values[(target, prop)] = value;
            else
                values[(root, spec.Name)] = value;
        }
        var layout = new SceneLayout(file, null, Bindings, Metrics, new FixedValues(values)) { Depth = Depth + 1 };
        _instances[id] = layout;
        return layout;
    }

    /// <summary>Problems found while evaluating, such as a binding that failed. For the Issues view.</summary>
    public List<string> Problems { get; } = [];

    // ---- Values ----

    /// <summary>A property's value with its binding evaluated: a double, bool, string, <see cref="Rgba"/> or null.
    /// Geometry (x, y, width, height) comes from the layout. Custom properties are included.</summary>
    public object? Get(ItemId id, string prop)
    {
        if (GeometryProps.Contains(prop) && Document.Get(id) is { } item && IsVisual(item))
        {
            // A value the item sets itself is its value, unless anchors or a layout decide it;
            // reading it so keeps bindings like `height: width` from waiting on placement.
            if (!_geometry.ContainsKey(id) && SetsOwn(item, prop))
                return Raw(id, prop);
            var r = Geometry(id);
            return prop switch { "x" => r.X, "y" => r.Y, "width" => r.Width, _ => r.Height };
        }
        return Raw(id, prop);
    }

    private bool SetsOwn(Item item, string prop)
    {
        if (!HasOwn(item.Id, prop))
            return false;
        if (item.Parent is { } p && Positioners.Contains(Document[p].TypeName) && prop is "x" or "y")
            return false;
        bool Has(string a) => Document.Value(item.Id, $"anchors.{a}", State) is not null;
        if (Has("fill"))
            return false;
        return prop switch
        {
            "width" => !(Has("left") && Has("right")),
            "height" => !(Has("top") && Has("bottom")),
            "x" => !(Has("left") || Has("right") || Has("horizontalCenter") || Has("centerIn")),
            _ => !(Has("top") || Has("bottom") || Has("verticalCenter") || Has("centerIn")),
        };
    }

    /// <summary>The value without layout: what the property is set or bound to.</summary>
    public object? Raw(ItemId id, string prop)
    {
        var key = (id, prop);
        if (_values.TryGetValue(key, out var cached))
            return cached;
        // A logic helper's outputs follow its inputs.
        if (Document.Get(id) is { } helper && LogicHelpers.IsOutput(helper.TypeName, prop))
            return LogicHelpers.Compute(helper.TypeName, prop, input => Raw(id, input));
        if (!_evaluating.Add(key))
            return null; // A binding loop: Qt reports it and leaves the value unset.
        try
        {
            var value = Compute(id, prop);
            _values[key] = value;
            return value;
        }
        finally
        {
            _evaluating.Remove(key);
        }
    }

    private object? Compute(ItemId id, string prop)
    {
        if (Overrides is not null && Overrides.TryGet(id, prop, out var written))
            return written;
        var item = Document.Get(id);
        if (item is null)
            return null;
        var kind = Document.Types.Get(item.TypeName)?.Prop(prop)?.Kind;
        if ((Animated(id, prop) ?? Document.Value(id, prop, State)) is { } value)
            return value is PropValue.Binding b ? Convert(Evaluate(id, b.Source), kind) : Plain(value);
        if (item.Custom.FirstOrDefault(c => c.Name == prop) is { } custom)
        {
            if (custom.Value is null)
                return DefaultFor(custom.Type);
            var parsed = Qml.QmlReader.ParseValue(custom.Value, null);
            return parsed is PropValue.Binding cb ? Evaluate(id, cb.Source) : Plain(parsed);
        }
        return null;
    }

    private object? Evaluate(ItemId id, string source)
    {
        if (Bindings is null)
            return null;
        try
        {
            return Bindings.Evaluate(this, id, source);
        }
        catch (Exception e)
        {
            Problems.Add($"{Document.Get(id)?.Name}: {source}: {e.Message}");
            return null;
        }
    }

    private static object? DefaultFor(string type) => type switch
    {
        "int" or "real" or "double" => 0.0,
        "bool" => false,
        "string" or "url" => "",
        _ => null,
    };

    private static object? Plain(PropValue value) => value switch
    {
        PropValue.Number n => n.Value,
        PropValue.Int i => (double)i.Value,
        PropValue.Bool b => b.Value,
        PropValue.Color c => c.Value,
        _ => value.AsString(),
    };

    /// <summary>Converts an evaluated value to what a property of <paramref name="kind"/> holds.</summary>
    private static object? Convert(object? value, PropKind? kind) => (kind, value) switch
    {
        (_, null) => null,
        (PropKind.ColorKind, string s) => Rgba.Parse(s),
        (PropKind.NumberKind or PropKind.IntKind, string s) =>
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null,
        (PropKind.StringKind or PropKind.UrlKind, double d) => PropValue.FormatNumber(d),
        (PropKind.StringKind or PropKind.UrlKind, bool b) => b ? "true" : "false",
        (PropKind.EnumKind, string s) => Qml.QmlReader.Unqualified(s),
        _ => value,
    };

    public double Number(ItemId id, string prop, double fallback = 0) => Get(id, prop) switch
    {
        double d when double.IsFinite(d) => d,
        bool b => b ? 1 : 0,
        _ => fallback,
    };

    /// <summary>A number as set or bound, without layout: for x, y, width and height while placing.</summary>
    private double RawNumber(ItemId id, string prop) => Raw(id, prop) is double d && double.IsFinite(d) ? d : 0;

    public bool Bool(ItemId id, string prop, bool fallback = false) => Get(id, prop) switch
    {
        bool b => b,
        double d => d != 0,
        string s => s.Length > 0,
        _ => fallback,
    };

    public string Text(ItemId id, string prop) => Get(id, prop) switch
    {
        null => "",
        double d => PropValue.FormatNumber(d),
        bool b => b ? "true" : "false",
        Rgba c => c.ToHex(),
        var v => v.ToString() ?? "",
    };

    public Rgba? Color(ItemId id, string prop) => Get(id, prop) switch
    {
        Rgba c => c,
        string s => Rgba.Parse(s),
        _ => null,
    };

    public bool IsVisual(Item item) => Document.Types.Get(item.TypeName)?.Visual ?? false;

    /// <summary>Whether the item is shown: visible, and every parent visible.</summary>
    public bool IsShown(ItemId id) =>
        Bool(id, "visible", true) && (Document[id].Parent is not { } p || IsShown(p));

    // ---- Geometry ----

    /// <summary>The item's rectangle in its parent's coordinates (rotation not applied).</summary>
    public Rect Geometry(ItemId id)
    {
        if (_geometry.TryGetValue(id, out var cached))
            return cached;
        if (!_placing.Add(id))
            return new Rect(RawNumber(id, "x"), RawNumber(id, "y"), 0, 0);
        try
        {
            var rect = Place(id);
            _geometry[id] = rect;
            return rect;
        }
        finally
        {
            _placing.Remove(id);
        }
    }

    /// <summary>The item's rectangle in the root's coordinates (rotation not applied).</summary>
    public Rect SceneRect(ItemId id)
    {
        var r = Geometry(id);
        if (id == Document.RootId)
            return r with { X = 0, Y = 0 };
        var parent = Document[id].Parent is { } p ? SceneRect(p) : default;
        return r with { X = r.X + parent.X, Y = r.Y + parent.Y };
    }

    private Rect Place(ItemId id)
    {
        var item = Document[id];
        if (id == Document.RootId)
        {
            var size = OwnSize(id, null, null);
            // `anchors.fill: parent` on the root fills its stand-in parent.
            var fill = ParentSize is { } holder && Document.BaseValue(id, "anchors.fill") is PropValue.Binding { Source: var target } && target.Trim() == "parent"
                ? holder : (Vec2?)null;
            var w = size.X > 0 ? size.X : fill?.X ?? (item.TypeName is "Window" or "ApplicationWindow" ? 640 : size.X);
            var h = size.Y > 0 ? size.Y : fill?.Y ?? (item.TypeName is "Window" or "ApplicationWindow" ? 480 : size.Y);
            return new Rect(0, 0, w, h);
        }
        var parent = Document[item.Parent!.Value];
        if (Positioners.Contains(parent.TypeName))
        {
            Arrange(parent.Id);
            if (_placedByParent.TryGetValue(id, out var placed))
                return placed;
        }
        var (x, width) = Axis(id, horizontal: true);
        var (y, height) = Axis(id, horizontal: false);
        // A Flickable's children move with its content.
        if (Scrolls(parent.TypeName))
        {
            x -= Number(parent.Id, "contentX");
            y -= Number(parent.Id, "contentY");
        }
        // A popup's children sit in its content area, below a dialog's title.
        if (Popups.IsPopup(parent.TypeName))
        {
            var (l, t, _, _) = Popups.Insets(this, parent.Id);
            if (!Anchored(id, horizontal: true))
                x += l;
            if (!Anchored(id, horizontal: false))
                y += t;
        }
        return new Rect(x, y, width, height);
    }

    /// <summary>Whether anchors, a positioner or a layout place the item along an axis, so moving it there by
    /// setting x or y would do nothing.</summary>
    public bool PlacedOnAxis(ItemId id, bool horizontal) =>
        Document[id].Parent is not { } parent || Positioners.Contains(Document[parent].TypeName) || Anchored(id, horizontal);

    private bool Anchored(ItemId id, bool horizontal)
    {
        bool Has(string a) => Document.Value(id, $"anchors.{a}", State) is not null;
        return Has("fill") || Has("centerIn") || (horizontal
            ? Has("left") || Has("right") || Has("horizontalCenter")
            : Has("top") || Has("bottom") || Has("verticalCenter") || Has("baseline"));
    }

    /// <summary>Position and size along one axis, from anchors or the item's own values.</summary>
    private (double Pos, double Size) Axis(ItemId id, bool horizontal)
    {
        var (start, end, center, sizeProp, posProp) = horizontal
            ? ("left", "right", "horizontalCenter", "width", "x")
            : ("top", "bottom", "verticalCenter", "height", "y");
        var margins = Number(id, "anchors.margins");
        double Margin(string side) => Document.Value(id, $"anchors.{side}Margin", State) is not null ? Number(id, $"anchors.{side}Margin") : margins;

        if (AnchorTarget(id, "anchors.fill") is { } fill)
        {
            var (a, b) = Edges(id, fill, horizontal);
            return (a + Margin(start), Math.Max(0, b - a - Margin(start) - Margin(end)));
        }
        var startEdge = AnchorLine(id, start, horizontal);
        var endEdge = AnchorLine(id, end, horizontal);
        double size;
        if (startEdge is { } s0 && endEdge is { } e0)
            return (s0 + Margin(start), Math.Max(0, e0 - Margin(end) - s0 - Margin(start)));
        size = OwnSizeAlong(id, horizontal);
        if (startEdge is { } s)
            return (s + Margin(start), size);
        if (endEdge is { } e)
            return (e - Margin(end) - size, size);
        var offset = Number(id, horizontal ? "anchors.horizontalCenterOffset" : "anchors.verticalCenterOffset");
        if (AnchorLine(id, center, horizontal) is { } c)
            return (c - size / 2 + offset, size);
        if (AnchorTarget(id, "anchors.centerIn") is { } centerIn)
        {
            var (a, b) = Edges(id, centerIn, horizontal);
            return ((a + b) / 2 - size / 2 + offset, size);
        }
        return (RawNumber(id, posProp), size);
    }

    /// <summary>The item another item's anchor names: <c>parent</c> or an id.</summary>
    private ItemId? AnchorTarget(ItemId id, string prop)
    {
        if (Document.Value(id, prop, State) is not PropValue.Binding { Source: var source })
            return null;
        return ResolveName(id, source.Trim());
    }

    private ItemId? ResolveName(ItemId id, string name) =>
        name == "parent" ? Document[id].Parent : Document.FindByName(name)?.Id;

    /// <summary>The position, in the item's parent's coordinates, of the line an anchor such as <c>anchors.left: card.right</c> names.</summary>
    private double? AnchorLine(ItemId id, string side, bool horizontal)
    {
        if (Document.Value(id, $"anchors.{side}", State) is not PropValue.Binding { Source: var source })
            return null;
        var dot = source.LastIndexOf('.');
        if (dot <= 0 || ResolveName(id, source[..dot].Trim()) is not { } target)
            return null;
        var (a, b) = Edges(id, target, horizontal);
        return source[(dot + 1)..].Trim() switch
        {
            "left" or "top" => a,
            "right" or "bottom" => b,
            "horizontalCenter" or "verticalCenter" => (a + b) / 2,
            _ => null,
        };
    }

    /// <summary>The start and end of <paramref name="target"/> along one axis, in <paramref name="id"/>'s parent's coordinates.</summary>
    private (double, double) Edges(ItemId id, ItemId target, bool horizontal)
    {
        var parent = Document[id].Parent;
        Rect r;
        if (target == parent)
        {
            var size = Geometry(target);
            r = size with { X = 0, Y = 0 };
            // Containers keep children inside their padding; a popup, inside its content area.
            var (l, t, rr, b) = Popups.IsPopup(Document[target].TypeName) ? Popups.Insets(this, target) : (0, 0, 0, 0);
            r = new Rect(l, t, Math.Max(0, r.Width - l - rr), Math.Max(0, r.Height - t - b));
        }
        else if (Document.Get(target)?.Parent == parent)
            r = Geometry(target);
        else
        {
            var t = SceneRect(target);
            var p = parent is { } pid ? SceneRect(pid) : default;
            r = t with { X = t.X - p.X, Y = t.Y - p.Y };
        }
        return horizontal ? (r.X, r.Right) : (r.Y, r.Bottom);
    }

    private double OwnSizeAlong(ItemId id, bool horizontal)
    {
        var horizontalSize = horizontal ? (double?)null : AnchoredWidth(id);
        var size = OwnSize(id, horizontalSize, null);
        return horizontal ? size.X : size.Y;
    }

    /// <summary>The width anchors give the item, so wrapped text can be measured at it.</summary>
    private double? AnchoredWidth(ItemId id) =>
        Document.Value(id, "anchors.fill", State) is not null
        || (Document.Value(id, "anchors.left", State) is not null && Document.Value(id, "anchors.right", State) is not null)
            ? Geometry(id).Width : null;

    /// <summary>The item's width and height from its own values, else its implicit size.</summary>
    private Vec2 OwnSize(ItemId id, double? knownWidth, double? knownHeight)
    {
        if (!_sizing.Add(id))
            return default;
        try
        {
            var explicitW = HasOwn(id, "width") ? RawNumber(id, "width") : (double?)null;
            var explicitH = HasOwn(id, "height") ? RawNumber(id, "height") : (double?)null;
            if (explicitW is { } ew && explicitH is { } eh)
                return new Vec2(ew, eh);
            var implicitSize = Implicit(id, explicitW ?? knownWidth);
            return new Vec2(explicitW ?? implicitSize.X, explicitH ?? knownHeight ?? implicitSize.Y);
        }
        finally
        {
            _sizing.Remove(id);
        }
    }

    /// <summary>Qt's implicit size: what the item's content needs.</summary>
    /// <summary>The text a Text, Label or TextEdit shows, with the ranges its rich text or Markdown styles.</summary>
    public Styled DisplayText(ItemId id)
    {
        var text = Text(id, "text");
        if (Document.Get(id) is not { TypeName: "Text" or "Label" or "TextEdit" })
            return new Styled(text, []);
        return RichText.Format(text, Text(id, "textFormat")) ?? new Styled(text, []);
    }

    public Vec2 Implicit(ItemId id, double? width = null)
    {
        var item = Document[id];
        switch (item.TypeName)
        {
            case "Text" or "Label" or "TextInput" or "TextEdit":
            {
                var wrap = Text(id, "wrapMode") is not ("" or "NoWrap") ? width : null;
                // An empty input is still a line high, so there is somewhere to type.
                var text = DisplayText(id).Text;
                return Metrics.MeasureText(text.Length == 0 && item.TypeName is "TextInput" or "TextEdit" ? " " : text, Style(id), wrap);
            }
            case "Image" or "AnimatedImage" or "BorderImage":
                return Metrics.ImageSize(Text(id, "source")) ?? default;
            case "PageIndicator":
                return new Vec2(Math.Max(0, Number(id, "count")) * 20, 20);
            case "Repeater":
            {
                // As big as its delegates reach.
                double right = 0, bottom = 0;
                foreach (var (cell, _) in ViewCells(id))
                {
                    right = Math.Max(right, cell.Right);
                    bottom = Math.Max(bottom, cell.Bottom);
                }
                return new Vec2(right, bottom);
            }
            case "GroupItem":
            {
                // A Group is as big as its children reach.
                double right = 0, bottom = 0;
                foreach (var child in item.Children.Where(c => IsVisual(Document[c])))
                {
                    var size = OwnSize(child, null, null);
                    right = Math.Max(right, RawNumber(child, "x") + size.X);
                    bottom = Math.Max(bottom, RawNumber(child, "y") + size.Y);
                }
                return new Vec2(right, bottom);
            }
            case "Row" or "RowLayout" or "Column" or "ColumnLayout" or "Flow" or "Grid":
                return ContentSize(id);
            case "Menu":
            {
                // Menus are 200 wide in Qt's styles, as tall as their items.
                var height = LaidOutChildren(id).Sum(c => OwnSize(c, null, null).Y);
                return new Vec2(200, height);
            }
            case "MenuSeparator":
                return new Vec2(200, 13);
            case "Popup" or "Dialog" or "Drawer" or "ToolTip":
            {
                // As big as the content, plus padding, a dialog's title and its buttons.
                double right = 0, bottom = 0;
                foreach (var child in item.Children.Where(c => IsVisual(Document[c])))
                {
                    var size = OwnSize(child, null, null);
                    right = Math.Max(right, (Anchored(child, true) ? 0 : RawNumber(child, "x")) + size.X);
                    bottom = Math.Max(bottom, (Anchored(child, false) ? 0 : RawNumber(child, "y")) + size.Y);
                }
                if (item.TypeName == "ToolTip")
                {
                    var text = Metrics.MeasureText(Text(id, "text"), Style(id), null);
                    right = Math.Max(right, text.X);
                    bottom = Math.Max(bottom, text.Y);
                }
                var (l, t, r, b) = Popups.Insets(this, id);
                if (item.TypeName == "ToolTip")
                    (l, t, r, b) = (6, 4, 6, 4);
                var w = right + l + r;
                if (item.TypeName == "Dialog")
                {
                    var buttons = Popups.Buttons(this, id).Count;
                    w = Math.Max(w, Math.Max(Metrics.MeasureText(Text(id, "title"), Style(id), null).X + 2 * l, buttons * 96 + Popups.Padding + 4));
                }
                return new Vec2(w, bottom + t + b);
            }
            case var type when ControlMetrics.ImplicitSize(type, 0) is not null:
            {
                var text = ControlMetrics.HasText(type) ? Metrics.MeasureText(Text(id, "text"), Style(id), null).X : 0;
                return ControlMetrics.ImplicitSize(type, text)!.Value;
            }
            default:
                // A project component is as big as its file's root.
                if (Document.Types.Source(item.TypeName) is { } source && Depth < 4 && source.Document(Document.Types) is { } file)
                {
                    if (!_componentSizes.TryGetValue(item.TypeName, out var size))
                    {
                        var r = new SceneLayout(file, null, Bindings, Metrics) { Depth = Depth + 1 }.Geometry(file.RootId);
                        _componentSizes[item.TypeName] = size = new Vec2(r.Width, r.Height);
                    }
                    return size;
                }
                return default;
        }
    }

    public TextStyle Style(ItemId id) => new(
        Text(id, "font.family"),
        Number(id, "font.pixelSize", 14) is > 0 and var px ? px : 14,
        Bool(id, "font.bold") || Text(id, "font.weight") is "Font.Bold" or "Font.DemiBold" or "Font.Black",
        Bool(id, "font.italic"));

    // ---- Positioners and layouts ----

    private IEnumerable<ItemId> LaidOutChildren(ItemId parent) =>
        Document[parent].Children.Where(c => IsVisual(Document[c]) && Bool(c, "visible", true));

    private double Spacing(ItemId id) =>
        Number(id, "spacing", Document[id].TypeName.EndsWith("Layout", StringComparison.Ordinal) ? 5 : 0);

    /// <summary>A child's preferred size inside a layout or positioner.</summary>
    private Vec2 Preferred(ItemId child)
    {
        var size = OwnSize(child, null, null);
        var pw = Document.Value(child, "Layout.preferredWidth", State) is not null ? Number(child, "Layout.preferredWidth") : size.X;
        var ph = Document.Value(child, "Layout.preferredHeight", State) is not null ? Number(child, "Layout.preferredHeight") : size.Y;
        return new Vec2(pw, ph);
    }

    private Vec2 ContentSize(ItemId id)
    {
        var item = Document[id];
        var children = LaidOutChildren(id).ToList();
        if (children.Count == 0)
            return default;
        var sizes = children.Select(Preferred).ToList();
        var gaps = Spacing(id) * (children.Count - 1);
        return item.TypeName switch
        {
            "Row" or "RowLayout" or "Flow" => new Vec2(sizes.Sum(s => s.X) + gaps, sizes.Max(s => s.Y)),
            "Grid" => GridSize(id, sizes),
            _ => new Vec2(sizes.Max(s => s.X), sizes.Sum(s => s.Y) + gaps),
        };
    }

    private int GridColumns(ItemId id) => Math.Max(1, (int)Number(id, "columns", 4));

    private Vec2 GridSize(ItemId id, List<Vec2> sizes)
    {
        var columns = GridColumns(id);
        var spacing = Spacing(id);
        var colWidths = Enumerable.Range(0, columns).Select(c => sizes.Where((_, i) => i % columns == c).DefaultIfEmpty().Max(s => s.X)).ToList();
        var rows = (sizes.Count + columns - 1) / columns;
        var rowHeights = Enumerable.Range(0, rows).Select(r => sizes.Skip(r * columns).Take(columns).Max(s => s.Y)).ToList();
        return new Vec2(colWidths.Sum() + spacing * (columns - 1), rowHeights.Sum() + spacing * (rows - 1));
    }

    /// <summary>Places the children of a positioner or layout.</summary>
    private void Arrange(ItemId parentId)
    {
        if (!_arranged.Add(parentId))
            return;
        var parent = Document[parentId];
        var children = LaidOutChildren(parentId).ToList();
        if (children.Count == 0)
            return;
        var spacing = Spacing(parentId);
        var bounds = Geometry(parentId);
        var sizes = children.Select(Preferred).ToList();
        bool Fill(ItemId c, string axis) => Bool(c, $"Layout.fill{axis}");
        switch (parent.TypeName)
        {
            case "Row":
            case "Column":
            {
                var horizontal = parent.TypeName == "Row";
                double pos = 0;
                for (var i = 0; i < children.Count; i++)
                {
                    var s = sizes[i];
                    _placedByParent[children[i]] = horizontal ? new Rect(pos, 0, s.X, s.Y) : new Rect(0, pos, s.X, s.Y);
                    pos += (horizontal ? s.X : s.Y) + spacing;
                }
                break;
            }
            case "Menu":
            {
                // Items stacked, each the menu's width.
                double pos = 0;
                foreach (var (child, size) in children.Zip(sizes))
                {
                    _placedByParent[child] = new Rect(0, pos, bounds.Width, size.Y);
                    pos += size.Y;
                }
                break;
            }
            case "SwipeView":
            {
                // Pages side by side, each the view's size, scrolled to the current one.
                var vertical = Text(parentId, "orientation") == "Qt.Vertical";
                var current = Number(parentId, "currentIndex");
                for (var i = 0; i < children.Count; i++)
                {
                    var offset = i - current;
                    _placedByParent[children[i]] = vertical
                        ? new Rect(0, offset * bounds.Height, bounds.Width, bounds.Height)
                        : new Rect(offset * bounds.Width, 0, bounds.Width, bounds.Height);
                }
                break;
            }
            case "TabBar":
            {
                // Tabs share the bar's width equally.
                var each = bounds.Width / children.Count;
                for (var i = 0; i < children.Count; i++)
                    _placedByParent[children[i]] = new Rect(i * each, 0, each, bounds.Height);
                break;
            }
            case "Flow":
            {
                double x = 0, y = 0, rowHeight = 0;
                for (var i = 0; i < children.Count; i++)
                {
                    var s = sizes[i];
                    if (x > 0 && x + s.X > bounds.Width && bounds.Width > 0)
                    {
                        x = 0;
                        y += rowHeight + spacing;
                        rowHeight = 0;
                    }
                    _placedByParent[children[i]] = new Rect(x, y, s.X, s.Y);
                    x += s.X + spacing;
                    rowHeight = Math.Max(rowHeight, s.Y);
                }
                break;
            }
            case "Grid":
            {
                var columns = GridColumns(parentId);
                var colWidths = Enumerable.Range(0, columns).Select(c => sizes.Where((_, i) => i % columns == c).DefaultIfEmpty().Max(s => s.X)).ToList();
                double y = 0;
                for (var row = 0; row * columns < children.Count; row++)
                {
                    double x = 0, rowHeight = 0;
                    for (var col = 0; col < columns && row * columns + col < children.Count; col++)
                    {
                        var i = row * columns + col;
                        _placedByParent[children[i]] = new Rect(x, y, sizes[i].X, sizes[i].Y);
                        x += colWidths[col] + spacing;
                        rowHeight = Math.Max(rowHeight, sizes[i].Y);
                    }
                    y += rowHeight + spacing;
                }
                break;
            }
            case "RowLayout":
            case "ColumnLayout":
            {
                var horizontal = parent.TypeName == "RowLayout";
                var (main, cross) = horizontal ? ("Width", "Height") : ("Height", "Width");
                var available = (horizontal ? bounds.Width : bounds.Height) - spacing * (children.Count - 1);
                var crossSize = horizontal ? bounds.Height : bounds.Width;
                var fixedTotal = children.Select((c, i) => Fill(c, main) ? 0 : (horizontal ? sizes[i].X : sizes[i].Y)).Sum();
                var fillers = children.Count(c => Fill(c, main));
                var share = fillers > 0 ? Math.Max(0, (available - fixedTotal) / fillers) : 0;
                double pos = 0;
                for (var i = 0; i < children.Count; i++)
                {
                    var c = children[i];
                    var along = Fill(c, main) ? share : horizontal ? sizes[i].X : sizes[i].Y;
                    var across = Fill(c, cross) ? crossSize : horizontal ? sizes[i].Y : sizes[i].X;
                    var offset = (crossSize - across) / 2; // Layouts center items across by default.
                    _placedByParent[c] = horizontal ? new Rect(pos, offset, along, across) : new Rect(offset, pos, across, along);
                    pos += along + spacing;
                }
                break;
            }
        }
    }

    // ---- Hit testing ----

    /// <summary>The topmost shown item at a point in scene coordinates, skipping locked and hidden ones.</summary>
    public ItemId? HitTest(double x, double y, Func<Item, bool>? selectable = null)
    {
        return Visit(Document.RootId);

        ItemId? Visit(ItemId id)
        {
            var item = Document[id];
            if (item.Editor.Hidden || !Bool(id, "visible", true))
                return null;
            foreach (var child in OrderedChildren(id).Reverse())
                if (Visit(child) is { } hit)
                    return hit;
            if (!IsVisual(item) || item.Editor.Locked || Document.Ancestors(id).Any(a => a.Editor.Locked))
                return null;
            return SceneRect(id).Contains(x, y) && (selectable?.Invoke(item) ?? true) ? id : null;
        }
    }

    /// <summary>Children in paint order: by z, then file order.</summary>
    public IEnumerable<ItemId> OrderedChildren(ItemId id) =>
        Document[id].Children.Select((c, i) => (c, i)).OrderBy(p => Number(p.c, "z")).ThenBy(p => p.i).Select(p => p.c);
}
