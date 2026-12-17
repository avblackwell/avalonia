# Generates src/DesignStudio.Studio/Views/StudioTheme.axaml: Figma UI3's palette over Fluent2.
# Figma UI3's tokens, measured from Figma's own screenshots (dark) and its light theme.
dark=dict(
  app="#1e1e1e", panel="#2c2c2c", header="#2c2c2c", group="#2c2c2c", groupHeader="#2c2c2c", canvas="#1e1e1e",
  border="#444444", text="#ffffff", muted="#b3b3b3", accent="#0d99ff", accentHover="#0c8ce9", accentPressed="#0a6dc2",
  selection="#495877", field="#383838", fieldHover="#383838", ctl="#383838", ctlHover="#444444", ctlPressed="#4a4a4a",
  ctlDisabled="#2f2f2f", stroke="#444444", strong="#7a7a7a", tertiary="#8c8c8c", disabled="#666666",
  subtleHover="#ffffff0f", subtlePressed="#ffffff08", onAccent="#ffffff", status="#2c2c2c", statusText="#b3b3b3",
  tab="#383838", tabActive="#2c2c2c", tabHover="#3e3e3e", rowHover="#383838",
  titlebar="#383838", tabText="#a6a6a6", selectionChild="#39425f", component="#b99ce0", railActive="#495877", railIcon="#7cc4f8",
  windowButton="#444444", windowButtonHover="#555555", pill="#2c2c2c")
light=dict(
  app="#f5f5f5", panel="#ffffff", header="#ffffff", group="#ffffff", groupHeader="#ffffff", canvas="#f5f5f5",
  border="#e6e6e6", text="#1e1e1e", muted="#757575", accent="#0d99ff", accentHover="#0c8ce9", accentPressed="#0a6dc2",
  selection="#e5f4ff", field="#f5f5f5", fieldHover="#f5f5f5", ctl="#f5f5f5", ctlHover="#ebebeb", ctlPressed="#e0e0e0",
  ctlDisabled="#f5f5f5", stroke="#e6e6e6", strong="#b3b3b3", tertiary="#9a9a9a", disabled="#b3b3b3",
  subtleHover="#0000000a", subtlePressed="#00000005", onAccent="#ffffff", status="#ffffff", statusText="#757575",
  tab="#e6e6e6", tabActive="#ffffff", tabHover="#eeeeee", rowHover="#f5f5f5",
  titlebar="#e6e6e6", tabText="#757575", selectionChild="#f2f9ff", component="#8638e5", railActive="#e5f4ff", railIcon="#0d99ff",
  windowButton="#d6d6d6", windowButtonHover="#cccccc", pill="#ffffff")
