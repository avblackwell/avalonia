using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Media;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

/// <summary>One row of the Navigator: an item and its children.</summary>
public sealed partial class NavigatorNode(ItemId id) : ObservableObject
{
    public ItemId Id { get; } = id;

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial string TypeName { get; set; } = "";

    [ObservableProperty]
    public partial bool IsExpanded { get; set; } = true;

    [ObservableProperty]
    public partial bool IsHidden { get; set; }

    [ObservableProperty]
    public partial bool IsLocked { get; set; }

    public ObservableCollection<NavigatorNode> Children { get; } = [];

    /// <summary>The annotation's name and comment count, shown beside the item; null without one.</summary>
    public string? Annotation { get; init; }

    public bool HasAnnotation => Annotation is not null;

    /// <summary>Whether the item is an instance of one of the project's components, which the Navigator shows in purple.</summary>
    public bool IsComponent { get; init; }

    /// <summary>Hidden and locked items keep their eye and lock showing; other rows show them on hover.</summary>
    public bool IsPinned => IsHidden || IsLocked;

    /// <summary>The Lucide icon for the item's type, as Figma's layer icons.</summary>
    public string Icon => IsComponent ? "diamond" : TypeName switch
    {
        "Rectangle" => "square",
        "Text" or "Label" or "TextEdit" or "TextInput" or "TextField" or "TextArea" => "type",
        "Image" or "AnimatedImage" or "BorderImage" => "image",
        "Row" or "RowLayout" or "Flow" => "columns-3",
        "Column" or "ColumnLayout" or "ListView" or "Repeater" => "rows-3",
        "Grid" or "GridLayout" or "GridView" => "layout-grid",
        "MouseArea" or "TapHandler" => "mouse-pointer-click",
        "Button" or "RoundButton" or "ToolButton" => "rectangle-horizontal",
        "Timer" => "timer",
        "Path" or "Shape" => "spline",
        "State" or "Transition" or "PropertyAnimation" or "NumberAnimation" => "activity",
        _ => "hash",
    };

    partial void OnTypeNameChanged(string value) => OnPropertyChanged(nameof(Icon));

    partial void OnIsHiddenChanged(bool value) => OnPropertyChanged(nameof(IsPinned));

    partial void OnIsLockedChanged(bool value) => OnPropertyChanged(nameof(IsPinned));
}

/// <summary>A type in the Components library.</summary>
public sealed record ComponentEntry(string TypeName, string Module);

public sealed record ComponentGroup(string Name, IReadOnlyList<ComponentEntry> Components);

/// <summary>A section of the Properties view.</summary>
public sealed record PropertyGroupViewModel(string Name, IReadOnlyList<PropertyRowViewModel> Rows);

/// <summary>One property in the Properties view. Typing a value and pressing Enter commits it;
/// text that does not parse as a value of the property's kind becomes a binding.</summary>
public sealed partial class PropertyRowViewModel : ObservableObject
{
    private readonly Action<PropertyRowViewModel, string> _commit;
    private readonly Action<PropertyRowViewModel> _reset;

    public PropertyRowViewModel(string name, string label, PropKind? kind, string text, bool isSet, bool isBinding,
        Action<PropertyRowViewModel, string> commit, Action<PropertyRowViewModel> reset)
    {
        Name = name;
        Label = label;
        Kind = kind;
        Text = text;
        InitialText = text;
        IsSet = isSet;
        IsBinding = isBinding;
        _commit = commit;
        _reset = reset;
        Choices = kind is PropKind.EnumKind e ? e.Names : [];
    }

    public string Name { get; }
    public string Label { get; }
    /// <summary>The text shown before any typing: committing it unchanged does nothing.</summary>
    public string InitialText { get; }
    public PropKind? Kind { get; }
    public bool IsSet { get; }
    public bool IsBinding { get; }
    public IReadOnlyList<string> Choices { get; }

    [ObservableProperty]
    public partial string Text { get; set; }

