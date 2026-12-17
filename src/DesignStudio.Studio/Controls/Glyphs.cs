using Avalonia.Data.Converters;
using Avalonia.Media;

namespace DesignStudio.Studio.Controls;

/// <summary>Small converters the views use.</summary>
public static class Glyphs
{
    public static readonly IValueConverter Visibility = new FuncValueConverter<bool, string>(hidden => hidden ? "◌" : "◉");
    public static readonly IValueConverter Lock = new FuncValueConverter<bool, string>(locked => locked ? "■" : "□");
    public static readonly IValueConverter VisibilityIcon = new FuncValueConverter<bool, string>(hidden => hidden ? "eye-off" : "eye");
    public static readonly IValueConverter LockIcon = new FuncValueConverter<bool, string>(locked => locked ? "lock" : "lock-open");
    public static readonly IValueConverter HiddenOpacity = new FuncValueConverter<bool, double>(hidden => hidden ? 0.45 : 1);
    public static readonly IValueConverter SetWeight = new FuncValueConverter<bool, FontWeight>(set => set ? FontWeight.SemiBold : FontWeight.Normal);
    public static readonly IValueConverter BindingHint = new FuncValueConverter<bool, string>(bound => bound ? "expression" : "");
    public static readonly IValueConverter ColorBrush = new FuncValueConverter<Color, IBrush>(color => new SolidColorBrush(color));
}
