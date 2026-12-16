import QtQuick
import QtQuick.Controls

Rectangle {
    id: root
    width: 520
    height: 360
    color: "#f4f5f7"

    ListView {
        id: list
        x: 20; y: 20; width: 220; height: 320
        clip: true
        spacing: 6
        model: 30
        delegate: Rectangle {
            width: 220; height: 40; radius: 6
            color: index % 2 ? "#dfe6f3" : "#c9d6ee"
            Text { x: 12; anchors.verticalCenter: parent.verticalCenter; text: "Row " + (index + 1) }
        }
    }

    Rectangle {
        id: knob
        x: 280; y: 20; width: 60; height: 60; radius: 30
        color: "#3b6fd8"
        Behavior on x { NumberAnimation { duration: 400; easing.type: Easing.OutBack } }
        Behavior on color { ColorAnimation { duration: 400 } }
        MouseArea {
            anchors.fill: parent
            onClicked: {
                knob.x = knob.x > 300 ? 280 : 440
                knob.color = knob.x > 300 ? "#d8503b" : "#3b6fd8"
            }
            onWheel: (wheel) => { knob.y = Math.max(20, Math.min(280, knob.y - wheel.angleDelta.y / 4)) }
        }
    }
}
