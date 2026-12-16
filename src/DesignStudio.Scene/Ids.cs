using System.Security.Cryptography;
using System.Text;

namespace DesignStudio.Scene;

/// <summary>Builds name-based (version 5) UUIDs, so a file always loads with the same ids.</summary>
internal static class StableGuid
{
    // The namespace the Rust editor uses, so ids match across both implementations.
    private static readonly byte[] QmlNamespace = Convert.FromHexString("5c3e8f0a6b1d4f7e9a2cd40e71b893f5");

    public static Guid FromName(string name)
    {
        var input = new byte[QmlNamespace.Length + Encoding.UTF8.GetByteCount(name)];
        QmlNamespace.CopyTo(input, 0);
        Encoding.UTF8.GetBytes(name, 0, name.Length, input, QmlNamespace.Length);
        var hash = SHA1.HashData(input);
        hash[6] = (byte)((hash[6] & 0x0f) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3f) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }
}

/// <summary>Stable identity of an item. Survives moves, deletes (via undo) and saving.</summary>
public readonly record struct ItemId(Guid Value)
{
    public static ItemId New() => new(Guid.NewGuid());

    /// <summary>The id of the item whose QML id is <paramref name="name"/>.</summary>
    public static ItemId FromQmlId(string name) => new(StableGuid.FromName($"item:{name}"));

    public override string ToString() => $"Item({Value.ToString("N")[..8]})";
}

/// <summary>Stable identity of a state.</summary>
public readonly record struct StateId(Guid Value)
{
    public static StateId New() => new(Guid.NewGuid());

    /// <summary>The id of the state named <paramref name="name"/>.</summary>
    public static StateId FromQmlName(string name) => new(StableGuid.FromName($"state:{name}"));

    public override string ToString() => $"State({Value.ToString("N")[..8]})";
}
