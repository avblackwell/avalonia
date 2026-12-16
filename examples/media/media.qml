import QtQuick

// The image, text and view types beyond the basics: an AnimatedImage playing a GIF, a
// BorderImage stretching a framed PNG without stretching its corners, TextInput and
// TextEdit, and a PathView laying its delegates along a curve. Press the arrows in Play
// mode to turn the PathView.
Rectangle {
    id: root
    width: 520
    height: 400
    color: "#f8fafc"

    AnimatedImage {
        id: spinner
        x: 24
        y: 24
        width: 64
        height: 64
        source: "spinner.gif"
    }

    BorderImage {
        id: card
        x: 112
        y: 24
        width: 380
        height: 120
        source: "frame.png"
        border.left: 14
        border.right: 14
        border.top: 14
        border.bottom: 14

        TextInput {
            id: name
            x: 20
            y: 20
            width: 340
            font.pixelSize: 18
            text: "Type a name"
        }

        TextInput {
            id: secret
            x: 20
            y: 50
            width: 340
            font.pixelSize: 18
            echoMode: TextInput.Password
            text: "hunter2"
        }

        TextEdit {
            id: notes
            x: 20
            y: 80
            width: 340
            color: "#475569"
            wrapMode: TextEdit.WordWrap
            text: "TextEdit holds longer text."
        }
    }

    PathView {
        id: carousel
        x: 60
        y: 170
        width: 400
        height: 200
        model: 6
        path: Path {
            startX: 200
            startY: 170
            PathQuad { x: 200; y: 30; controlX: 420; controlY: 100 }
            PathQuad { x: 200; y: 170; controlX: -20; controlY: 100 }
        }
        delegate: Rectangle {
            width: 48
            height: 48
            radius: 24
            color: PathView.isCurrentItem ? "#4f46e5" : "#c7d2fe"

            Text {
                anchors.centerIn: parent
                color: "white"
                font.bold: true
                text: index
            }
        }
    }

    Text {
        id: previous
        x: 24
        y: 360
        font.pixelSize: 24
        text: "◀"

        MouseArea {
            anchors.fill: parent
            onClicked: carousel.decrementCurrentIndex()
        }
    }

    Text {
        id: next
        x: 476
        y: 360
        font.pixelSize: 24
        text: "▶"

        MouseArea {
            anchors.fill: parent
            onClicked: carousel.incrementCurrentIndex()
        }
    }
}
