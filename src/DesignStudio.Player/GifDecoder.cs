namespace DesignStudio.Player;

/// <summary>One frame of an animated GIF, composed onto the whole canvas: RGBA bytes, row by row.</summary>
public sealed record GifFrame(byte[] Rgba, int Width, int Height, int DelayMs);

/// <summary>
/// Reads the frames of a GIF, so an AnimatedImage can play it: LZW image data, global and local color tables,
/// interlacing, transparency, and the disposal of each frame before the next. Avalonia decodes only a GIF's first
/// frame.
/// </summary>
public static class GifDecoder
{
    /// <summary>The frames, or null when <paramref name="bytes"/> is not a GIF this reads.</summary>
    public static List<GifFrame>? Decode(byte[] bytes)
    {
        try
        {
            return DecodeCore(bytes);
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or InvalidDataException)
        {
            return null;
        }
    }

    private static List<GifFrame>? DecodeCore(byte[] b)
    {
        if (b.Length < 13 || b[0] != 'G' || b[1] != 'I' || b[2] != 'F')
            return null;
        var width = b[6] | (b[7] << 8);
        var height = b[8] | (b[9] << 8);
        if (width <= 0 || height <= 0 || (long)width * height > 64_000_000)
            return null;
        var flags = b[10];
        var at = 13;
        byte[]? global = null;
        if ((flags & 0x80) != 0)
        {
            var size = 3 * (1 << ((flags & 7) + 1));
            global = b[at..(at + size)];
            at += size;
        }
        var canvas = new byte[width * height * 4];
        var frames = new List<GifFrame>();
        var (delay, disposal, transparent) = (0, 0, -1);
        while (at < b.Length)
        {
            switch (b[at++])
            {
                case 0x21:
                {
                    var label = b[at++];
                    if (label == 0xF9 && b[at] >= 4)
                    {
                        var packed = b[at + 1];
                        disposal = (packed >> 2) & 7;
                        delay = (b[at + 2] | (b[at + 3] << 8)) * 10;
                        transparent = (packed & 1) != 0 ? b[at + 4] : -1;
                    }
                    at = SkipBlocks(b, at);
                    break;
                }
                case 0x2C:
                {
                    var (left, top) = (b[at] | (b[at + 1] << 8), b[at + 2] | (b[at + 3] << 8));
                    var (w, h) = (b[at + 4] | (b[at + 5] << 8), b[at + 6] | (b[at + 7] << 8));
                    var local = b[at + 8];
                    at += 9;
                    var table = global;
                    if ((local & 0x80) != 0)
                    {
                        var size = 3 * (1 << ((local & 7) + 1));
                        table = b[at..(at + size)];
                        at += size;
                    }
                    var minCode = b[at++];
                    var data = new List<byte>();
                    while (b[at] != 0)
                    {
                        var n = b[at++];
                        data.AddRange(b.AsSpan(at, n).ToArray());
                        at += n;
                    }
                    at++;
                    var indices = Lzw(data.ToArray(), minCode, w * h);
                    var before = disposal == 3 ? (byte[])canvas.Clone() : null;
                    var interlaced = (local & 0x40) != 0;
                    var rows = interlaced ? InterlacedRows(h) : Enumerable.Range(0, h).ToArray();
                    for (var row = 0; row < h; row++)
                    {
                        var y = top + rows[row];
                        if (y < 0 || y >= height)
                            continue;
                        for (var x = 0; x < w; x++)
                        {
                            var px = left + x;
                            var i = row * w + x;
                            if (px < 0 || px >= width || i >= indices.Length || table is null)
                                continue;
                            var index = indices[i];
                            if (index == transparent || index * 3 + 2 >= table.Length)
                                continue;
                            var o = (y * width + px) * 4;
                            canvas[o] = table[index * 3];
                            canvas[o + 1] = table[index * 3 + 1];
                            canvas[o + 2] = table[index * 3 + 2];
                            canvas[o + 3] = 255;
                        }
                    }
                    frames.Add(new GifFrame((byte[])canvas.Clone(), width, height, delay <= 10 ? 100 : delay));
                    // What the next frame starts from.
                    if (disposal == 2)
                        for (var y = Math.Max(0, top); y < Math.Min(height, top + h); y++)
                            Array.Clear(canvas, (y * width + Math.Max(0, left)) * 4, (Math.Min(width, left + w) - Math.Max(0, left)) * 4);
                    else if (before is not null)
                        canvas = before;
                    (delay, disposal, transparent) = (0, 0, -1);
                    break;
                }
                case 0x3B:
                    return frames.Count > 0 ? frames : null;
                default:
                    return frames.Count > 0 ? frames : null;
            }
        }
        return frames.Count > 0 ? frames : null;
    }

