using System.Text.Json;
using System.Text.Json.Serialization;

namespace DesignStudio.Studio.Services;

public enum StudioTheme { Dark, Light }

/// <summary>
/// The editor's preferences, kept in <c>settings.json</c> next to the saved workspaces: the color theme, the
/// interface scale, the snapping gaps, whether a start without a file shows the Welcome page, and whether typed text is wrapped in
/// <c>qsTr()</c>. They apply at once and are saved on every change. Port of <c>settings.rs</c>.
/// </summary>
public sealed record StudioSettings
{
    public StudioTheme Theme { get; init; } = StudioTheme.Dark;
    /// <summary>Snapping gap from the parent's edges.</summary>
    public double SnapPadding { get; init; } = Scene.Snapping.DefaultGap;
    /// <summary>Snapping gap between siblings.</summary>
    public double SnapSpacing { get; init; } = Scene.Snapping.DefaultGap;
    public bool ShowWelcome { get; init; } = true;
    /// <summary>The interface's scale, 1 for 100%.</summary>
    public double UiScale { get; init; } = 1;

    /// <summary>The interface scales Preferences offers.</summary>
    public static IReadOnlyList<double> Scales { get; } = [0.9, 1.0, 1.1, 1.25, 1.5];
    /// <summary>Qt Design Studio's "Wrap text in qsTr()".</summary>
    public bool WrapQsTr { get; init; } = true;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    public static string? DefaultPath() =>
        Workspaces.DefaultPath() is { } workspaces ? Path.Combine(Path.GetDirectoryName(workspaces)!, "settings.json") : null;

    /// <summary>The saved settings, or the defaults when there are none or they do not read.</summary>
    public static StudioSettings Load(string? path)
    {
        try
        {
            if (path is not null && File.Exists(path) && JsonSerializer.Deserialize<StudioSettings>(File.ReadAllText(path), Options) is { } read)
                return read with
                {
                    SnapPadding = Math.Clamp(read.SnapPadding, 0, 100),
                    SnapSpacing = Math.Clamp(read.SnapSpacing, 0, 100),
                    UiScale = double.IsFinite(read.UiScale) ? Math.Clamp(read.UiScale, 0.75, 2) : 1,
                };
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
        }
        return new StudioSettings();
    }

    public void Save(string? path)
    {
        if (path is null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
