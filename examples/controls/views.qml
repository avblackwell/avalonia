import QtQuick

Rectangle {
    id: root
    width: 640
    height: 360
    color: "#fafafa"

    ListModel {
        id: fruitModel
        ListElement { name: "Apple"; cost: 2.45; tint: "#e53935" }
        ListElement { name: "Orange"; cost: 3.25; tint: "#fb8c00" }
        ListElement { name: "Banana"; cost: 1.95; tint: "#fdd835" }
    }

    Component {
        id: fruitDelegate
        Rectangle {
            width: parent.width
            height: 48
            color: index % 2 ? "#ffffff" : "#eeeeee"
            Rectangle { x: 12; y: 12; width: 24; height: 24; radius: 12; color: tint }
            Text { x: 48; y: 14; text: name + " $" + cost.toFixed(2); font.pixelSize: 16 }
        }
    }

    ListView {
        id: listView
        x: 20
        y: 20
        width: 260
        height: 160
        model: fruitModel
        delegate: fruitDelegate
    }

    GridView {
        id: gridView
        x: 320
        y: 20
        width: 300
        height: 200
        cellWidth: 100
        cellHeight: 60
        model: 6
        delegate: Rectangle {
            width: 90
            height: 50
            radius: 6
            color: "#90caf9"
            Text { anchors.centerIn: parent; text: "Cell " + modelData }
        }
    }

    Row {
        id: dots
        x: 20
        y: 260
        spacing: 8
        Repeater {
            id: repeater
            model: ["#ef5350", "#ab47bc", "#42a5f5", "#66bb6a"]
            delegate: Rectangle { width: 40; height: 40; radius: 20; color: modelData }
        }
        Text { id: after; text: "after the repeater"; font.pixelSize: 16 }
    }
}
