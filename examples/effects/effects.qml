import QtQuick
import QtQuick.Effects

Rectangle {
    id: root
    width: 640
    height: 360
    color: "#f3f4f6"

    Rectangle {
        id: card
        x: 40
        y: 60
        width: 160
        height: 110
        visible: false
        radius: 12
        color: "#ffffff"

        Text {
            x: 16
            y: 16
            text: "Shadow"
            font.pixelSize: 20
            font.bold: true
        }
    }

    MultiEffect {
        id: cardEffect
        source: card
        anchors.fill: card
        shadowEnabled: true
        shadowBlur: 0.8
        shadowColor: "#60000000"
        shadowVerticalOffset: 6
    }

    Rectangle {
        id: badge
        x: 240
        y: 60
        width: 160
        height: 110
        visible: false
        radius: 55
        color: "#2d9cdb"

        Text {
            anchors.centerIn: parent
            text: "Blur"
            color: "white"
            font.pixelSize: 24
            font.bold: true
        }
    }

    MultiEffect {
        id: badgeEffect
        source: badge
        anchors.fill: badge
        blurEnabled: true
        blur: 0.4
    }

    Rectangle {
        id: tile
        x: 440
        y: 60
        width: 160
        height: 110
        visible: false
        radius: 8
        color: "#27ae60"

        Text {
            anchors.centerIn: parent
            text: "Colorize"
            color: "white"
            font.pixelSize: 22
        }
    }

    MultiEffect {
        id: tileEffect
        source: tile
        anchors.fill: tile
        colorization: 0.6
        colorizationColor: "#eb5757"
        brightness: 0.1
    }
}
