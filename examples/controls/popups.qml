import QtQuick
import QtQuick.Controls

Rectangle {
    id: root
    width: 640
    height: 360
    color: "#f4f5f7"
    property string status: "Nothing chosen yet"

    Button {
        id: saveButton
        x: 24
        y: 24
        text: "Save..."
        ToolTip.visible: hovered
        ToolTip.text: "Save the design"
        onClicked: confirm.open()
    }

    Button {
        id: moreButton
        x: 140
        y: 24
        text: "More"
        onClicked: menu.popup(moreButton.x, moreButton.y + moreButton.height)
    }

    Button {
        id: drawerButton
        x: 256
        y: 24
        text: "Drawer"
        onClicked: drawer.open()
    }

    Text {
        id: statusText
        x: 24
        y: 320
        text: root.status
        font.pixelSize: 14
    }

    Dialog {
        id: confirm
        x: (root.width - width) / 2
        y: 90
        width: 320
        modal: true
        title: "Save changes?"
        standardButtons: Dialog.Save | Dialog.Cancel
        onAccepted: root.status = "Saved"
        onRejected: root.status = "Not saved"

        Text {
            text: "Your design has unsaved changes."
            font.pixelSize: 14
        }
    }

    Menu {
        id: menu
        MenuItem {
            text: "Duplicate"
            onTriggered: root.status = "Duplicated"
        }
        MenuItem {
            text: "Rename"
            onTriggered: root.status = "Renamed"
        }
        MenuSeparator {
        }
        MenuItem {
            text: "Delete"
            onTriggered: root.status = "Deleted"
        }
    }

    Drawer {
        id: drawer
        width: 200

        Column {
            spacing: 8

            Text {
                text: "Layers"
                font.pixelSize: 16
                font.bold: true
            }

            Text {
                text: "Background"
            }

            Text {
                text: "Buttons"
            }
        }
    }
}