    public bool IsBool => Kind is PropKind.BoolKind && !IsBinding;
    public bool IsEnum => Kind is PropKind.EnumKind && !IsBinding;
    public bool IsColor => Kind is PropKind.ColorKind;
    public bool IsText => !IsBool && !IsEnum;

    /// <summary>The swatch for color properties.</summary>
    public IBrush Swatch => IsColor && (Rgba.Parse(Text) ?? (IsBinding && Text == InitialText ? Resolved : null)) is { } c
        ? new SolidColorBrush(Player.Painter.ToColor(c)) : Brushes.Transparent;

    /// <summary>For a bound color, the color the binding gives, as the canvas shows it.</summary>
    public Rgba? Resolved { get; init; }

    /// <summary>The color the picker shows and edits. Each change previews on the canvas; closing the picker
    /// makes all of them one undo step.</summary>
    public Color PickerColor
    {
        get => Player.Painter.ToColor(Rgba.Parse(Text) ?? Resolved ?? new Rgba(0, 0, 0));
        set
        {
            var rgba = new Rgba(value.R / 255f, value.G / 255f, value.B / 255f, value.A / 255f);
            if (Rgba.Parse(Text) == rgba)
                return;
            Text = rgba.ToHex();
            PreviewColor?.Invoke(this, rgba);
            OnPropertyChanged(nameof(Swatch));
        }
    }

    public Action<PropertyRowViewModel, Rgba>? PreviewColor { get; init; }

    public Action? FinishColor { get; init; }

    [RelayCommand]
    private void ColorPickerClosed() => FinishColor?.Invoke();

    public bool Checked
    {
        get => Text == "true";
        set => Commit(value ? "true" : "false");
    }

    public string? Choice
    {
        get => Choices.Contains(Text) ? Text : null;
        set
        {
            if (value is not null && value != Text)
                Commit(value);
        }
    }

    [RelayCommand]
    public void Commit(string? text) => _commit(this, text ?? Text);

    /// <summary>Whether the text is marked for translation, <c>qsTr("...")</c>; it shows as the text itself.</summary>
    public bool IsTranslated { get; init; }

    /// <summary>The design tokens this property can bind to, by path.</summary>
    public IReadOnlyList<string> Tokens { get; init; } = [];

    public bool HasTokens => Tokens.Count > 0;

    public Action<PropertyRowViewModel, string>? BindToken { get; init; }

    /// <summary>Binds the property to a design token, as Qt Design Studio's Bind to Design Token.</summary>
    [RelayCommand]
    private void BindTo(string path) => BindToken?.Invoke(this, path);

    [RelayCommand]
    private void Reset() => _reset(this);
}

/// <summary>A state card: the base state or a named state.</summary>
public sealed partial class StateChipViewModel(StateId? id, string name, bool isDefault) : ObservableObject
{
    public StateId? Id { get; } = id;
    public string Name { get; } = name;
    public bool IsBase => Id is null;
    public bool IsDefault { get; } = isDefault;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }
}

/// <summary>A transition in the Transitions view: where it goes, a bar per animation, and whether it can be
/// edited (one the editor can write back without losing anything).</summary>
public sealed partial class TransitionRowViewModel(int index, string from, string to, bool reversible, bool editable,
    IReadOnlyList<TransitionBarViewModel> bars, Action<int, Func<Scene.TransitionSpec, Scene.TransitionSpec>> edit) : ObservableObject
{
    public int Index { get; } = index;
    public bool Editable { get; } = editable;
    public IReadOnlyList<TransitionBarViewModel> Bars { get; } = bars;

    public static string Display(string state) => state switch { "*" => "any", "" => "base", _ => state };
    public static string Spec(string display) => display switch { "any" => "*", "base" => "", _ => display };

    public string Title => $"{Display(from)} → {Display(to)}{(reversible ? " (reversible)" : "")}";

    public string From
    {
        get => Display(from);
        set
        {
            if (Spec(value) != from)
                edit(Index, t => t with { From = Spec(value) });
        }
    }

    public string To
    {
        get => Display(to);
        set
        {
            if (Spec(value) != to)
                edit(Index, t => t with { To = Spec(value) });
        }
    }

    public bool Reversible
    {
        get => reversible;
        set
        {
            if (value != reversible)
                edit(Index, t => t with { Reversible = value });
        }
    }
}

