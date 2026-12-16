using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Tests;

public sealed class ListModelTests
{
    private const string Screen = """
        import QtQuick

        Rectangle {
            id: root
            width: 400
            height: 300

            ListModel {
                id: fruits
                ListElement { name: "Apple"; cost: 2.45 }
                ListElement { name: "Banana"; cost: 1.95 }
            }

            ListView {
                id: named
                model: fruits
                delegate: Text { text: name }
            }

            ListView {
                id: inline
                model: ListModel {
                    ListElement { title: "One" }
                }
            }

            Repeater {
                id: counted
                model: 3
            }

            ListView {
                id: array
                model: ["a", "b"]
            }
        }
        """;

    [Fact]
    public void FindsTheModelAViewShows()
    {
        var doc = QmlReader.Load(Screen);
        var named = ListModels.For(doc, doc.FindByName("named")!)!;
        Assert.Equal(doc.RootId, named.Owner);
        Assert.Equal("fruits", named.Name);
        Assert.Equal(["name", "cost"], ListModels.Roles(named.Elements));
        Assert.Equal(["id: fruits"], named.Kept);
        Assert.True(ListModels.For(doc, doc.FindByName("inline")!)!.Inline);
        Assert.Null(ListModels.For(doc, doc.FindByName("counted")!)!.Member);
        Assert.Null(ListModels.For(doc, doc.FindByName("array")!));
        Assert.Equal("fruits", ListModels.For(doc, doc.Get(doc.RootId)!)!.Name);
    }

    [Fact]
    public void AppliesEditsAndWritesListElements()
    {
        var doc = QmlReader.Load(Screen);
        var named = ListModels.For(doc, doc.FindByName("named")!)!;
        doc.ApplyAll(ListModels.Apply(doc, named, [
            new ListElement([("name", ListModels.ValueSource("Cherry")), ("cost", ListModels.ValueSource("4"))]),
            new ListElement([("name", ListModels.ValueSource("say \"hi\"")), ("cost", ListModels.ValueSource("true"))]),
        ]));
        var after = ListModels.For(doc, doc.FindByName("named")!)!;
        Assert.Equal("\"Cherry\"", after.Elements[0].Roles[0].Source);
        Assert.Equal("say \"hi\"", ListModels.ValueText(after.Elements[1].Roles[0].Source));
        Assert.Equal("true", after.Elements[1].Roles[1].Source);

        // A count makes way for an inline model.
        var counted = doc.FindByName("counted")!;
        doc.ApplyAll(ListModels.Apply(doc, ListModels.For(doc, counted)!, [new ListElement([("label", "\"x\"")])]));
        Assert.False(doc.FindByName("counted")!.Props.ContainsKey("model"));
        Assert.Single(ListModels.For(doc, doc.FindByName("counted")!)!.Elements);

        var written = QmlWriter.Write(doc);
        Assert.Contains("    ListElement {\n            name: \"Cherry\"", written.Replace("\r", ""));
        Assert.Contains("model: ListModel {", written);
        Assert.Equal(written, QmlWriter.Write(QmlReader.Load(written)));

        Assert.True(ListModels.ValidRole("cost"));
        Assert.False(ListModels.ValidRole("Cost"));
        Assert.False(ListModels.ValidRole("index"));
    }
}
