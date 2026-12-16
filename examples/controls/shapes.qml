import QtQuick
import QtQuick.Studio.Components

Rectangle {
    id: root
    width: 700
    height: 380
    color: "#ffffff"

    RectangleItem {
        id: rectangleItem
        x: 20
        y: 20
        width: 200
        height: 150
        fillColor: "#ffe082"
        strokeColor: "#ff6f00"
        topLeftRadius: 40
        bottomRightBevel: true
        bottomRightRadius: 30
    }

    BorderItem {
        id: borderItem
        x: 250
        y: 20
        width: 200
        height: 150
        strokeColor: "#1565c0"
        strokeStyle: ShapePath.DashLine
        drawRight: false
    }

    EllipseItem {
        id: ellipseItem
        x: 480
        y: 20
        width: 200
        height: 150
        fillColor: "#c8e6c9"
        strokeColor: "#2e7d32"
    }

    TriangleItem {
        id: triangleItem
        x: 20
        y: 200
        width: 150
        height: 120
        fillColor: "#f8bbd0"
        strokeColor: "#ad1457"
        joinStyle: ShapePath.RoundJoin
    }

    PieItem {
        id: pieItem
        x: 200
        y: 190
        width: 150
        height: 150
        fillColor: "#b3e5fc"
        strokeColor: "#0277bd"
        begin: 30
        end: 300
    }

    ArcItem {
        id: arcItem
        x: 380
        y: 190
        width: 150
        height: 150
        strokeColor: "#6a1b9a"
        strokeWidth: 8
        begin: -120
        end: 120
        round: true
    }

    ArcItem {
        id: outlineArc
        x: 540
        y: 190
        width: 150
        height: 150
        fillColor: "#e1bee7"
        strokeColor: "#6a1b9a"
        strokeWidth: 2
        arcWidth: 24
        outlineArc: true
        round: true
        end: 270
    }
}
