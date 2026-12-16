using System.Buffers.Binary;

namespace DesignStudio.Scene.Projects;

/// <summary>What kind of file an asset is, decided by its extension.</summary>
public enum AssetKind
{
    Image,
    Font,
    Sound,
    Video,
    Shader,
    Qml,
    Other,
}

/// <summary>One file in the project.</summary>
/// <param name="Relative">The path relative to the project folder with <c>/</c> separators, as QML refers to it.</param>
/// <param name="Size">Pixel size, for images whose header could be read.</param>
public sealed record Asset(string Path, string Relative, AssetKind Kind, (int Width, int Height)? Size)
{
    public string FileName => Relative[(Relative.LastIndexOf('/') + 1)..];

    /// <summary>The folder part of <see cref="Relative"/>, empty at the project's top level.</summary>
    public string Folder => Relative.LastIndexOf('/') is var slash and >= 0 ? Relative[..slash] : "";
}

/// <summary>The project's assets: the images, fonts and other files in the folder of the open QML file.</summary>
public static class Assets
{
    private const int MaxDepth = 8;
    private const int MaxFiles = 5000;

    public static AssetKind KindOf(string path) => System.IO.Path.GetExtension(path).TrimStart('.').ToLowerInvariant() switch
    {
        "png" or "jpg" or "jpeg" or "svg" or "gif" or "webp" or "bmp" or "ico" or "hdr" or "ktx" => AssetKind.Image,
        "ttf" or "otf" or "ttc" or "otc" or "woff" or "woff2" => AssetKind.Font,
        "wav" or "mp3" or "ogg" or "flac" or "m4a" => AssetKind.Sound,
        "mp4" or "mov" or "webm" or "avi" or "mkv" => AssetKind.Video,
        "frag" or "vert" or "glsl" or "qsb" => AssetKind.Shader,
        "qml" => AssetKind.Qml,
        _ => AssetKind.Other,
    };

    /// <summary>The folder new files of this kind are copied into.</summary>
    public static string Folder(this AssetKind kind) => kind switch
    {
        AssetKind.Image => "images",
        AssetKind.Font => "fonts",
        AssetKind.Sound => "sounds",
        AssetKind.Video => "videos",
        AssetKind.Shader => "shaders",
        _ => "assets",
    };

    public static string Label(this AssetKind kind) => kind switch
    {
        AssetKind.Qml => "Component",
        AssetKind.Other => "File",
        _ => kind.ToString(),
    };

    /// <summary>The item an asset of this kind creates when added to the scene, if any.</summary>
    public static string? ItemType(this AssetKind kind) => kind == AssetKind.Image ? "Image" : null;

    /// <summary>Folders that never hold assets: build output, version control and tool caches.</summary>
    private static bool Skipped(string name) =>
        name.StartsWith('.') || name is "bin" or "obj" or "node_modules" or "__pycache__" || name.StartsWith("build", StringComparison.Ordinal);

    /// <summary>Lists the assets under <paramref name="root"/>, sorted by folder and then name. The file being
    /// edited is left out, as are hidden and build folders.</summary>
    public static List<Asset> Scan(string root, string? exclude = null)
    {
        var assets = new List<Asset>();
        var skip = exclude is null ? null : System.IO.Path.GetFullPath(exclude);
        Walk(root, root, 0, skip, assets);
        return assets.OrderBy(a => a.Folder, StringComparer.Ordinal)
            .ThenBy(a => a.FileName.ToLowerInvariant(), StringComparer.Ordinal).ToList();
    }

    private static void Walk(string root, string dir, int depth, string? exclude, List<Asset> output)
    {
        if (depth > MaxDepth || output.Count >= MaxFiles)
            return;
        IEnumerable<string> dirs, files;
        try
        {
            dirs = Directory.GetDirectories(dir).Order(StringComparer.Ordinal).ToList();
            files = Directory.GetFiles(dir).Order(StringComparer.Ordinal).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;
        }
        foreach (var file in files)
        {
            if (System.IO.Path.GetFileName(file).StartsWith('.') || System.IO.Path.GetFullPath(file) == exclude)
                continue;
            output.Add(Read(root, file));
            if (output.Count >= MaxFiles)
                return;
        }
        foreach (var sub in dirs.Where(d => !Skipped(System.IO.Path.GetFileName(d))))
            Walk(root, sub, depth + 1, exclude, output);
    }

