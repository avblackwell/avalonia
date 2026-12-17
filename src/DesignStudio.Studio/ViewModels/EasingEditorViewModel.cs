using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

/// <summary>The easing curve editor: pick one of Qt's named curves, or drag a Bezier curve's points and handles
/// (double-click the graph to add a point), type the curve as text, preview it, and apply it to a keyframe or a
/// transition bar. Saved curves are kept in a library shared by every file.</summary>
public sealed partial class EasingEditorViewModel : ObservableObject
{
    public EasingEditorViewModel(string easing, string title = "Easing Curve", string? libraryFile = null)
    {
        Title = title;
        _libraryFile = libraryFile;
        foreach (var (name, curve) in LoadLibrary())
            Saved.Add(new SavedCurve(name, curve));
        Load(string.IsNullOrEmpty(easing) ? "Linear" : easing);
    }

    public string Title { get; }

    public IReadOnlyList<string> Presets { get; } = Scene.Easing.NamedTypes().ToList();

    public ObservableCollection<SavedCurve> Saved { get; } = [];

    /// <summary>The curve as an easing name: a preset's, or <c>Bezier(...)</c>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBezier), nameof(Curve), nameof(Preset))]
    public partial string Easing { get; private set; } = "Linear";

    /// <summary>The Bezier curve's numbers, or null while a preset is chosen.</summary>
    public IReadOnlyList<double>? Curve => Scene.Easing.BezierOf(Easing);

    public bool IsBezier => Curve is not null;

    /// <summary>The preset chosen; choosing one replaces the curve.</summary>
    public string? Preset
    {
        get => IsBezier ? null : Easing;
        set
        {
            if (value is not null && value != Easing)
                Set(value);
        }
    }

    /// <summary>The curve as text: a preset's name or the numbers of <c>easing.bezierCurve</c>. Typing a valid one
    /// changes the curve.</summary>
    [ObservableProperty]
    public partial string Text { get; set; } = "Linear";

    [ObservableProperty]
    public partial string? Error { get; private set; }

    /// <summary>The point and handle being dragged, or null.</summary>
    [ObservableProperty]
    public partial int? SelectedPoint { get; set; }

    /// <summary>How long the preview takes, in milliseconds.</summary>
    [ObservableProperty]
    public partial double PreviewDuration { get; set; } = 1000;

    /// <summary>The preview's progress in 0..1, or null when it is not playing.</summary>
    [ObservableProperty]
    public partial double? PreviewProgress { get; set; }

    [ObservableProperty]
    public partial string SaveName { get; set; } = "";

    /// <summary>What Apply gives, or null after Cancel.</summary>
    public string? Result { get; private set; }

    public event EventHandler? Done;

    /// <summary>The curve's value at <paramref name="t"/>.</summary>
    public double ValueAt(double t) => Scene.Easing.Value(Easing, t) ?? t;

    private bool _typing;

    private void Load(string easing)
    {
        if (easing.StartsWith("Easing.", StringComparison.Ordinal))
            easing = easing["Easing.".Length..];
        Set(Scene.Easing.Value(easing, 0.5) is null ? "Linear" : easing);
    }

    private void Set(string easing)
    {
        Easing = easing;
        Error = null;
        if (!_typing)
            Text = Curve is { } curve ? $"[{string.Join(", ", curve.Select(v => Timelines.Format(Math.Round(v, 4))))}]" : easing;
    }

    partial void OnTextChanged(string value)
    {
        if (_typing)
            return;
        var text = value.Trim();
        if (text.StartsWith("Easing.", StringComparison.Ordinal))
            text = text["Easing.".Length..];
        string? easing = Scene.Easing.ParseCurve(text) is { } curve ? Scene.Easing.BezierName(curve)
            : Presets.Contains(text) ? text : null;
        if (easing is null)
        {
            Error = "Type a curve name such as OutBack, or numbers such as [0.25, 0.1, 0.25, 1, 1, 1].";
            return;
        }
        _typing = true;
        try
        {
            Set(easing);
        }
        finally
        {
            _typing = false;
        }
    }

    /// <summary>The curve to edit: the Bezier curve, or one close to the preset.</summary>
    private List<double> Editable() => [.. Curve ?? Scene.Easing.ApproximateBezier(Easing)];

    /// <summary>Turns the preset into a Bezier curve to drag.</summary>
    [RelayCommand]
    private void MakeBezier() => Set(Scene.Easing.BezierName(Editable()));

    /// <summary>Points the graph can drag, in curve coordinates: for each segment its two handles and its end.
    /// Index <c>3k</c> and <c>3k+1</c> are segment k's handles, <c>3k+2</c> its end.</summary>
    public IReadOnlyList<(double X, double Y)> Points()
    {
        var curve = Curve ?? Scene.Easing.ApproximateBezier(Easing);
        return Enumerable.Range(0, curve.Count / 2).Select(i => (curve[2 * i], curve[2 * i + 1])).ToList();
    }