/// <summary>One animation as a bar on the time ruler, 1 px per 5 ms, with its timing and easing editable.</summary>
public sealed partial class TransitionBarViewModel(string label, double delay, double duration, string easing, Action<Func<Scene.TransitionAnimation, Scene.TransitionAnimation>>? edit = null)
    : ObservableObject
{
    public const double Scale = 0.2;
    public string Label { get; } = label;
    public double Delay { get; } = delay;
    public double Duration { get; } = duration;
    public bool Editable => edit is not null;
    public Avalonia.Thickness Offset => new(ShownDelay * Scale, 0, 0, 0);
    public double Width => Math.Max(4, ShownDuration * Scale);

    /// <summary>The timing a drag shows before it is applied.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Offset))]
    public partial double ShownDelay { get; set; } = delay;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Width))]
    public partial double ShownDuration { get; set; } = duration;

    /// <summary>Drags the bar along the ruler by <paramref name="dx"/> pixels, or its end when
    /// <paramref name="end"/>; whole 10 ms steps.</summary>
    public void DragBy(double dx, bool end)
    {
        if (end)
            ShownDuration = Math.Max(0, ShownDuration + dx / Scale);
        else
            ShownDelay = Math.Max(0, ShownDelay + dx / Scale);
    }

    /// <summary>Applies a drag as one edit, or puts the bar back when nothing changed.</summary>
    public void EndDrag()
    {
        var (d, l) = (Math.Round(ShownDelay / 10) * 10, Math.Round(ShownDuration / 10) * 10);
        if (d != Delay || l != Duration)
            edit?.Invoke(a => a with { Delay = d, Duration = l });
        else
            (ShownDelay, ShownDuration) = (Delay, Duration);
    }
    public string Tip => $"{Label}: {Duration:0} ms after {Delay:0} ms, {easing}";

    private static double? Parse(string text) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v >= 0 ? Math.Round(v) : null;

    public string DelayText
    {
        get => Scene.Timelines.Format(Delay);
        set
        {
            if (Parse(value) is { } v && v != Delay)
                edit?.Invoke(a => a with { Delay = v });
        }
    }

    public string DurationText
    {
        get => Scene.Timelines.Format(Duration);
        set
        {
            if (Parse(value) is { } v && v != Duration)
                edit?.Invoke(a => a with { Duration = v });
        }
    }

    public string Easing
    {
        get => easing;
        set
        {
            if (value != easing)
                edit?.Invoke(a => a with { Easing = value });
        }
    }
}

/// <summary>A signal handler in the Connections view, such as <c>onClicked</c>, with its code.</summary>
public sealed partial class HandlerRowViewModel : ObservableObject
{
    private readonly Action<HandlerRowViewModel> _commit;
    private readonly Action<HandlerRowViewModel> _remove;
    private bool _building;

    public HandlerRowViewModel(string signal, string code, Action<HandlerRowViewModel> commit, Action<HandlerRowViewModel> remove,
        HandlerChoices? choices = null)
    {
        Signal = signal;
        InitialCode = code;
        _commit = commit;
        _remove = remove;
        Choices = choices ?? HandlerChoices.Empty;
        Code = code;
        // Code the builder can show opens in it.
        IsVisual = Load(code);
    }

    public string Signal { get; }
    public string InitialCode { get; }
    public HandlerChoices Choices { get; }

    [ObservableProperty]
    public partial string Code { get; set; }

    /// <summary>Whether the action builder shows the handler, rather than its code.</summary>
    [ObservableProperty]
    public partial bool IsVisual { get; set; }

    [ObservableProperty]
    public partial string? BuilderError { get; private set; }

