import QtQuick
import QtQuick.Controls

Rectangle {
    id: root
    width: 520
    height: 300
    color: "#101826"

    Rectangle {
        id: spinner
        x: 40; y: 40; width: 80; height: 80; radius: 12
        color: "#4f8cff"
        RotationAnimation on rotation { from: 0; to: 360; duration: 2000; loops: Animation.Infinite }
    }

    Rectangle {
        id: ball
        x: 180; y: 40; width: 40; height: 40; radius: 20
        color: "#ffb020"
        SequentialAnimation on y {
            loops: Animation.Infinite
            NumberAnimation { to: 200; duration: 600; easing.type: Easing.OutBounce }
            PauseAnimation { duration: 200 }
            NumberAnimation { to: 40; duration: 500; easing.type: Easing.InOutQuad }
        }
    }

    Rectangle {
        id: card
        x: 280; y: 40; width: 200; height: 120; radius: 10
        color: "#22324d"
        Text { anchors.centerIn: parent; color: "white"; text: "Click to pulse" }
        SequentialAnimation {
            id: pulse
            ParallelAnimation {
                NumberAnimation { target: card; property: "scale"; to: 1.1; duration: 150 }
                ColorAnimation { target: card; property: "color"; to: "#3b5c94"; duration: 150 }
            }
            ParallelAnimation {
                NumberAnimation { target: card; property: "scale"; to: 1; duration: 250; easing.type: Easing.OutBack }
                ColorAnimation { target: card; property: "color"; to: "#22324d"; duration: 250 }
            }
            ScriptAction { script: console.log("pulsed") }
        }
        MouseArea { anchors.fill: parent; onClicked: pulse.restart() }
    }
}
