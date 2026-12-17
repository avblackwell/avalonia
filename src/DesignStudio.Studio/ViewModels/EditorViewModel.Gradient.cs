using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

public sealed partial class EditorViewModel
{
    /// <summary>The Gradient section of Properties, for a selected Rectangle or shape with a fill; null otherwise.</summary>
    [ObservableProperty]
    public partial GradientEditorViewModel? GradientEditor { get; set; }

    /// <summary>The stop the Gradient section had selected, so it stays selected after an edit.</summary>
    private GradientStopSpec? _gradientStop;

    /// <summary>The item as it was when a gradient drag began: each step of the drag is set against it.</summary>
    private (ItemId Id, IReadOnlyList<string> Preserved)? _gradientBase;

    private void RefreshGradientEditor()
    {
        if (Selection is not [var id] || Document.Get(id) is not { } item || !HasFill(item))
        {
            GradientEditor = null;
            return;
        }
        GradientEditor = new GradientEditorViewModel(this, GradientSpec.Of(item), _gradientStop,
            fallback: Document.Value(id, item.TypeName == "Rectangle" ? "color" : "fillColor", CurrentState) is PropValue.Color { Value: var c } ? c : new Rgba(1, 1, 1));
    }

    /// <summary>Rectangles and the Studio shapes with a fill can have a gradient.</summary>
    private bool HasFill(Item item) =>
        item.TypeName == "Rectangle" || Document.Types.Get(item.TypeName)?.Props.Any(p => p.Name == "fillColor") == true;

    internal void RememberGradientStop(GradientStopSpec? stop) => _gradientStop = stop;

    /// <summary>Sets the selected item's gradient, or removes it when null, as one undo step.</summary>
    internal void CommitGradient(string label, GradientSpec? gradient)
    {
        if (Selection is [var id] && Document.Get(id) is { } item)
            Edit(label, [GradientSpec.SetOp(item, gradient)]);
    }

    /// <summary>Shows a gradient a drag or the color picker is on; <see cref="FinishColorEdit"/> makes all of it one
    /// undo step.</summary>
    internal void PreviewGradient(string label, GradientSpec gradient)
    {
        if (Selection is not [var id] || Document.Get(id) is not { } item)
            return;
        if (_gesture is null)
        {
            BeginGesture(label);
            _colorEditing = true;
            _gradientBase = (id, item.Preserved.ToList());
        }
        try
        {
            _gesture!.Update([GradientSpec.SetOp(_gradientBase!.Value.Id, _gradientBase.Value.Preserved, gradient)]);
        }
        catch (OpException e)
        {
            Status = e.Message;
        }
    }
}

/// <summary>The Gradient section: which way the gradient runs, its stops on a bar, and the selected stop's position
/// and color. Port of <c>gradient_editor.rs</c>.</summary>
public sealed partial class GradientEditorViewModel : ObservableObject
{
    private readonly EditorViewModel _editor;
    private readonly Rgba _fallback;

    public GradientEditorViewModel(EditorViewModel editor, GradientSpec? gradient, GradientStopSpec? remembered, Rgba fallback)
    {
        _editor = editor;
        _fallback = fallback;
        Gradient = gradient;
        var index = gradient is null || remembered is not { } r ? -1 : IndexOf(gradient, r);
        SelectedStop = gradient is null ? -1 : index >= 0 ? index : 0;
    }

    private static int IndexOf(GradientSpec gradient, GradientStopSpec stop)
    {
        for (var i = 0; i < gradient.Stops.Count; i++)
            if (gradient.Stops[i] == stop)
                return i;
        for (var i = 0; i < gradient.Stops.Count; i++)
            if (Math.Abs(gradient.Stops[i].Position - stop.Position) < 0.0005)
                return i;
        return -1;
    }

