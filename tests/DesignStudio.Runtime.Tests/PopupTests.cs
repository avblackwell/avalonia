using DesignStudio.Runtime;
using DesignStudio.Scene;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public class PopupTests
{
    private const string Design = """
        import QtQuick
        import QtQuick.Controls

        Rectangle {
            id: root
            width: 400; height: 300
            property string result: ""
            property string picked: ""

            Button {
                id: openButton
                width: 100; height: 40
                text: "Open"
                onClicked: dialog.open()
            }

            MouseArea {
                id: area
                y: 250; width: 400; height: 50
                onClicked: menu.popup()
            }

            Dialog {
                id: dialog
                x: 100; y: 50; width: 240; height: 160
                title: "Hello"
                modal: true
                standardButtons: Dialog.Ok | Dialog.Cancel
                onAccepted: root.result = "accepted"
                onRejected: root.result = "rejected"
                Button { id: inside; width: 80; height: 30; text: "Inside" }
            }

            Menu {
                id: menu
                MenuItem { id: copy; text: "Copy"; onTriggered: root.picked = "copy" }
                MenuSeparator { }
                MenuItem { text: "Paste" }
            }

            Popup {
                id: plain
                x: 10; y: 10; width: 50; height: 50
            }
        }
        """;

    [Fact]
    public void PopupsStayCodeInTheEditorAndBecomeHiddenItemsWhenRunning()
    {
        var doc = QmlReader.Load(Design);
        Assert.Null(doc.FindByName("dialog"));
        Assert.Contains(doc.Root.Preserved, p => p.StartsWith("Dialog", StringComparison.Ordinal));
        Assert.DoesNotContain(Diagnostics.Check(doc), d => d.Severity == Severity.Error);

        var session = new PlaySession(doc);
        var dialog = session.Document.FindByName("dialog")!;
        Assert.Equal(doc.RootId, dialog.Parent);
        Assert.Equal(dialog.Id, session.Document.FindByName("inside")!.Parent);
        Assert.False(session.Layout.Bool(dialog.Id, "visible", true));
        Assert.Empty(session.OpenPopups());
        // The design itself is untouched.
        Assert.Null(doc.FindByName("dialog"));
    }

    [Fact]
    public void ADialogOpensAndItsButtonsAcceptOrReject()
    {
        var session = new PlaySession(QmlReader.Load(Design));
        var doc = session.Document;
        var dialog = doc.FindByName("dialog")!.Id;
        session.Click(10, 10);
        Assert.Equal([dialog], session.OpenPopups());
        Assert.True(session.Layout.Bool(dialog, "opened"));

        // Its content sits below the title.
        var inside = session.Layout.SceneRect(doc.FindByName("inside")!.Id);
        Assert.Equal(100 + Popups.Padding, inside.X);
        Assert.Equal(50 + Popups.HeaderHeight, inside.Y);

        var buttons = Popups.ButtonRects(session.Layout, dialog, 240, 160);
        Assert.Equal(["Ok", "Cancel"], buttons.Select(b => b.Button));
        var ok = buttons[0].Rect;
        session.Click(100 + ok.X + 5, 50 + ok.Y + 5);
        Assert.Equal("accepted", session.Layout.Text(doc.RootId, "result"));
        Assert.Empty(session.OpenPopups());

        session.Click(10, 10);
        var cancel = buttons[1].Rect;
        session.Click(100 + cancel.X + 5, 50 + cancel.Y + 5);
        Assert.Equal("rejected", session.Layout.Text(doc.RootId, "result"));
    }

    [Fact]
    public void EscapeAndPressesOutsideClosePopups()
    {
        var session = new PlaySession(QmlReader.Load(Design));
        var doc = session.Document;
        var dialog = doc.FindByName("dialog")!.Id;
        session.Click(10, 10);
        Assert.True(session.KeyDown(PlaySession.QtKeys.Escape, null));
        Assert.Empty(session.OpenPopups());

        // A modal dialog keeps a press outside it from what is below, and closes.
        session.Click(10, 10);
        Assert.True(session.Click(10, 10));
        Assert.Empty(session.OpenPopups());
        Assert.Equal("", session.Layout.Text(doc.RootId, "result"));

        session.Execute(doc.RootId, "plain.open()");
        Assert.Equal([doc.FindByName("plain")!.Id], session.OpenPopups());
        // Not modal: the press closes it and still reaches the button below.
        session.Click(80, 20);
        Assert.Equal([dialog], session.OpenPopups());
    }

    [Fact]
    public void AMenuPopsUpWhereClickedAndItsItemsTrigger()
    {
        var session = new PlaySession(QmlReader.Load(Design));
        var doc = session.Document;
        var menu = doc.FindByName("menu")!.Id;
        session.Click(30, 270);
        Assert.Equal([menu], session.OpenPopups());
        var r = session.Layout.SceneRect(menu);
        Assert.Equal((30.0, 270.0, 200.0), (r.X, r.Y, r.Width));
        var copy = session.Layout.SceneRect(doc.FindByName("copy")!.Id);
        Assert.Equal(200, copy.Width);
        Assert.True(r.Height > 80);
        session.Click(copy.X + 10, copy.Y + 10);
        Assert.Equal("copy", session.Layout.Text(doc.RootId, "picked"));
        Assert.Empty(session.OpenPopups());
    }
}
