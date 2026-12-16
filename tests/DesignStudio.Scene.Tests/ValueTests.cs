using DesignStudio.Scene;

namespace DesignStudio.Scene.Tests;

public class ValueTests
{
    [Fact]
    public void ColorHexRoundTrips()
    {
        Assert.Equal("#41cd52", Rgba.Parse("#41cd52")!.Value.ToHex());
        Assert.Equal("#8041cd52", Rgba.Parse("#8041cd52")!.Value.ToHex());
        Assert.Equal("#ffffff", Rgba.Parse("white")!.Value.ToHex());
        Assert.Equal("#ffaa00", Rgba.Parse("#fa0")!.Value.ToHex());
        Assert.Null(Rgba.Parse("41cd52"));
        Assert.Null(Rgba.Parse("#41cd5"));
    }

    [Fact]
    public void ParseReadsDisplay()
    {
        (PropKind, PropValue)[] cases =
        [
            (PropKind.Number, new PropValue.Number(12.5)),
            (PropKind.Number, new PropValue.Number(-3)),
            (PropKind.Int, new PropValue.Int(14)),
            (PropKind.Bool, new PropValue.Bool(true)),
            (PropKind.Color, new PropValue.Color(Rgba.Rgb(0x2d9cdb))),
            (PropKind.Enum("A", "B"), new PropValue.Enum("B")),
        ];
        foreach (var (kind, value) in cases)
        {
            Assert.Equal(value, kind.Parse(value.Display()));
            Assert.True(kind.Accepts(value));
        }
        Assert.Null(PropKind.Number.Parse("abc"));
        Assert.Null(PropKind.Number.Parse("Infinity"));
        Assert.Null(PropKind.Enum("A").Parse("C"));
    }

    [Fact]
    public void IdsFromNamesAreStable()
    {
        Assert.Equal(ItemId.FromQmlId("card"), ItemId.FromQmlId("card"));
        Assert.NotEqual(ItemId.FromQmlId("card"), ItemId.FromQmlId("cart"));
        Assert.Equal(5, ItemId.FromQmlId("card").Value.ToString()[14] - '0');
    }
}
