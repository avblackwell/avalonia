using DesignStudio.Scene;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Tests;

public class TransitionEditTests
{
    private const string File = """
        import QtQuick

        Rectangle {
            id: root
            width: 400
            height: 300

            Rectangle {
                id: box
                width: 100
                height: 100
            }
            states: [
                State {
                    name: "moved"
                    PropertyChanges {
                        target: box
                        x: 200
                    }
                }
            ]
            transitions: [
                Transition {
                    id: toMoved
                    from: "*"
                    to: "moved"
                    ParallelAnimation {
                        SequentialAnimation {
                            PauseAnimation {
                                duration: 50
                            }

                            PropertyAnimation {
                                target: box
                                property: "x"
                                duration: 150
                            }
                        }
                    }
                },
                Transition {
                    from: "moved"
                    to: "*"
                    ScriptAction { script: console.log("back") }
                }
            ]
        }

        """;

    [Fact]
    public void TransitionsReadWithTheirTextAndWhetherTheyCanBeEdited()
    {
        var doc = QmlReader.Load(File);
        var (member, specs) = TransitionSpec.ReadKept(doc.Root);
        Assert.NotNull(member);
        Assert.Equal(2, specs.Count);
        Assert.True(specs[0].Lossless);
        Assert.Equal("toMoved", specs[0].Name);
        Assert.False(specs[1].Lossless);
        var a = Assert.Single(specs[0].Animations);
        Assert.Equal((50.0, 150.0, "PropertyAnimation"), (a.Delay, a.Duration, a.Kind));
        // Unchanged, the list writes back as read.
        Assert.Equal(member, TransitionSpec.WriteMember(specs, specs));
    }

    [Fact]
    public void AnEditedTransitionIsWrittenAsQtDesignStudioWritesIt()
    {
        var doc = QmlReader.Load(File);
        var (member, specs) = TransitionSpec.ReadKept(doc.Root);
        var edited = specs.ToList();
        edited[0] = edited[0] with
        {
            Reversible = true,
            Animations = [edited[0].Animations[0] with { Delay = 0, Duration = 400, Easing = "OutBack" }],
        };
        var text = TransitionSpec.WriteMember(edited, specs)!;
        Assert.Contains("ScriptAction { script: console.log(\"back\") }", text);
        Assert.Contains("easing.type: Easing.OutBack", text);
        Assert.Contains("reversible: true", text);
        var changed = doc.Root.Preserved.Select(p => p == member ? text : p).ToList();
        doc.Apply(new Op.SetPreserved(doc.RootId, changed));
        var reread = TransitionSpec.ReadKept(doc.Root).Specs;
        Assert.True(reread[0].Same(edited[0] with { Text = null }));
        Assert.Equal(TransitionSpec.Write(reread[0]), reread[0].Text);
        // The edited file loads again with the same transitions.
        var again = QmlReader.Load(QmlWriter.Write(doc));
        Assert.True(TransitionSpec.Read(again.Root)[0].Same(reread[0]));
    }
}