colors = {
 "SolidBackgroundFillColorBase":"app","SolidBackgroundFillColorBaseAlt":"app","SolidBackgroundFillColorSecondary":"panel","SolidBackgroundFillColorTertiary":"header","SolidBackgroundFillColorQuarternary":"header",
 "LayerFillColorDefault":"panel","LayerFillColorAlt":"panel","CardBackgroundFillColorDefault":"group","CardBackgroundFillColorSecondary":"groupHeader",
 "ControlFillColorDefault":"ctl","ControlFillColorSecondary":"ctlHover","ControlFillColorTertiary":"ctlPressed","ControlFillColorDisabled":"ctlDisabled","ControlFillColorInputActive":"field","ControlSolidFillColorDefault":"ctl",
 "ControlStrokeColorDefault":"stroke","ControlStrokeColorSecondary":"stroke","ControlStrongStrokeColorDefault":"strong","ControlStrongStrokeColorDisabled":"disabled","ControlStrongFillColorDefault":"strong","ControlStrongFillColorDisabled":"disabled",
 "DividerStrokeColorDefault":"border","SurfaceStrokeColorDefault":"border","SurfaceStrokeColorFlyout":"border","CardStrokeColorDefault":"border","CardStrokeColorDefaultSolid":"border",
 "TextFillColorPrimary":"text","TextFillColorSecondary":"muted","TextFillColorTertiary":"tertiary","TextFillColorDisabled":"disabled",
 "SubtleFillColorSecondary":"subtleHover","SubtleFillColorTertiary":"subtlePressed",
 "AccentFillColorDefault":"accent","AccentFillColorSecondary":"accentHover","AccentFillColorTertiary":"accentPressed","AccentTextFillColorPrimary":"accentHover","AccentTextFillColorSecondary":"accentHover","AccentTextFillColorTertiary":"accentHover",
 "SystemAccentColor":"accent","SystemAccentColorLight1":"accentHover","SystemAccentColorLight2":"accentHover","SystemAccentColorLight3":"accentHover","SystemAccentColorDark1":"accentPressed","SystemAccentColorDark2":"accentPressed","SystemAccentColorDark3":"accentPressed",
}
brushes = {
 # Fluent2 controls
 "ControlElevationBorderBrush":"stroke","TextControlElevationBorderBrush":"field","CircleElevationBorderBrush":"stroke","AccentControlElevationBorderBrush":"accent",
 "TextControlElevationBorderFocusedBrush":"accent","TextControlElevationBorderBrushFocused":"accent","ApplicationPageBackgroundThemeBrush":"app",
 "TextControlBackground":"field","TextControlBackgroundPointerOver":"fieldHover","TextControlBackgroundFocused":"field",
 "TextControlBorderBrush":"field","TextControlBorderBrushPointerOver":"ctl","TextControlBorderBrushFocused":"accent",
 "ComboBoxBackground":"ctl","ComboBoxBackgroundPointerOver":"ctlHover","ComboBoxBackgroundPressed":"ctlPressed","ComboBoxBackgroundUnfocused":"ctl",
 "ComboBoxBorderBrush":"ctl","ComboBoxBorderBrushPointerOver":"ctlHover","ComboBoxBorderBrushPressed":"ctlPressed",
 "TreeViewItemBackgroundSelected":"selection","TreeViewItemBackgroundSelectedPointerOver":"selection","TreeViewItemBackgroundSelectedPressed":"selection","TreeViewItemBackgroundPointerOver":"rowHover",
 "SliderTrackFill":"field","SliderTrackFillPointerOver":"field","SliderTrackFillPressed":"field",
 "SliderTrackValueFill":"accent","SliderTrackValueFillPointerOver":"accentHover","SliderTrackValueFillPressed":"accent",
 "SliderThumbBackground":"text","SliderThumbBackgroundPointerOver":"onAccent","SliderThumbBackgroundPressed":"text","SliderThumbBorderBrush":"stroke",
 "TabItemHeaderForeground":"muted","TabItemHeaderForegroundPointerOver":"text","TabItemHeaderForegroundSelected":"text","TabItemHeaderForegroundPressed":"text",
 "TabItemHeaderPillFill":"accent",
 # Property groups (Expander): flat sections divided by a line, as Figma's
 "ExpanderHeaderBackground":"panel","ExpanderHeaderBackgroundPointerOver":"panel","ExpanderHeaderBackgroundPressed":"panel",
 "ExpanderHeaderBorderBrush":"panel","ExpanderHeaderBorderBrushPointerOver":"panel","ExpanderHeaderBorderBrushPressed":"panel",
 "ExpanderContentBackground":"panel","ExpanderContentBorderBrush":"panel",
 "ExpanderChevronForeground":"muted","ExpanderChevronForegroundPointerOver":"text","ExpanderChevronForegroundPressed":"text",
 # Dock
 "DockThemeBackgroundBrush":"app","DockThemeControlBackgroundBrush":"panel","DockThemeForegroundBrush":"text","DockThemeBorderLowBrush":"border","DockThemeAccentBrush":"accent",
 "DockSurfaceWorkbenchBrush":"app","DockSurfacePanelBrush":"panel","DockSurfaceSidebarBrush":"panel","DockSurfaceEditorBrush":"panel","DockSurfaceHeaderBrush":"header","DockSurfaceHeaderActiveBrush":"header",
 "DockBorderSubtleBrush":"border","DockBorderStrongBrush":"border","DockSeparatorBrush":"border","DockSplitterIdleBrush":"border","DockSplitterHoverBrush":"accent","DockSplitterDragBrush":"accent",
 "DockTabBackgroundBrush":"tab","DockTabForegroundBrush":"muted","DockTabHoverBackgroundBrush":"tabHover","DockTabActiveBackgroundBrush":"tabActive","DockTabActiveForegroundBrush":"text","DockTabSelectedForegroundBrush":"text","DockTabActiveIndicatorBrush":"accent",
 "DockDocumentTabStripBackgroundBrush":"tab","DockToolChromeIconBrush":"muted","DockChromeButtonForegroundBrush":"muted","DockChromeButtonHoverBackgroundBrush":"ctlHover","DockChromeButtonPressedBackgroundBrush":"ctlPressed","DockChromeGripBrush":"strong",
 "DockTargetIndicatorBrush":"accent","DockApplicationAccentForegroundBrush":"accent",
 # The editor's own
 "StudioAppBrush":"app","StudioPanelBrush":"panel","StudioHeaderBrush":"header","StudioGroupBrush":"group","StudioGroupHeaderBrush":"groupHeader","StudioCanvasBrush":"canvas","StudioBorderBrush":"border",
 "StudioTextBrush":"text","StudioMutedBrush":"muted","StudioAccentBrush":"accent","StudioAccentHoverBrush":"accentHover","StudioSelectionBrush":"selection","StudioFieldBrush":"field",
 "StudioControlBrush":"ctl","StudioControlHoverBrush":"ctlHover","StudioControlPressedBrush":"ctlPressed","StudioStatusBrush":"status","StudioStatusTextBrush":"statusText","StudioOnAccentBrush":"onAccent",
 "StudioTabBrush":"tab","StudioTabActiveBrush":"tabActive","StudioTabHoverBrush":"tabHover","StudioRowHoverBrush":"rowHover",
 "StudioTitleBarBrush":"titlebar","StudioTabTextBrush":"tabText","StudioSelectionChildBrush":"selectionChild","StudioComponentBrush":"component",
 "StudioRailActiveBrush":"railActive","StudioRailIconBrush":"railIcon","StudioWindowButtonBrush":"windowButton","StudioWindowButtonHoverBrush":"windowButtonHover","StudioPillBrush":"pill",
}
def block(name,p):
    out=[f'    <ResourceDictionary x:Key="{name}">']
    for k,v in colors.items():
        out.append(f'      <Color x:Key="{k}">{p[v]}</Color>')
        if not k.startswith("SystemAccent"):
            out.append(f'      <SolidColorBrush x:Key="{k}Brush" Color="{p[v]}" />')
    for k,v in brushes.items():
        out.append(f'      <SolidColorBrush x:Key="{k}" Color="{p[v]}" />')
    for k in ["ExpanderChevronBackground","ExpanderChevronBackgroundPointerOver","ExpanderChevronBackgroundPressed","ExpanderChevronBorderBrush","ExpanderChevronBorderBrushPointerOver","ExpanderChevronBorderBrushPressed","TabItemHeaderBackground","TabItemHeaderBackgroundPointerOver","TabItemHeaderBackgroundSelected","TabItemHeaderBackgroundPressed"]:
        out.append(f'      <SolidColorBrush x:Key="{k}" Color="Transparent" />')
    out.append('    </ResourceDictionary>')
    return "\n".join(out)
