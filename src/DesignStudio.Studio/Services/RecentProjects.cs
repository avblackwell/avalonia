using System.Text.Json;
using DesignStudio.Scene;

namespace DesignStudio.Studio.Services;

/// <summary>The projects (or, outside a project, the files) opened lately, newest first, kept in the user's
/// settings folder for the Welcome page.</summary>
public sealed class RecentProjects(string? file)
{
    /// <summary>How many entries are kept.</summary>
    public const int Limit = 10;

    private readonly List<string> _entries = Read(file);

    public IReadOnlyList<string> Entries => _entries;

    /// <summary>Where the list is kept: <c>recent.json</c> in the app's settings folder, or null without one.</summary>
    public static string? DefaultPath()
    {
        var folder = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, "DesignStudio", "recent.json");
    }

    /// <summary>What to remember for an opened file: its project's <c>.qmlproject</c>, or the file itself.</summary>
    public static string EntryFor(string file)
    {
        var full = Path.GetFullPath(file);
        if (Components.ProjectRoot(Path.GetDirectoryName(full)!) is { } root
            && Directory.EnumerateFiles(root, "*.qmlproject").Order(StringComparer.Ordinal).FirstOrDefault() is { } project)
            return project;
        return full;
    }

    /// <summary>The name and folder shown for an entry.</summary>
    public static (string Name, string Folder) Describe(string entry) =>
        (entry.EndsWith(".qmlproject", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(entry) : Path.GetFileName(entry),
            Path.GetDirectoryName(entry) ?? "");

    /// <summary>Moves <paramref name="entry"/> to the top and saves.</summary>
    public void Record(string entry)
    {
        _entries.Remove(entry);
        _entries.Insert(0, entry);
        if (_entries.Count > Limit)
            _entries.RemoveRange(Limit, _entries.Count - Limit);
        Save();
    }

    public void Remove(string entry)
    {
        if (_entries.Remove(entry))
            Save();
    }

    private static List<string> Read(string? file)
    {
        try
        {
            return file is not null && File.Exists(file)
                ? JsonSerializer.Deserialize<List<string>>(File.ReadAllText(file))?.Take(Limit).ToList() ?? []
                : [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void Save()
    {
        if (file is null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(_entries));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The list is a convenience: losing it is not worth an error.
        }
    }
}
