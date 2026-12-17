import QtQuick
import Data

Rectangle {
    id: root
    width: 480
    height: 260
    color: "#0f172a"

    Text {
        id: title
        x: 32
        y: 28
        color: "#94a3b8"
        text: "Speed · lap " + (Values.laps + 1)
        font.pixelSize: 16
    }

    Text {
        id: readout
        x: 32
        y: 60
        color: "#f8fafc"
        text: Values.label
        font.pixelSize: 56
        font.bold: true
    }

    Rectangle {
        id: track
        x: 32
        y: 170
        width: 416
        height: 18
        radius: 9
        color: "#1e293b"

        Rectangle {
            id: bar
            width: track.width * Values.speed / 200
            height: track.height
            radius: 9
            color: Values.zone
        }
    }

    Text {
        id: hint
        x: 32
        y: 206
        color: "#64748b"
        text: "Press ▶ Data to run the simulated values"
        font.pixelSize: 13
    }
}