    /// <summary>Moves a handle or point. Times stay in order and in 0..1; the last point stays at (1, 1), and a
    /// point's handles move with it.</summary>
    public void MovePoint(int index, double x, double y)
    {
        var curve = Editable();
        var count = curve.Count / 2;
        if (index < 0 || index >= count)
            return;
        var isEnd = index % 3 == 2;
        if (isEnd && index == count - 1)
            return;
        // Times between the segment's start and end, so x keeps growing.
        if (isEnd)
        {
            // Between the point before it and the one after it.
            var segment = index / 3;
            var start = segment == 0 ? 0 : curve[2 * (3 * segment - 1)];
            var nextEnd = curve[2 * (index + 3)];
            x = Math.Clamp(x, start, nextEnd);
            var (dx, dy) = (x - curve[2 * index], y - curve[2 * index + 1]);
            // Its handles: the one before it (index - 1) and the one after it (index + 1).
            foreach (var h in new[] { index - 1, index + 1 })
            {
                curve[2 * h] += dx;
                curve[2 * h + 1] += dy;
            }
        }
        curve[2 * index] = Math.Clamp(x, 0, 1);
        curve[2 * index + 1] = y;
        // Keep every handle within its segment's times.
        for (var s = 0; s < count / 3; s++)
        {
            var s0 = s == 0 ? 0 : curve[2 * (3 * s - 1)];
            var s1 = curve[2 * (3 * s + 2)];
            for (var h = 3 * s; h < 3 * s + 2; h++)
                curve[2 * h] = Math.Clamp(curve[2 * h], s0, s1);
        }
        Set(Scene.Easing.BezierName(curve));
    }

    /// <summary>Splits the segment at time <paramref name="x"/> with a point there, on the curve.</summary>
    public void AddPoint(double x)
    {
        var curve = Editable();
        if (x <= 0.001 || x >= 0.999)
            return;
        var segments = curve.Count / 6;
        for (var s = 0; s < segments; s++)
        {
            var (sx, sy) = s == 0 ? (0.0, 0.0) : (curve[6 * s - 2], curve[6 * s - 1]);
            var (ex, ey) = (curve[6 * s + 4], curve[6 * s + 5]);
            if (x <= sx || x >= ex)
                continue;
            // Split the segment where its x is the time, by de Casteljau, so the curve keeps its shape.
            var (p1x, p1y, p2x, p2y) = (curve[6 * s], curve[6 * s + 1], curve[6 * s + 2], curve[6 * s + 3]);
            static double B(double a, double b, double c, double d, double u) =>
                Math.Pow(1 - u, 3) * a + 3 * Math.Pow(1 - u, 2) * u * b + 3 * (1 - u) * u * u * c + u * u * u * d;
            double lo = 0, hi = 1;
            for (var n = 0; n < 60; n++)
            {
                var mid = (lo + hi) / 2;
                if (B(sx, p1x, p2x, ex, mid) < x)
                    lo = mid;
                else
                    hi = mid;
            }
            var u = (lo + hi) / 2;
            static (double, double) L((double X, double Y) a, (double X, double Y) b, double t) => (a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
            var q0 = L((sx, sy), (p1x, p1y), u);
            var q1 = L((p1x, p1y), (p2x, p2y), u);
            var q2 = L((p2x, p2y), (ex, ey), u);
            var r0 = L(q0, q1, u);
            var r1 = L(q1, q2, u);
            var m = L(r0, r1, u);
            double[] first = [q0.Item1, q0.Item2, r0.Item1, r0.Item2, m.Item1, m.Item2];
            double[] second = [r1.Item1, r1.Item2, q2.Item1, q2.Item2, ex, ey];
            curve.RemoveRange(6 * s, 6);
            curve.InsertRange(6 * s, [.. first, .. second]);
            Set(Scene.Easing.BezierName(curve));
            SelectedPoint = 3 * s + 2;
            return;
        }
    }

    /// <summary>Removes the selected point, joining its two segments.</summary>
    [RelayCommand]
    private void RemovePoint()
    {
        if (SelectedPoint is not { } index || Curve is not { } current || index % 3 != 2 || index == current.Count / 2 - 1)
            return;
        var curve = current.ToList();
        var s = index / 3;
        // Keep the first handle of this segment and the second of the next.
        double[] joined = [curve[6 * s], curve[6 * s + 1], curve[6 * s + 8], curve[6 * s + 9], curve[6 * s + 10], curve[6 * s + 11]];
        curve.RemoveRange(6 * s, 12);
        curve.InsertRange(6 * s, joined);
        SelectedPoint = null;
        Set(Scene.Easing.BezierName(curve));
    }

    // ---- Library ----

    private readonly string? _libraryFile;

    public sealed record SavedCurve(string Name, string Easing);

    [RelayCommand]
    private void SaveToLibrary()
    {
        var name = SaveName.Trim();
        if (name.Length == 0)
        {
            Error = "Name the curve to save it.";
            return;
        }
        var existing = Saved.FirstOrDefault(s => s.Name == name);
        if (existing is not null)
            Saved.Remove(existing);
        Saved.Add(new SavedCurve(name, Easing));
        SaveName = "";
        WriteLibrary();
    }

    [RelayCommand]
    private void UseSaved(SavedCurve curve) => Set(curve.Easing);

    [RelayCommand]
    private void DeleteSaved(SavedCurve curve)
    {
        Saved.Remove(curve);
        WriteLibrary();
    }

    /// <summary>Where saved curves are kept: one <c>name&lt;TAB&gt;curve</c> per line.</summary>
    public static string DefaultLibraryFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesignStudio", "easing-curves.txt");

    private IEnumerable<(string, string)> LoadLibrary()
    {
        if (_libraryFile is null || !File.Exists(_libraryFile))
            yield break;
        foreach (var line in File.ReadAllLines(_libraryFile))
            if (line.Split('\t') is [var name, var easing] && Scene.Easing.Value(easing, 0.5) is not null)
                yield return (name, easing);
    }

    private void WriteLibrary()
    {
        if (_libraryFile is null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_libraryFile)!);
            File.WriteAllLines(_libraryFile, Saved.Select(s => $"{s.Name}\t{s.Easing}"));
        }
        catch (IOException)
        {
            Error = "The curve library could not be saved.";
        }
    }

    // ---- Done ----

    [RelayCommand]
    private void Apply()
    {
        Result = Easing;
        Done?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        Done?.Invoke(this, EventArgs.Empty);
    }
}
