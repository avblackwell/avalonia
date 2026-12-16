using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;

namespace DesignStudio.Player;

/// <summary>Text and image sizes from Avalonia's text layout and image decoding.</summary>
public sealed class AvaloniaMetrics(ImageCache images) : ISceneMetrics
{
    public Vec2 MeasureText(string text, TextStyle style, double? wrapWidth)
    {
        var formatted = Painter.Format(text, style, Brushes.Black);
        if (wrapWidth is > 0)
            formatted.MaxTextWidth = wrapWidth.Value;
        return new Vec2(Math.Ceiling(formatted.WidthIncludingTrailingWhitespace), Math.Ceiling(formatted.Height));
    }

    public Vec2? ImageSize(string source) =>
        images.Get(source) is { } bitmap ? new Vec2(bitmap.Size.Width, bitmap.Size.Height) : null;
}

/// <summary>Loads the images a design names, relative to its file's folder, once each.</summary>
public sealed class ImageCache
{
    private readonly Dictionary<string, Bitmap?> _bitmaps = new();

    /// <summary>The folder relative image paths start from: the open file's folder.</summary>
    public string BaseDirectory { get; set; } = Environment.CurrentDirectory;

    public Bitmap? Get(string source)
    {
        if (string.IsNullOrWhiteSpace(source))
            return null;
        var path = Resolve(source);
        if (_bitmaps.TryGetValue(path, out var cached))
            return cached;
        Bitmap? bitmap = null;
        try
        {
            if (File.Exists(path))
                bitmap = new Bitmap(path);
        }
        catch (Exception)
        {
            // An unreadable image draws nothing, as in Qt; the Issues view reports it.
        }
        _bitmaps[path] = bitmap;
        return bitmap;
    }

    public void Clear() => _bitmaps.Clear();

    private string Resolve(string source)
    {
        if (source.StartsWith("file://", StringComparison.Ordinal))
            return new Uri(source).LocalPath;
        if (source.StartsWith("qrc:", StringComparison.Ordinal))
            source = source[4..].TrimStart('/');
        return Path.IsPathRooted(source) ? source : Path.GetFullPath(Path.Combine(BaseDirectory, source));
    }
}
