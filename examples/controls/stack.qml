import QtQuick
import QtQuick.Controls

Rectangle {
    id: root
    width: 360
    height: 480
    color: "#eef1f6"

    Component {
        id: inbox
        Rectangle {
            color: "#ffffff"
            Text { x: 20; y: 20; font.pixelSize: 22; text: "Inbox" }
            Button { x: 20; y: 70; text: "Open message"; onClicked: stack.push(message) }
        }
    }

    Component {
        id: message
        Rectangle {
            color: "#f7f3e8"
            Text { x: 20; y: 20; font.pixelSize: 22; text: "Message" }
            Button { x: 20; y: 70; text: "Back"; onClicked: stack.pop() }
        }
    }

    StackView {
        id: stack
        x: 0; y: 40; width: 360; height: 440
        initialItem: inbox
    }

    Text { x: 12; y: 10; text: "Depth: " + stack.depth }
}
