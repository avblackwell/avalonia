import QtQuick
import QtQuick.Controls
import QtQuick.Timeline 1.0

Rectangle {
    id: root
    width: 640
    height: 360
    color: "#101828"

    Rectangle {
        id: logo
        x: 40
        y: 130
        width: 100
        height: 100
        radius: 20
        color: "#2d9cdb"
    }

    Text {
        id: title
        x: 180
        y: 150
        color: "#ffffff"
        text: "Design Studio"
        font.pixelSize: 40
        font.bold: true
    }

    Text {
        id: subtitle
        x: 182
        y: 202
        color: "#98a2b3"
        text: "Built with Avalonia"
        font.pixelSize: 18
    }

    Button {
        id: replay
        x: 520
        y: 304
        text: "Replay"
        onClicked: introAnimation.restart()
    }

    Timeline {
        id: timeline
        animations: [
            TimelineAnimation {
                id: introAnimation
                running: true
                loops: 1
                duration: 1500
                to: 1000
                from: 0
            }
        ]
        startFrame: 0
        endFrame: 1000
        enabled: true

        KeyframeGroup {
            target: logo
            property: "x"
            Keyframe {
                value: -120
                frame: 0
            }
            Keyframe {
                easing.type: Easing.OutBack
                value: 40
                frame: 500
            }
        }

        KeyframeGroup {
            target: logo
            property: "rotation"
            Keyframe {
                value: -90
                frame: 0
            }
            Keyframe {
                easing.type: Easing.OutCubic
                value: 0
                frame: 500
            }
        }

        KeyframeGroup {
            target: title
            property: "opacity"
            Keyframe {
                value: 0
                frame: 300
            }
            Keyframe {
                value: 1
                frame: 700
            }
        }

        KeyframeGroup {
            target: subtitle
            property: "opacity"
            Keyframe {
                value: 0
                frame: 600
            }
            Keyframe {
                value: 1
                frame: 1000
            }
        }

        KeyframeGroup {
            target: logo
            property: "color"
            Keyframe {
                value: "#2d9cdb"
                frame: 500
            }
            Keyframe {
                easing.type: Easing.InOutQuad
                value: "#41cd52"
                frame: 1000
            }
        }
    }
}
