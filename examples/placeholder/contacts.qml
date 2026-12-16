import QtQuick

// A design whose data comes from its backend. Qt Design Studio's dummydata folder stands in:
// dummydata/people.qml is the ListModel the view shows, dummydata/profile.qml an object the
// header reads, and dummydata/context/contacts.qml the size of the window it will sit in.
Rectangle {
    id: root
    anchors.fill: parent
    color: "#f4f5f7"

    Rectangle {
        id: header
        width: parent.width
        height: 64
        color: profile.accent

        Text {
            id: title
            x: 20
            y: 18
            color: "white"
            font.pixelSize: 22
            text: profile.owner + " · " + people.count + " contacts"
        }
    }

    ListView {
        id: list
        y: 76
        x: 16
        width: parent.width - 32
        height: parent.height - 88
        spacing: 8
        model: people
        delegate: Rectangle {
            width: 328
            height: 56
            radius: 8
            color: "white"

            Text {
                x: 16
                y: 8
                font.pixelSize: 16
                text: name
            }

            Text {
                x: 16
                y: 30
                color: "#6b7280"
                font.pixelSize: 12
                text: role
            }
        }
    }
}
