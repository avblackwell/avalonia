using DesignStudio.Scene;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Tests;

public class QmlTests
{
    private const string Card = """
        import QtQuick

        // A card.
        Rectangle {
            id: root
            width: 320; height: 200
            color: "white"
            property string userName: "Ada"
            font { pixelSize: 12 }
            state: "wide"

            states: [
                State {
                    name: "wide"
                    PropertyChanges { target: label; text: "Wide" }
                }
            ]

            function greet() {
                console.log("hi " + userName)
            }

            Text {
                id: label
                text: qsTr("Hello %1").arg(root.userName)
                horizontalAlignment: Text.AlignHCenter
                anchors.centerIn: parent
            }
            Rectangle {
                width: parent.width / 2
                MouseArea { anchors.fill: parent; onClicked: root.greet() }
            }
            Timer { interval: 100 }
        }
        """;

    [Fact]
    public void ReadsItemsPropertiesAndStates()
    {
        var doc = QmlReader.Load(Card);
        Assert.Equal("import QtQuick\n\n// A card.\n", doc.Header);
        var root = doc.Root;
        Assert.Equal(new PropValue.Number(320), root.Props["width"]);
        Assert.Equal(new PropValue.Color(Rgba.Rgb(0xffffff)), root.Props["color"]);
        Assert.Equal(new PropValue.Number(12), root.Props["font.pixelSize"]);
        Assert.Equal(new CustomProperty("string", "userName", "\"Ada\""), root.Custom.Single());

        var label = doc.FindByName("label")!;
        Assert.Equal(new PropValue.Binding("qsTr(\"Hello %1\").arg(root.userName)"), label.Props["text"]);
        Assert.Equal(new PropValue.Enum("AlignHCenter"), label.Props["horizontalAlignment"]);
        Assert.Equal(new PropValue.Binding("parent"), label.Props["anchors.centerIn"]);

        var wide = doc.States.Single();
        Assert.Equal(wide.Id, doc.DefaultState);
        Assert.Equal(new PropValue.String("Wide"), doc.Value(label.Id, "text", wide.Id));

        // The unnamed rectangle gets a made-up name; the Timer and function are kept as text.
        var inner = doc.FindByName("rectangle")!;
        Assert.True(inner.ImplicitName);
        Assert.Single(inner.Children);
        Assert.Contains(root.Preserved, p => p.StartsWith("function greet()"));
        Assert.Contains(root.Preserved, p => p.StartsWith("Timer {"));
    }

    [Fact]
    public void WritingAndReadingAgainGivesTheSameDocument()
    {
        var doc = QmlReader.Load(Card);
        var text = QmlWriter.Write(doc);
        var again = QmlReader.Load(text);
        Assert.Equal(text, QmlWriter.Write(again));
        Assert.Contains("color: \"white\"", text);
        Assert.Contains("horizontalAlignment: Text.AlignHCenter", text);
        Assert.DoesNotContain("id: rectangle", text);
        Assert.Contains("        console.log(\"hi \" + userName)\n", text);
    }

    [Fact]
    public void ChangedValuesAreWrittenInQmlForm()
    {
        var doc = QmlReader.Load(Card);
        var label = doc.FindByName("label")!;
        doc.Apply(new Op.SetProp(doc.RootId, null, "color", new PropValue.Color(Rgba.Rgb(0x41cd52))));
        doc.Apply(new Op.SetProp(label.Id, null, "horizontalAlignment", new PropValue.Enum("AlignRight")));
        doc.Apply(new Op.SetProp(label.Id, null, "text", new PropValue.String("Say \"hi\"")));
        var text = QmlWriter.Write(doc);
        Assert.Contains("color: \"#41cd52\"", text);
        Assert.Contains("horizontalAlignment: Text.AlignRight", text);
        Assert.Contains("text: \"Say \\\"hi\\\"\"", text);
    }

    [Fact]
    public void SyntaxErrorsNameTheirLine()
    {
        var error = Assert.Throws<QmlSyntaxException>(() => QmlReader.Load("import QtQuick\nRectangle {\n  width: (1\n}\n")).Error;
        Assert.Equal(4, error.Line);
        Assert.Contains("expected `)`", error.Message);
        Assert.Throws<QmlLoadException>(() => QmlReader.Load("Foo {}"));
    }

    [Fact]
    public void TheDashboardExampleRoundTrips()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "examples", "dashboard", "dashboard.qml"));
        var doc = QmlReader.Load(text);
        Assert.NotNull(doc.FindByName("header"));
        var written = QmlWriter.Write(doc);
        Assert.Equal(written, QmlWriter.Write(QmlReader.Load(written)));
    }
}