    public ActionEditorViewModel? Action { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasElse))]
    public partial ActionEditorViewModel? Otherwise { get; private set; }

    public bool HasElse => Otherwise is not null;

    public ObservableCollection<ConditionRowViewModel> Conditions { get; } = [];

    public bool HasCondition => Conditions.Count > 0;

    /// <summary>Marks the first comparison, which shows IF rather than AND or OR.</summary>
    private void MarkFirst()
    {
        for (var i = 0; i < Conditions.Count; i++)
            Conditions[i].IsFirst = i == 0;
    }

    /// <summary>Reads code into the builder; false when the builder cannot show it.</summary>
    private bool Load(string code)
    {
        if (HandlerStatement.Parse(code) is not { } statement)
            return false;
        _building = true;
        try
        {
            Action = Watch(ActionEditorViewModel.From(statement.Action, Choices));
            Otherwise = statement.Otherwise is { } o ? Watch(ActionEditorViewModel.From(o, Choices)) : null;
            Conditions.Clear();
            foreach (var c in statement.Condition)
                Conditions.Add(WatchCondition(new ConditionRowViewModel(c, RemoveCondition)));
            MarkFirst();
            OnPropertyChanged(nameof(Action));
            OnPropertyChanged(nameof(HasCondition));
        }
        finally
        {
            _building = false;
        }
        return true;
    }

    private ActionEditorViewModel Watch(ActionEditorViewModel action)
    {
        action.Changed += (_, _) => Rebuild();
        return action;
    }

    private ConditionRowViewModel WatchCondition(ConditionRowViewModel row)
    {
        row.Changed += (_, _) => Rebuild();
        return row;
    }

    /// <summary>The builder's statement as code, into <see cref="Code"/>.</summary>
    private void Rebuild()
    {
        if (_building || Action is null)
            return;
        var statement = new HandlerStatement(Conditions.Select(c => c.ToComparison()).ToList(), Action.ToAction(), Otherwise?.ToAction());
        _building = true;
        Code = statement.ToJs();
        _building = false;
    }

    partial void OnIsVisualChanged(bool value)
    {
        if (!value || _building)
            return;
        BuilderError = null;
        if (!Load(Code))
        {
            BuilderError = "The action builder shows one action, or one if with an else. Edit this handler as code.";
            IsVisual = false;
        }
    }

    [RelayCommand]
    private void AddCondition()
    {
        if (Action is null)
            return;
        Conditions.Add(WatchCondition(new ConditionRowViewModel(new Comparison(true, Choices.ItemNames.FirstOrDefault() is { } n ? $"{n}.visible" : "true", Compare.Equal, "true"), RemoveCondition)));
        MarkFirst();
        OnPropertyChanged(nameof(HasCondition));
        Rebuild();
    }

    private void RemoveCondition(ConditionRowViewModel row)
    {
        Conditions.Remove(row);
        MarkFirst();
        if (Conditions.Count == 0)
            Otherwise = null;
        OnPropertyChanged(nameof(HasCondition));
        Rebuild();
    }

    [RelayCommand]
    private void ToggleElse()
    {
        if (Action is null || Conditions.Count == 0)
            return;
        Otherwise = Otherwise is null ? Watch(ActionEditorViewModel.From(new HandlerAction.PrintMessage(""), Choices)) : null;
        Rebuild();
    }

    [RelayCommand]
    private void Commit() => _commit(this);

    [RelayCommand]
    private void Remove() => _remove(this);
}

/// <summary>What the action builder offers to pick: the file's ids, its states, and each item's functions and
/// properties.</summary>
public sealed record HandlerChoices(IReadOnlyList<string> ItemNames, IReadOnlyList<string> StateNames,
    Func<string, IReadOnlyList<string>> FunctionsOf, Func<string, IReadOnlyList<string>> PropertiesOf)
{
    public static readonly HandlerChoices Empty = new([], [], _ => [], _ => []);
}

/// <summary>One action in the action builder: its kind and the fields that kind has.</summary>
public sealed partial class ActionEditorViewModel : ObservableObject
{
    private bool _loading;

    public ActionEditorViewModel(HandlerChoices choices) => Choices = choices;

    public HandlerChoices Choices { get; }

    public IReadOnlyList<string> Kinds => HandlerAction.Kinds;