    /// <summary>Describes the file at <paramref name="path"/>, which lies under <paramref name="root"/>.</summary>
    public static Asset Read(string root, string path)
    {
        var relative = System.IO.Path.GetRelativePath(root, path).Replace('\\', '/');
        var kind = KindOf(path);
        return new Asset(path, relative, kind, kind == AssetKind.Image ? ImageSize(path) : null);
    }

    /// <summary>Whether <paramref name="asset"/> matches a filter typed in the Assets view: every word appears in
    /// its path or kind, ignoring case.</summary>
    public static bool Matches(Asset asset, string filter)
    {
        var haystack = $"{asset.Relative} {asset.Kind.Label()}".ToLowerInvariant();
        return filter.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => haystack.Contains(w.ToLowerInvariant(), StringComparison.Ordinal));
    }

    /// <summary>Copies files into the project folder: each into the folder for its kind (<c>images/</c>,
    /// <c>fonts/</c> and so on) unless it is already inside the project. A name that is taken gets a number.
    /// Returns the assets now in the project, in the order given.</summary>
    public static List<Asset> Import(string root, IEnumerable<string> files)
    {
        var fullRoot = System.IO.Path.GetFullPath(root).TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar;
        var imported = new List<Asset>();
        foreach (var file in files)
        {
            if (!File.Exists(file))
                continue;
            var full = System.IO.Path.GetFullPath(file);
            var target = full;
            if (!full.StartsWith(fullRoot, StringComparison.Ordinal))
            {
                var folder = System.IO.Path.Combine(root, KindOf(file).Folder());
                Directory.CreateDirectory(folder);
                target = FreeName(folder, file);
                File.Copy(file, target);
            }
            imported.Add(Read(root, target));
        }
        return imported;
    }

    /// <summary>A path in <paramref name="folder"/> for <paramref name="file"/>'s name that no file has yet:
    /// <c>logo.png</c>, else <c>logo-2.png</c> and so on.</summary>
    private static string FreeName(string folder, string file)
    {
        var stem = System.IO.Path.GetFileNameWithoutExtension(file);
        var ext = System.IO.Path.GetExtension(file);
        var candidate = System.IO.Path.Combine(folder, stem + ext);
        for (var n = 2; File.Exists(candidate); n++)
            candidate = System.IO.Path.Combine(folder, $"{stem}-{n}{ext}");
        return candidate;
    }

    /// <summary>The pixel size in a PNG, GIF, BMP or JPEG header, or null.</summary>
    public static (int Width, int Height)? ImageSize(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var head = new byte[Math.Min(64 * 1024, (int)Math.Min(stream.Length, int.MaxValue))];
            var read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            return ImageSize(head.AsSpan(0, read));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static (int, int)? ImageSize(ReadOnlySpan<byte> d)
    {
        if (d.Length >= 24 && d[..8].SequenceEqual((byte[])[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
            return (BinaryPrimitives.ReadInt32BigEndian(d[16..]), BinaryPrimitives.ReadInt32BigEndian(d[20..]));
        if (d.Length >= 10 && d[0] == 'G' && d[1] == 'I' && d[2] == 'F')
            return (BinaryPrimitives.ReadUInt16LittleEndian(d[6..]), BinaryPrimitives.ReadUInt16LittleEndian(d[8..]));
        if (d.Length >= 26 && d[0] == 'B' && d[1] == 'M')
            return (Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(d[18..])), Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(d[22..])));
        if (d.Length >= 4 && d[0] == 0xFF && d[1] == 0xD8)
        {
            var i = 2;
            while (i + 9 < d.Length)
            {
                if (d[i] != 0xFF)
                    return null;
                var marker = d[i + 1];
                var length = BinaryPrimitives.ReadUInt16BigEndian(d[(i + 2)..]);
                // Start-of-frame markers hold the size; DHT (C4), JPG (C8) and DAC (CC) do not.
                if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                    return (BinaryPrimitives.ReadUInt16BigEndian(d[(i + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(d[(i + 5)..]));
                i += 2 + length;
            }
        }
        return null;
    }
}
