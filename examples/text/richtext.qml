import QtQuick

Rectangle {
    id: root
    width: 480
    height: 240
    color: "#ffffff"

    Text {
        id: html
        x: 20
        y: 20
        text: "Hello <b>bold</b>, <i>italic</i>, <u>underlined</u> and <font color=\"#e53935\">red</font> text"
        font.pixelSize: 18
    }

    Text {
        id: styled
        x: 20
        y: 70
        textFormat: Text.StyledText
        text: "<s>Old price</s> <span style=\"color: #27ae60; font-weight: 700\">New price</span>"
        font.pixelSize: 18
    }

    Text {
        id: markdown
        x: 20
        y: 120
        textFormat: Text.MarkdownText
        text: "# Release notes\n\nNow with **Markdown**, *emphasis* and ~~strikes~~."
        font.pixelSize: 18
    }

    Text {
        id: plain
        x: 20
        y: 200
        textFormat: Text.PlainText
        text: "<b>Shown as typed</b>"
        font.pixelSize: 14
    }
}
