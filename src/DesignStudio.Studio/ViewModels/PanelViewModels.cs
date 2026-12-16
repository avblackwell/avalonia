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

    public string Glyph => TypeName switch
    {
        "Rectangle" => "▭",
        "Text" or "Label" => "T",
        "Image" => "▣",
        "Row" or "RowLayout" => "⇹",
        "Column" or "ColumnLayout" => "⇳",
        "Button" => "◙",
        "MouseArea" => "☝",
        _ => "◇",
    };

    partial void OnTypeNameChanged(string value) => OnPropertyChanged(nameof(Glyph));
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
    public IBrush Swatch => IsColor && Rgba.Parse(Text) is { } c ? new SolidColorBrush(Player.Painter.ToColor(c)) : Brushes.Transparent;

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
public sealed partial class HandlerRowViewModel(string signal, string code, Action<HandlerRowViewModel> commit, Action<HandlerRowViewModel> remove) : ObservableObject
{
    public string Signal { get; } = signal;
    public string InitialCode { get; } = code;

    [ObservableProperty]
    public partial string Code { get; set; } = code;

    [RelayCommand]
    private void Commit() => commit(this);

    [RelayCommand]
    private void Remove() => remove(this);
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