sizes='''  <!-- Sizes: Figma UI3's 11 px text, 24 px fields, 32 px rows and 5 px corners. -->
  <CornerRadius x:Key="ControlCornerRadius">5</CornerRadius>
  <CornerRadius x:Key="OverlayCornerRadius">8</CornerRadius>
  <CornerRadius x:Key="ComboBoxItemCornerRadius">4</CornerRadius>
  <CornerRadius x:Key="ScrollBarThumbCornerRadius">3</CornerRadius>
  <CornerRadius x:Key="SliderThumbCornerRadius">6</CornerRadius>
  <CornerRadius x:Key="SliderTrackCornerRadius">2</CornerRadius>
  <x:Double x:Key="SliderTrackThemeHeight">4</x:Double>
  <x:Double x:Key="SliderHorizontalThumbWidth">12</x:Double>
  <x:Double x:Key="SliderHorizontalThumbHeight">12</x:Double>
  <x:Double x:Key="SliderHorizontalHeight">24</x:Double>
  <x:Double x:Key="ControlContentThemeFontSize">11</x:Double>
  <x:Double x:Key="ToolTipContentThemeFontSize">11</x:Double>
  <x:Double x:Key="TextControlThemeMinHeight">24</x:Double>
  <Thickness x:Key="TextControlThemePadding">8,3,8,3</Thickness>
  <Thickness x:Key="ButtonPadding">8,3,8,4</Thickness>
  <x:Double x:Key="ComboBoxMinHeight">24</x:Double>
  <Thickness x:Key="ComboBoxPadding">8,2,0,2</Thickness>
  <x:Double x:Key="CheckBoxMinHeight">24</x:Double>
  <x:Double x:Key="CheckBoxGlyphSize">10</x:Double>
  <x:Double x:Key="RadioButtonMinHeight">24</x:Double>
  <x:Double x:Key="ListBoxItemMinHeight">28</x:Double>
  <Thickness x:Key="ListBoxItemPadding">8,2</Thickness>
  <x:Double x:Key="TreeViewItemMinHeight">32</x:Double>
  <Thickness x:Key="TreeViewItemPresenterPadding">0</Thickness>
  <x:Double x:Key="MenuBarHeight">28</x:Double>
  <Thickness x:Key="MenuBarItemMargin">0</Thickness>
  <Thickness x:Key="MenuBarItemPadding">8,3</Thickness>
  <Thickness x:Key="MenuFlyoutItemThemePadding">10,5,10,5</Thickness>
  <x:Double x:Key="MenuFlyoutThemeMinHeight">24</x:Double>
  <x:Double x:Key="TabItemMinHeight">32</x:Double>
  <Thickness x:Key="TabItemHeaderPadding">8,0</Thickness>
  <x:Double x:Key="DockTabHeight">32</x:Double>
  <x:Double x:Key="DockTabItemMinHeight">32</x:Double>
  <x:Double x:Key="DockToolTabItemMinHeight">32</x:Double>
  <x:Double x:Key="DockHeaderHeight">40</x:Double>
  <CornerRadius x:Key="DockDocumentTabItemCornerRadius">5</CornerRadius>
  <x:Double x:Key="ExpanderMinHeight">40</x:Double>
  <Thickness x:Key="ExpanderHeaderPadding">16,0,8,0</Thickness>
  <Thickness x:Key="ExpanderContentPadding">16,0,8,12</Thickness>
  <x:Double x:Key="ExpanderChevronButtonSize">16</x:Double>
'''
doc=f'''<!-- The editor's look: Figma UI3. Its panel, canvas, border and selection colours, 11 px Inter, 24 px fields and
     5 px corners, laid over Fluent2's controls in place of its Windows look. Made by a script from two palettes. -->
<ResourceDictionary xmlns="https://github.com/avaloniaui"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <ResourceDictionary.ThemeDictionaries>
{block("Dark",dark)}
{block("Light",light)}
  </ResourceDictionary.ThemeDictionaries>
{sizes}</ResourceDictionary>
'''
open(__import__('os').path.join(__import__('os').path.dirname(__file__), '..', 'src', 'DesignStudio.Studio', 'Views', 'StudioTheme.axaml'), 'w').write(doc)