    private static int SkipBlocks(byte[] b, int at)
    {
        while (b[at] != 0)
            at += b[at] + 1;
        return at + 1;
    }

    /// <summary>The order rows arrive in when interlaced: every 8th from 0, every 8th from 4, every 4th from 2,
    /// every 2nd from 1.</summary>
    private static int[] InterlacedRows(int height)
    {
        var rows = new List<int>();
        foreach (var (start, step) in new[] { (0, 8), (4, 8), (2, 4), (1, 2) })
            for (var y = start; y < height; y += step)
                rows.Add(y);
        return rows.ToArray();
    }

    /// <summary>GIF's variable-width LZW: the color indices of <paramref name="count"/> pixels.</summary>
    internal static byte[] Lzw(byte[] data, int minCodeSize, int count)
    {
        if (minCodeSize is < 2 or > 8)
            throw new InvalidDataException();
        var output = new byte[count];
        var written = 0;
        var clear = 1 << minCodeSize;
        var end = clear + 1;
        var prefix = new int[4096];
        var suffix = new byte[4096];
        var first = new byte[4096];
        var length = new int[4096];
        for (var i = 0; i < clear; i++)
        {
            suffix[i] = first[i] = (byte)i;
            length[i] = 1;
        }
        var codeSize = minCodeSize + 1;
        var next = end + 1;
        var previous = -1;
        int bits = 0, buffer = 0, pos = 0;
        var stack = new byte[4096];
        while (written < count)
        {
            while (bits < codeSize)
            {
                if (pos >= data.Length)
                    return output;
                buffer |= data[pos++] << bits;
                bits += 8;
            }
            var code = buffer & ((1 << codeSize) - 1);
            buffer >>= codeSize;
            bits -= codeSize;
            if (code == clear)
            {
                codeSize = minCodeSize + 1;
                next = end + 1;
                previous = -1;
                continue;
            }
            if (code == end)
                break;
            int emit;
            if (previous < 0)
            {
                if (code >= clear)
                    throw new InvalidDataException();
                emit = code;
            }
            else
            {
                emit = code;
                if (code >= next)
                {
                    if (code > next)
                        throw new InvalidDataException();
                    // The code being defined now: the previous string and its own first byte.
                    if (next < 4096)
                    {
                        prefix[next] = previous;
                        suffix[next] = first[previous];
                        first[next] = first[previous];
                        length[next] = length[previous] + 1;
                    }
                }
                else if (next < 4096)
                {
                    prefix[next] = previous;
                    suffix[next] = first[code];
                    first[next] = first[previous];
                    length[next] = length[previous] + 1;
                }
                if (next < 4096)
                {
                    next++;
                    if (next == 1 << codeSize && codeSize < 12)
                        codeSize++;
                }
            }
            // Write the string for `emit`, last byte first.
            var n = length[emit];
            var c = emit;
            for (var i = n - 1; i >= 0; i--)
            {
                stack[i] = suffix[c];
                c = prefix[c];
            }
            for (var i = 0; i < n && written < count; i++)
                output[written++] = stack[i];
            previous = emit;
        }
        return output;
    }
}
