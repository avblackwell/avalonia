pragma Singleton
import QtQuick
import "simulation.js" as JS

QtObject {
    id: values
    property real speed: 0
    property string label: Math.round(speed) + " km/h"
    property color zone: speed > 150 ? "#ef4444" : speed > 90 ? "#f59e0b" : "#22c55e"
    property int laps: 0
    onSpeedChanged: if (speed === 0) laps++
    property Timer speedTimer: Timer {
        running: true
        repeat: true
        interval: 20
        onTriggered: JS.speedTimer()
    }
}