    public event EventHandler? Changed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCall), nameof(IsAssign), nameof(IsState), nameof(IsSet), nameof(IsPrint), nameof(HasTarget))]
    public partial int Kind { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Functions), nameof(Properties))]
    public partial string Target { get; set; } = "";

    [ObservableProperty]
    public partial string Function { get; set; } = "";

    [ObservableProperty]
    public partial string Property { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SourceProperties))]
    public partial string Source { get; set; } = "";

    [ObservableProperty]
    public partial string SourceProperty { get; set; } = "";

    [ObservableProperty]
    public partial string State { get; set; } = "";

    [ObservableProperty]
    public partial string Value { get; set; } = "";

    [ObservableProperty]
    public partial string Message { get; set; } = "";

    public bool IsCall => Kind == 0;
    public bool IsAssign => Kind == 1;
    public bool IsState => Kind == 2;
    public bool IsSet => Kind == 3;
    public bool IsPrint => Kind == 4;
    public bool HasTarget => !IsPrint;

    public IReadOnlyList<string> Functions => Choices.FunctionsOf(Target);
    public IReadOnlyList<string> Properties => Choices.PropertiesOf(Target);
    public IReadOnlyList<string> SourceProperties => Choices.PropertiesOf(Source);

    public static ActionEditorViewModel From(HandlerAction action, HandlerChoices choices)
    {
        var vm = new ActionEditorViewModel(choices) { _loading = true };
        vm.Kind = action.Kind;
        switch (action)
        {
            case HandlerAction.CallFunction c:
                (vm.Target, vm.Function) = (c.Target, c.Function);
                break;
            case HandlerAction.Assign a:
                (vm.Target, vm.Property, vm.Source, vm.SourceProperty) = (a.Target, a.Property, a.Source, a.SourceProperty);
                break;
            case HandlerAction.ChangeState s:
                (vm.Target, vm.State) = (s.Target, s.State);
                break;
            case HandlerAction.SetProperty p:
                (vm.Target, vm.Property, vm.Value) = (p.Target, p.Property, p.Value);
                break;
            case HandlerAction.PrintMessage m:
                vm.Message = m.Message;
                break;
        }
        vm._loading = false;
        return vm;
    }

    public HandlerAction ToAction()
    {
        var target = Target.Trim().Length > 0 ? Target.Trim() : Choices.ItemNames.FirstOrDefault() ?? "root";
        return Kind switch
        {
            0 => new HandlerAction.CallFunction(target, Function.Trim()),
            1 => new HandlerAction.Assign(target, Property.Trim(), Source.Trim(), SourceProperty.Trim()),
            2 => new HandlerAction.ChangeState(target, State),
            3 => new HandlerAction.SetProperty(target, Property.Trim(), Value.Trim()),
            _ => new HandlerAction.PrintMessage(Message),
        };
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_loading && e.PropertyName is nameof(Kind) or nameof(Target) or nameof(Function) or nameof(Property) or nameof(Source)
                or nameof(SourceProperty) or nameof(State) or nameof(Value) or nameof(Message))
            Changed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>One comparison of an action's condition: <c>left === right</c>, joined to the one before with AND or OR.</summary>
public sealed partial class ConditionRowViewModel : ObservableObject
{
    private readonly Action<ConditionRowViewModel> _remove;

    public ConditionRowViewModel(Comparison comparison, Action<ConditionRowViewModel> remove)
    {
        _remove = remove;
        Join = comparison.And ? 0 : 1;
        Left = comparison.Left;
        CompareIndex = (int)comparison.Compare;
        Right = comparison.Right;
    }

    public static IReadOnlyList<string> Joins { get; } = ["AND", "OR"];
    public static IReadOnlyList<string> Compares => Logic.CompareLabels;

    public event EventHandler? Changed;

    [ObservableProperty]
    public partial int Join { get; set; }

    /// <summary>The first comparison reads IF; later ones join with AND or OR.</summary>
    [ObservableProperty]
    public partial bool IsFirst { get; set; }

    [ObservableProperty]
    public partial string Left { get; set; }

