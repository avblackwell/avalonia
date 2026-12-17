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

    private readonly Dictionary<string, List<(Bitmap Bitmap, int DelayMs)>?> _frames = new();

    /// <summary>An animated GIF's frames with their delays; a still image is one frame.</summary>
    public IReadOnlyList<(Bitmap Bitmap, int DelayMs)>? Frames(string source)
    {
        if (string.IsNullOrWhiteSpace(source))
            return null;
        var path = Resolve(source);
        if (_frames.TryGetValue(path, out var cached))
            return cached;
        List<(Bitmap, int)>? frames = null;
        try
        {
            if (path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) && File.Exists(path) && GifDecoder.Decode(File.ReadAllBytes(path)) is { } gif)
                frames = gif.Select(f => (ToBitmap(f), f.DelayMs)).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        if (frames is null && Get(source) is { } still)
            frames = [(still, 100)];
        _frames[path] = frames;
        return frames;
    }

    private static Bitmap ToBitmap(GifFrame frame)
    {
        var bitmap = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(frame.Width, frame.Height), new Avalonia.Vector(96, 96),
            Avalonia.Platform.PixelFormat.Rgba8888, Avalonia.Platform.AlphaFormat.Unpremul);
        using var buffer = bitmap.Lock();
        for (var y = 0; y < frame.Height; y++)
            System.Runtime.InteropServices.Marshal.Copy(frame.Rgba, y * frame.Width * 4, buffer.Address + y * buffer.RowBytes, frame.Width * 4);
        return bitmap;
    }

    public void Clear()
    {
        _bitmaps.Clear();
        _frames.Clear();
    }

    private string Resolve(string source)
    {
        if (source.StartsWith("file://", StringComparison.Ordinal))
            return new Uri(source).LocalPath;
        if (source.StartsWith("qrc:", StringComparison.Ordinal))
            source = source[4..].TrimStart('/');
        return Path.IsPathRooted(source) ? source : Path.GetFullPath(Path.Combine(BaseDirectory, source));
    }
}
