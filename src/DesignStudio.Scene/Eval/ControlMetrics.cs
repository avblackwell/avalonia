namespace DesignStudio.Scene.Eval;

/// <summary>Qt Quick Controls metrics: the size each control takes when nothing sets it, as the Basic style lays
/// it out. Controls with text grow with it.</summary>
public static class ControlMetrics
{
    public const double Padding = 6;
    public const double Spacing = 6;
    public const double Indicator = 28;
    public const double SwitchWidth = 56;

    /// <summary>Whether the control shows its <c>text</c> and grows with it.</summary>
    public static bool HasText(string type) => type is "Button" or "CheckBox" or "RadioButton" or "Switch" or "DelayButton"
        or "RoundButton" or "ToolButton" or "TabButton" or "ItemDelegate" or "MenuItem" or "CheckDelegate"
        or "RadioDelegate" or "SwitchDelegate" or "SwipeDelegate" or "ToolTip";

    /// <summary>The control's implicit size given its text's width, or null for a type that is not a control.</summary>
    public static Vec2? ImplicitSize(string type, double text)
    {
        const double pad = 2 * Padding;
        return type switch
        {
            "Button" or "DelayButton" => new Vec2(Math.Max(text + pad, 100), 40),
            "ToolButton" or "TabButton" or "RoundButton" => new Vec2(Math.Max(text + pad, 40), 40),
            "CheckBox" or "RadioButton" => new Vec2(pad + Indicator + Spacing + text, 40),
            "Switch" => new Vec2(pad + SwitchWidth + Spacing + text, 40),
            "ItemDelegate" or "SwipeDelegate" or "MenuItem" => new Vec2(Math.Max(text + 24, 100), 40),
            "CheckDelegate" or "RadioDelegate" => new Vec2(Math.Max(text + 24 + 12 + Indicator, 100), 52),
            "SwitchDelegate" => new Vec2(Math.Max(text + 24 + 12 + SwitchWidth, 100), 52),
            "Slider" or "RangeSlider" => new Vec2(200, 40),
            "Dial" => new Vec2(184, 184),
            "SpinBox" or "ComboBox" => new Vec2(140, 40),
            "Tumbler" => new Vec2(60, 200),
            "ProgressBar" => new Vec2(200, 6),
            "BusyIndicator" => new Vec2(60, 60),
            "ToolSeparator" => new Vec2(13, 34),
            "ToolBar" or "TabBar" => new Vec2(0, 40),
            "ToolTip" => new Vec2(text + 12, 30),
            "TextField" or "TextArea" => new Vec2(200, 40),
            _ => null,
        };
    }
}
