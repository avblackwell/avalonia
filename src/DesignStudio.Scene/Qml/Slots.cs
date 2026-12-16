namespace DesignStudio.Scene.Qml;

/// <summary>Where a member sat in the object it was read from, so saving can write the object
/// back in the same order, with its comments and blank lines.</summary>
internal abstract record Slot
{
    public sealed record Blank : Slot;
    public sealed record Comment(string Text) : Slot;
    public sealed record Id : Slot;
    public sealed record Prop(string Name) : Slot;
    /// <summary><c>font { pixelSize: 12; bold: true }</c>, written back as it was while none of its values changed.</summary>
    public sealed record Group(string Name, IReadOnlyList<string> Props, string Text) : Slot;
    public sealed record Custom(string Name) : Slot;
    public sealed record Preserved(string Text) : Slot;
    /// <summary>A child object: filled, in order, with the item's current children.</summary>
    public sealed record Child : Slot;
    public sealed record States : Slot;
    public sealed record DefaultState : Slot;
}
