using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public sealed class LogicHelperTests
{
    private const string File = """
        import QtQuick
        import QtQuick.Studio.LogicHelper

        Rectangle {
            id: root
            width: 200
            height: 100

            Rectangle {
                id: card
                width: range.output
                height: 40
                visible: both.output
                opacity: clamp.outOfRange ? 0.5 : 1
            }

            Text {
                id: label
                text: format.text
            }

            AndOperator {
                id: both
                input01: true
                input02: neither.output
            }

            NotOperator {
                id: neither
                input: false
            }

            RangeMapper {
                id: range
                input: 5
                inputMaximum: 10
                outputMinimum: 20
                outputMaximum: 120
            }

            MinMaxMapper {
                id: clamp
                input: 140
                maximum: 100
            }

            StringMapper {
                id: format
                input: 3.14159
                decimals: 1
            }

            BidirectionalBinding {
                id: sync
                target01: card
                property01: "width"
                target02: label
                property02: "width"
            }
        }

        """;

    [Fact]
    public void OutputsFollowInputsAndTheFileSavesUnchanged()
    {
        var doc = QmlReader.Load(File);
        Assert.Equal(File, QmlWriter.Write(doc));
        Assert.DoesNotContain(Diagnostics.Check(doc), d => d.Severity == Severity.Error);
        var layout = new SceneLayout(doc, null, new ScriptRuntime());
        ItemId Id(string name) => doc.FindByName(name)!.Id;
        Assert.Equal(true, layout.Get(Id("neither"), "output"));
        Assert.Equal(true, layout.Get(Id("both"), "output"));
        Assert.True(layout.Bool(Id("card"), "visible"));
        // 5 of 0..10 is halfway through 20..120.
        Assert.Equal(70, layout.Geometry(Id("card")).Width);
        Assert.Equal(100.0, layout.Get(Id("clamp"), "output"));
        Assert.Equal(true, layout.Get(Id("clamp"), "aboveMaximum"));
        Assert.Equal(0.5, layout.Number(Id("card"), "opacity"));
        Assert.Equal("3.1", layout.Text(Id("label"), "text"));
        // Helpers are not drawn or laid out.
        Assert.False(layout.IsVisual(doc[Id("both")]));

        doc.Apply(new Op.SetProp(Id("neither"), null, "input", new PropValue.Bool(true)));
        layout = new SceneLayout(doc, null, new ScriptRuntime());
        Assert.False(layout.Bool(Id("card"), "visible"));
    }
}
