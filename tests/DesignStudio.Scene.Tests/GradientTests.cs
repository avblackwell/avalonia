using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Tests;

public sealed class GradientTests
{
    private const string Screen = """
        import QtQuick

        Rectangle {
            id: root
            width: 400
            height: 300

            Rectangle {
                id: card
                width: 100
                height: 60
                gradient: Gradient {
                    orientation: Gradient.Horizontal
                    GradientStop { position: 0; color: "#ff0000" }
                    GradientStop { position: 1.0; color: "#0000ff" }
                }
            }

            Rectangle {
                id: plain
                color: "white"
            }
        }
        """;

    [Fact]
    public void ReadsAndWritesQtDesignStudiosGradients()
    {
        var doc = QmlReader.Load(Screen);
        var gradient = GradientSpec.Of(doc.FindByName("card")!)!;
        Assert.True(gradient.Horizontal);
        Assert.Equal([0, 1], gradient.Stops.Select(s => s.Position));
        Assert.Equal(Rgba.Parse("#0000ff"), gradient.Stops[1].Color);
        Assert.Equal(gradient, GradientSpec.Parse(gradient.ToQml()) is { } back ? back with { Stops = gradient.Stops } : null);
        Assert.Equal(gradient.Stops, GradientSpec.Parse(gradient.ToQml())!.Stops);
        Assert.Null(GradientSpec.Of(doc.FindByName("plain")!));
        Assert.Null(GradientSpec.Parse("gradient: someGradient"));

        // Halfway between red and blue.
        var middle = gradient.ColorAt(0.5);
        Assert.Equal(0.5f, middle.R, 3);
        Assert.Equal(0.5f, middle.B, 3);
        Assert.Equal(Rgba.Parse("#ff0000"), gradient.ColorAt(-1));
    }

    [Fact]
    public void SetOpAddsReplacesAndRemovesTheGradient()
    {
        var doc = QmlReader.Load(Screen);
        var plain = doc.FindByName("plain")!.Id;
        var card = doc.FindByName("card")!.Id;

        var sunrise = GradientSpec.Presets.Single(p => p.Name == "Sunrise").Gradient;
        doc.ApplyAll([GradientSpec.SetOp(doc[plain], sunrise)]);
        Assert.Equal(sunrise.Stops, GradientSpec.Of(doc[plain])!.Stops);

        var moved = GradientSpec.Of(doc[card])!;
        moved = moved.WithStop(1, moved.Stops[1] with { Position = 0.75 });
        moved = moved with { Stops = [.. moved.Stops, new(0.4, Rgba.Parse("#00ff00")!.Value)] };
        doc.ApplyAll([GradientSpec.SetOp(doc[card], moved)]);
        Assert.Equal([0, 0.4, 0.75], GradientSpec.Of(doc[card])!.Stops.Select(s => s.Position));

        doc.ApplyAll([GradientSpec.SetOp(doc[card], null)]);
        Assert.Null(GradientSpec.Of(doc[card]));
        var written = QmlWriter.Write(doc);
        Assert.Contains("GradientStop { position: 1; color: \"#ff7a59\" }", written);
        Assert.Single(written.Split("gradient:").Skip(1));
    }
}
