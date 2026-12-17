import QtQuick
import QtQuick.Controls

Rectangle {
    id: root
    width: 760
    height: 560
    color: "#ffffff"

    Column {
        id: buttons
        x: 20
        y: 20
        spacing: 10
        Button { id: button; text: qsTr("Button") }
        Button { id: checkedButton; text: qsTr("Checked"); checkable: true; checked: true }
        RoundButton { id: roundButton; text: "+" }
        DelayButton { id: delayButton; text: qsTr("Delay") }
        ToolButton { id: toolButton; text: qsTr("Tool") }
        ComboBox { id: comboBox; model: ["Red", "Green", "Blue"]; currentIndex: 1 }
        SpinBox { id: spinBox; value: 42 }
    }

    Column {
        id: toggles
        x: 200
        y: 20
        spacing: 10
        CheckBox { id: checkBox; text: qsTr("Check Box"); checked: true }
        RadioButton { id: radioButton; text: qsTr("Radio Button"); checked: true }
        Switch { id: switchControl; text: qsTr("Switch"); checked: true }
        CheckDelegate { id: checkDelegate; width: 200; text: qsTr("Check Delegate"); checked: true }
        SwitchDelegate { id: switchDelegate; width: 200; text: qsTr("Switch Delegate") }
        TextField { id: textField; placeholderText: qsTr("Text Field") }
        TextArea { id: textArea; text: qsTr("Text Area") }
    }

    Column {
        id: ranges
        x: 440
        y: 20
        spacing: 12
        Slider { id: slider; value: 0.4 }
        RangeSlider { id: rangeSlider; first.value: 0.2; second.value: 0.7 }
        ProgressBar { id: progressBar; value: 0.6 }
        Row {
            id: dials
            spacing: 12
            Dial { id: dial; width: 100; height: 100; value: 0.65 }
            BusyIndicator { id: busy }
            Tumbler { id: tumbler; height: 100; model: 10; visibleItemCount: 3; currentIndex: 4 }
        }
        PageIndicator { id: pageIndicator; count: 4; currentIndex: 1 }
    }

    TabBar {
        id: tabBar
        x: 20
        y: 420
        width: 400
        currentIndex: 1
        TabButton { id: tab1; text: qsTr("Home") }
        TabButton { id: tab2; text: qsTr("Discover") }
        TabButton { id: tab3; text: qsTr("Settings") }
    }

    GroupBox {
        id: groupBox
        x: 440
        y: 380
        width: 300
        height: 160
        title: qsTr("Group Box")
        ToolBar {
            id: toolBar
            x: 10
            y: 40
            width: 280
            ToolButton { id: barButton; text: qsTr("Menu") }
        }
    }
}