    [ObservableProperty]
    public partial int CompareIndex { get; set; }

    [ObservableProperty]
    public partial string Right { get; set; }

    public Comparison ToComparison() => new(Join == 0, Left.Trim(), (Compare)Math.Clamp(CompareIndex, 0, 3), Right.Trim());

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(Join) or nameof(Left) or nameof(CompareIndex) or nameof(Right))
            Changed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Remove() => _remove(this);
}

/// <summary>A bound property in the Bindings tab.</summary>
public sealed partial class BindingRowViewModel(string property, string expression, Action<BindingRowViewModel> commit, Action<BindingRowViewModel> remove) : ObservableObject
{
    public string Property { get; } = property;

    [ObservableProperty]
    public partial string Expression { get; set; } = expression;

    [RelayCommand]
    private void Commit() => commit(this);

    [RelayCommand]
    private void Remove() => remove(this);
}

/// <summary>A custom property (<c>property real speed: 1.5</c>) in the Properties tab of Connections.</summary>
public sealed partial class CustomPropertyRowViewModel(CustomProperty property, Action<CustomPropertyRowViewModel> commit, Action<CustomPropertyRowViewModel> remove) : ObservableObject
{
    public static IReadOnlyList<string> Types { get; } = ["bool", "int", "real", "double", "string", "color", "url", "var", "list<var>", "alias"];

    public CustomProperty Original { get; } = property;

    [ObservableProperty]
    public partial string Type { get; set; } = property.Type;

    [ObservableProperty]
    public partial string Name { get; set; } = property.Name;

    [ObservableProperty]
    public partial string Value { get; set; } = property.Value ?? "";

    partial void OnTypeChanged(string value)
    {
        if (value != Original.Type)
            commit(this);
    }

    [RelayCommand]
    private void Commit() => commit(this);

    [RelayCommand]
    private void Remove() => remove(this);
}

/// <summary>A file in the Assets view.</summary>
public sealed class AssetViewModel(DesignStudio.Scene.Projects.Asset asset)
{
    private Avalonia.Media.Imaging.Bitmap? _thumbnail;
    private bool _loaded;

    public DesignStudio.Scene.Projects.Asset Asset { get; } = asset;
    public string Name => Asset.FileName;
    public string Folder => Asset.Folder.Length == 0 ? "/" : Asset.Folder;

    public string Detail => Asset.Size is var (w, h)
        ? $"{DesignStudio.Scene.Projects.Assets.Label(Asset.Kind)} · {w}×{h}"
        : DesignStudio.Scene.Projects.Assets.Label(Asset.Kind);

    /// <summary>A small picture of an image asset, read on first use.</summary>
    public Avalonia.Media.Imaging.Bitmap? Thumbnail
    {
        get
        {
            if (_loaded || Asset.Kind != DesignStudio.Scene.Projects.AssetKind.Image)
                return _thumbnail;
            _loaded = true;
            try
            {
                using var stream = File.OpenRead(Asset.Path);
                _thumbnail = Avalonia.Media.Imaging.Bitmap.DecodeToWidth(stream, 48);
            }
            catch (Exception)
            {
                // Formats Skia cannot read, such as SVG, show no picture.
                _thumbnail = null;
            }
            return _thumbnail;
        }
    }
}

/// <summary>An entry of View > Controls Style.</summary>
public sealed record ControlStyleChoice(DesignStudio.Scene.Projects.ControlStyle Style, bool Current)
{
    public string Label => Current ? $"✓ {Style}" : $"   {Style}";
}

/// <summary>A row of the Issues view.</summary>
public sealed record IssueViewModel(DesignStudio.Scene.Severity Severity, DesignStudio.Scene.ItemId? Item, string Message)
{
    public string Glyph => Severity == DesignStudio.Scene.Severity.Error ? "⛔" : "⚠";
    public Avalonia.Media.IBrush Brush => Severity == DesignStudio.Scene.Severity.Error ? Avalonia.Media.Brushes.IndianRed : Avalonia.Media.Brushes.Goldenrod;
}
