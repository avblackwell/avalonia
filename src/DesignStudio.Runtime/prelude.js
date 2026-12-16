// QML's helpers that bindings commonly use. Colors are passed as "#aarrggbb" strings.
"use strict";
// The previewed language's translations, by source text or id; the editor sets them.
var __translations = {};
var __translate = function (key) {
    var t = Object.prototype.hasOwnProperty.call(__translations, key) ? __translations[key] : undefined;
    return t === undefined ? String(key) : t;
};
var qsTr = function (text) { return __translate(text); };
var qsTrId = function (id) { return __translate(id); };
var qsTranslate = function (context, text) { return __translate(text); };
var QT_TR_NOOP = function (text) { return text; };

Object.defineProperty(String.prototype, "arg", {
    value: function () {
        var text = String(this);
        // Qt replaces the lowest-numbered marker with each argument in turn.
        for (var i = 0; i < arguments.length; i++) {
            var markers = text.match(/%(\d+)/g);
            if (!markers) break;
            var lowest = Math.min.apply(null, markers.map(function (m) { return +m.slice(1); }));
            text = text.split("%" + lowest).join(String(arguments[i]));
        }
        return text;
    },
    writable: true,
    configurable: true
});

var Qt = (function () {
    function clamp(v) { return Math.max(0, Math.min(1, v)); }
    function hex2(v) { var s = Math.round(clamp(v) * 255).toString(16); return s.length < 2 ? "0" + s : s; }
    function rgba(r, g, b, a) { return "#" + hex2(a === undefined ? 1 : a) + hex2(r) + hex2(g) + hex2(b); }
    function parse(color) {
        var c = __parseColor(String(color));
        if (!c) throw new Error("not a color: " + color);
        return c; // [r, g, b, a]
    }
    function toHsv(c) {
        var r = c[0], g = c[1], b = c[2], max = Math.max(r, g, b), min = Math.min(r, g, b), d = max - min, h = 0;
        if (d > 0) {
            if (max === r) h = ((g - b) / d) % 6; else if (max === g) h = (b - r) / d + 2; else h = (r - g) / d + 4;
            h /= 6; if (h < 0) h += 1;
        }
        return [h, max === 0 ? 0 : d / max, max];
    }
    function fromHsv(h, s, v, a) {
        var i = Math.floor(h * 6), f = h * 6 - i, p = v * (1 - s), q = v * (1 - f * s), t = v * (1 - (1 - f) * s);
        var rgb = [[v, t, p], [q, v, p], [p, v, t], [p, q, v], [t, p, v], [v, p, q]][((i % 6) + 6) % 6];
        return rgba(rgb[0], rgb[1], rgb[2], a);
    }
    return {
        rgba: rgba,
        rgb: function (r, g, b) { return rgba(r, g, b, 1); },
        hsva: function (h, s, v, a) { return fromHsv(h, s, v, a); },
        lighter: function (color, factor) {
            var c = parse(color), hsv = toHsv(c);
            factor = factor === undefined ? 1.5 : factor;
            var v = hsv[2] * factor, s = hsv[1];
            if (v > 1) { s = Math.max(0, s - (v - 1)); v = 1; }
            return fromHsv(hsv[0], s, v, c[3]);
        },
        darker: function (color, factor) {
            var c = parse(color), hsv = toHsv(c);
            factor = factor === undefined ? 2 : factor;
            return fromHsv(hsv[0], hsv[1], hsv[2] / factor, c[3]);
        },
        alpha: function (color, a) { var c = parse(color); return rgba(c[0], c[1], c[2], a); },
        tint: function (base, tint) {
            var b = parse(base), t = parse(tint), a = t[3];
            return rgba(b[0] * (1 - a) + t[0] * a, b[1] * (1 - a) + t[1] * a, b[2] * (1 - a) + t[2] * a, b[3]);
        },
        point: function (x, y) { return { x: x, y: y }; },
        size: function (w, h) { return { width: w, height: h }; },
        rect: function (x, y, w, h) { return { x: x, y: y, width: w, height: h }; },
        platform: { os: "linux" },
        // Enums designs read as values.
        AlignLeft: 1, AlignRight: 2, AlignHCenter: 4, AlignTop: 32, AlignBottom: 64, AlignVCenter: 128, AlignCenter: 132,
        Horizontal: 1, Vertical: 2,
        Key_Escape: 0x01000000, Key_Tab: 0x01000001, Key_Backspace: 0x01000003, Key_Return: 0x01000004,
        Key_Enter: 0x01000005, Key_Delete: 0x01000007, Key_Home: 0x01000010, Key_End: 0x01000011,
        Key_Left: 0x01000012, Key_Up: 0x01000013, Key_Right: 0x01000014, Key_Down: 0x01000015,
        Key_Space: 0x20, Key_0: 0x30, Key_1: 0x31, Key_2: 0x32, Key_3: 0x33, Key_4: 0x34, Key_5: 0x35,
        Key_6: 0x36, Key_7: 0x37, Key_8: 0x38, Key_9: 0x39,
        Key_A: 0x41, Key_B: 0x42, Key_C: 0x43, Key_D: 0x44, Key_E: 0x45, Key_F: 0x46, Key_G: 0x47, Key_H: 0x48,
        Key_I: 0x49, Key_J: 0x4a, Key_K: 0x4b, Key_L: 0x4c, Key_M: 0x4d, Key_N: 0x4e, Key_O: 0x4f, Key_P: 0x50,
        Key_Q: 0x51, Key_R: 0x52, Key_S: 0x53, Key_T: 0x54, Key_U: 0x55, Key_V: 0x56, Key_W: 0x57, Key_X: 0x58,
        Key_Y: 0x59, Key_Z: 0x5a,
        LeftButton: 1, RightButton: 2, MiddleButton: 4,
        NoModifier: 0, ShiftModifier: 0x02000000, ControlModifier: 0x04000000, AltModifier: 0x08000000
    };
})();

var console = {
    log: function () { __print("log", Array.prototype.slice.call(arguments).join(" ")); },
    info: function () { __print("info", Array.prototype.slice.call(arguments).join(" ")); },
    debug: function () { __print("debug", Array.prototype.slice.call(arguments).join(" ")); },
    warn: function () { __print("warn", Array.prototype.slice.call(arguments).join(" ")); },
    error: function () { __print("error", Array.prototype.slice.call(arguments).join(" ")); }
};
