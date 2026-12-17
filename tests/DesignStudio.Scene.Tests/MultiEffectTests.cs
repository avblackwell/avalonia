using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Tests;

public sealed class MultiEffectTests
{
    private static void RoundTrips(string text)
    {
        var doc = QmlReader.Load(text);
        Assert.DoesNotContain(Diagnostics.Check(doc), d => d.Message.Contains("MultiEffect"));
        Assert.Equal(text, QmlWriter.Write(doc));
    }

    [Fact]
    public void FilesWithMultiEffectsSaveUnchanged()
    {
        RoundTrips("""
            import QtQuick
            import QtQuick.Effects

            Rectangle {
                id: root
                width: 400
                height: 300

                Rectangle {
                    id: card
                    x: 20
                    y: 20
                    width: 100
                    height: 60
                    visible: false
                    color: "#2d9cdb"
                }

                MultiEffect {
                    id: cardEffect1
                    source: card
                    anchors.fill: card
                    shadowEnabled: true
                    shadowBlur: 0.5
                    shadowColor: "#000000"
                    blurEnabled: true
                    blur: 0.6
                    maskEnabled: true
                    maskSource: card
                    colorization: 1
                    colorizationColor: "#2d9cdb"
                }
            }

            """);
        // What the Effect Composer used to save.
        RoundTrips("// Made with the Effect Composer.\nimport QtQuick\nimport QtQuick.Effects\n\nMultiEffect {\n    blurEnabled: true\n    blur: 1\n    Behavior on blur { NumberAnimation {} }\n}\n");
    }

    [Fact]
    public void MultiEffectIsAKnownType()
    {
        var type = TypeRegistry.Builtin.Get("MultiEffect")!;
        Assert.Equal("QtQuick.Effects", type.Module);
        Assert.Contains(type.Props, p => p.Name == "shadowEnabled" && p.Group == "Shadow");
    }
}