    /// <summary>The gradient as the bar shows it, including a drag in progress.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGradient), nameof(Horizontal), nameof(Selected), nameof(PositionText), nameof(SelectedColor), nameof(CanDeleteStop))]
    public partial GradientSpec? Gradient { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Selected), nameof(PositionText), nameof(SelectedColor), nameof(CanDeleteStop))]
    public partial int SelectedStop { get; set; }

    partial void OnSelectedStopChanged(int value) => _editor.RememberGradientStop(Selected);

    public bool HasGradient => Gradient is not null;

    public GradientStopSpec? Selected => Gradient is { } g && SelectedStop >= 0 && SelectedStop < g.Stops.Count ? g.Stops[SelectedStop] : null;

    /// <summary>A gradient needs two stops.</summary>
    public bool CanDeleteStop => Gradient is { Stops.Count: > 2 } && Selected is not null;

    public static IReadOnlyList<string> PresetNames { get; } = GradientSpec.Presets.Select(p => p.Name).ToList();

    public bool Horizontal
    {
        get => Gradient?.Horizontal ?? false;
        set
        {
            if (Gradient is { } g && g.Horizontal != value)
                Commit(value ? "Make gradient horizontal" : "Make gradient vertical", g with { Horizontal = value });
        }
    }

    /// <summary>The selected stop's position, 0 to 1.</summary>
    public string PositionText
    {
        get => Selected is { } s ? PropValue.FormatNumber(Math.Round(s.Position, 3)) : "";
        set
        {
            if (Gradient is { } g && Selected is { } s
                && double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p))
            {
                p = Math.Clamp(p, 0, 1);
                if (Math.Abs(p - s.Position) > 1e-9)
                    Commit("Move gradient stop", g.WithStop(SelectedStop, s with { Position = p }), s with { Position = p });
            }
        }
    }

    /// <summary>The selected stop's color. Each change previews; closing the picker makes them one undo step.</summary>
    public Color SelectedColor
    {
        get => Player.Painter.ToColor(Selected?.Color ?? new Rgba(0, 0, 0));
        set
        {
            if (Gradient is not { } g || Selected is not { } s)
                return;
            var rgba = new Rgba(value.R / 255f, value.G / 255f, value.B / 255f, value.A / 255f);
            if (rgba == s.Color)
                return;
            Preview("Set gradient stop color", g.WithStop(SelectedStop, s with { Color = rgba }));
        }
    }

    [RelayCommand]
    private void AddGradient() => Commit("Add gradient", GradientSpec.Starting(_fallback), stop: null);

    [RelayCommand]
    private void RemoveGradient() => Commit("Remove gradient", null);

    [RelayCommand]
    private void ApplyPreset(string? name)
    {
        if (GradientSpec.Presets.FirstOrDefault(p => p.Name == name) is { Gradient: { } preset })
            Commit($"Apply {name} gradient", Gradient is { } g ? preset with { Horizontal = g.Horizontal } : preset, preset.Stops[0]);
    }

    [RelayCommand]
    private void DeleteStop()
    {
        if (Gradient is { } g && CanDeleteStop)
        {
            _editor.RememberGradientStop(null);
            Commit("Delete gradient stop", g with { Stops = g.Stops.Where((_, i) => i != SelectedStop).ToList() }, stop: null);
        }
    }

    /// <summary>Adds a stop at <paramref name="position"/> with the color the gradient has there, and selects it.</summary>
    public void AddStopAt(double position)
    {
        if (Gradient is not { } g)
            return;
        var stop = new GradientStopSpec(Math.Round(Math.Clamp(position, 0, 1), 3), g.ColorAt(position));
        Commit("Add gradient stop", g with { Stops = [.. g.Stops, stop] }, stop);
    }

    /// <summary>Shows stop <paramref name="index"/> at <paramref name="position"/> while it is dragged.</summary>
    public void DragStop(int index, double position)
    {
        if (Gradient is not { } g || index < 0 || index >= g.Stops.Count)
            return;
        var stop = g.Stops[index] with { Position = Math.Round(Math.Clamp(position, 0, 1), 3) };
        _editor.RememberGradientStop(stop);
        Preview("Move gradient stop", g.WithStop(index, stop));
    }

    /// <summary>Ends a drag or a color pick as one undo step.</summary>
    public void Finish() => _editor.FinishColorEdit();

    private void Preview(string label, GradientSpec gradient)
    {
        Gradient = gradient;
        _editor.RememberGradientStop(Selected);
        _editor.PreviewGradient(label, gradient);
    }

    private void Commit(string label, GradientSpec? gradient) => Commit(label, gradient, Selected);

    private void Commit(string label, GradientSpec? gradient, GradientStopSpec? stop)
    {
        _editor.RememberGradientStop(stop);
        _editor.CommitGradient(label, gradient);
    }

    [RelayCommand]
    private void ColorPickerClosed() => Finish();
}
