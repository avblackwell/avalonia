# Generates src/DesignStudio.Studio/Views/StudioTheme.axaml: a Blender / Unity style palette over Fluent2.
dark=dict(
  app="#181818", panel="#2b2b2b", header="#353535", group="#303030", groupHeader="#3b3b3b", canvas="#3d3d3d",
  border="#141414", text="#e0e0e0", muted="#9b9b9b", accent="#4772b3", accentHover="#5683c4", accentPressed="#3a5f96",
  selection="#334d80", field="#1e1e1e", fieldHover="#232323", ctl="#4a4a4a", ctlHover="#585858", ctlPressed="#3f3f3f",
  ctlDisabled="#363636", stroke="#1a1a1a", strong="#7a7a7a", tertiary="#7d7d7d", disabled="#636363",
  subtleHover="#ffffff12", subtlePressed="#ffffff08", onAccent="#ffffff", status="#232323", statusText="#a8a8a8",
  tab="#232323", tabActive="#2b2b2b", tabHover="#2e2e2e", rowHover="#ffffff0c")
light=dict(
  app="#a8a8a8", panel="#d9d9d9", header="#c9c9c9", group="#d1d1d1", groupHeader="#c4c4c4", canvas="#b4b4b4",
  border="#9a9a9a", text="#1a1a1a", muted="#555555", accent="#4772b3", accentHover="#5683c4", accentPressed="#3a5f96",
  selection="#9fb7dd", field="#f2f2f2", fieldHover="#fafafa", ctl="#eaeaea", ctlHover="#f5f5f5", ctlPressed="#dcdcdc",
  ctlDisabled="#d0d0d0", stroke="#a0a0a0", strong="#6a6a6a", tertiary="#6a6a6a", disabled="#9a9a9a",
  subtleHover="#0000000f", subtlePressed="#00000008", onAccent="#ffffff", status="#c4c4c4", statusText="#3a3a3a",
  tab="#bdbdbd", tabActive="#d9d9d9", tabHover="#cacaca", rowHover="#0000000a")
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
 # Property groups (Expander): boxed, as Blender's panels
 "ExpanderHeaderBackground":"groupHeader","ExpanderHeaderBackgroundPointerOver":"ctl","ExpanderHeaderBackgroundPressed":"groupHeader",
 "ExpanderHeaderBorderBrush":"border","ExpanderHeaderBorderBrushPointerOver":"border","ExpanderHeaderBorderBrushPressed":"border",
 "ExpanderContentBackground":"group","ExpanderContentBorderBrush":"border",
 "ExpanderChevronForeground":"muted","ExpanderChevronForegroundPointerOver":"text","ExpanderChevronForegroundPressed":"text",
 # Dock
 "DockThemeBackgroundBrush":"app","DockThemeControlBackgroundBrush":"panel","DockThemeForegroundBrush":"text","DockThemeBorderLowBrush":"border","DockThemeAccentBrush":"accent",
 "DockSurfaceWorkbenchBrush":"app","DockSurfacePanelBrush":"panel","DockSurfaceSidebarBrush":"panel","DockSurfaceEditorBrush":"panel","DockSurfaceHeaderBrush":"header","DockSurfaceHeaderActiveBrush":"header",
 "DockBorderSubtleBrush":"border","DockBorderStrongBrush":"border","DockSeparatorBrush":"border","DockSplitterIdleBrush":"app","DockSplitterHoverBrush":"accent","DockSplitterDragBrush":"accent",
 "DockTabBackgroundBrush":"tab","DockTabForegroundBrush":"muted","DockTabHoverBackgroundBrush":"tabHover","DockTabActiveBackgroundBrush":"tabActive","DockTabActiveForegroundBrush":"text","DockTabSelectedForegroundBrush":"text","DockTabActiveIndicatorBrush":"accent",
 "DockDocumentTabStripBackgroundBrush":"tab","DockToolChromeIconBrush":"muted","DockChromeButtonForegroundBrush":"muted","DockChromeButtonHoverBackgroundBrush":"ctlHover","DockChromeButtonPressedBackgroundBrush":"ctlPressed","DockChromeGripBrush":"strong",
 "DockTargetIndicatorBrush":"accent","DockApplicationAccentForegroundBrush":"accent",
 # The editor's own
 "StudioAppBrush":"app","StudioPanelBrush":"panel","StudioHeaderBrush":"header","StudioGroupBrush":"group","StudioGroupHeaderBrush":"groupHeader","StudioCanvasBrush":"canvas","StudioBorderBrush":"border",
 "StudioTextBrush":"text","StudioMutedBrush":"muted","StudioAccentBrush":"accent","StudioAccentHoverBrush":"accentHover","StudioSelectionBrush":"selection","StudioFieldBrush":"field",
 "StudioControlBrush":"ctl","StudioControlHoverBrush":"ctlHover","StudioControlPressedBrush":"ctlPressed","StudioStatusBrush":"status","StudioStatusTextBrush":"statusText","StudioOnAccentBrush":"onAccent",
 "StudioTabBrush":"tab","StudioTabActiveBrush":"tabActive","StudioTabHoverBrush":"tabHover","StudioRowHoverBrush":"rowHover",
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
sizes='''  <!-- Sizes: 12 px text, 22 px rows, Blender's softly rounded widgets. -->
  <CornerRadius x:Key="ControlCornerRadius">4</CornerRadius>
  <CornerRadius x:Key="OverlayCornerRadius">5</CornerRadius>
  <CornerRadius x:Key="ComboBoxItemCornerRadius">3</CornerRadius>
  <CornerRadius x:Key="ScrollBarThumbCornerRadius">3</CornerRadius>
  <CornerRadius x:Key="SliderThumbCornerRadius">6</CornerRadius>
  <CornerRadius x:Key="SliderTrackCornerRadius">2</CornerRadius>
  <x:Double x:Key="SliderTrackThemeHeight">4</x:Double>
  <x:Double x:Key="SliderHorizontalThumbWidth">12</x:Double>
  <x:Double x:Key="SliderHorizontalThumbHeight">12</x:Double>
  <x:Double x:Key="SliderHorizontalHeight">22</x:Double>
  <x:Double x:Key="ControlContentThemeFontSize">12</x:Double>
  <x:Double x:Key="ToolTipContentThemeFontSize">12</x:Double>
  <x:Double x:Key="TextControlThemeMinHeight">22</x:Double>
  <Thickness x:Key="TextControlThemePadding">7,2,7,2</Thickness>
  <Thickness x:Key="ButtonPadding">9,2,9,3</Thickness>
  <x:Double x:Key="ComboBoxMinHeight">22</x:Double>
  <Thickness x:Key="ComboBoxPadding">7,1,0,2</Thickness>
  <x:Double x:Key="CheckBoxMinHeight">20</x:Double>
  <x:Double x:Key="CheckBoxGlyphSize">10</x:Double>
  <x:Double x:Key="RadioButtonMinHeight">20</x:Double>
  <x:Double x:Key="ListBoxItemMinHeight">22</x:Double>
  <Thickness x:Key="ListBoxItemPadding">8,2</Thickness>
  <x:Double x:Key="TreeViewItemMinHeight">22</x:Double>
  <Thickness x:Key="TreeViewItemPresenterPadding">0</Thickness>
  <x:Double x:Key="MenuBarHeight">28</x:Double>
  <Thickness x:Key="MenuBarItemMargin">0</Thickness>
  <Thickness x:Key="MenuBarItemPadding">8,3</Thickness>
  <Thickness x:Key="MenuFlyoutItemThemePadding">10,4,10,4</Thickness>
  <x:Double x:Key="MenuFlyoutThemeMinHeight">22</x:Double>
  <x:Double x:Key="TabItemMinHeight">28</x:Double>
  <Thickness x:Key="TabItemHeaderPadding">10,0</Thickness>
  <x:Double x:Key="DockTabHeight">24</x:Double>
  <x:Double x:Key="DockTabItemMinHeight">24</x:Double>
  <x:Double x:Key="DockToolTabItemMinHeight">24</x:Double>
  <x:Double x:Key="DockHeaderHeight">24</x:Double>
  <CornerRadius x:Key="DockDocumentTabItemCornerRadius">4,4,0,0</CornerRadius>
  <x:Double x:Key="ExpanderMinHeight">24</x:Double>
  <Thickness x:Key="ExpanderHeaderPadding">8,0,4,0</Thickness>
  <Thickness x:Key="ExpanderContentPadding">8,5,8,6</Thickness>
  <x:Double x:Key="ExpanderChevronButtonSize">18</x:Double>
'''
doc=f'''<!-- The editor's look: Figma's layout with Blender and Unity's styling. Mid-grey panels on a dark workspace, boxed
     property groups, softly rounded widgets, recessed dark fields and one blue accent; laid over Fluent2's controls
     in place of its Windows look. Made by a script from two palettes, dark and light. -->
<ResourceDictionary xmlns="https://github.com/avaloniaui"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <ResourceDictionary.ThemeDictionaries>
{block("Dark",dark)}
{block("Light",light)}
  </ResourceDictionary.ThemeDictionaries>
{sizes}</ResourceDictionary>
'''
open(__import__('os').path.join(__import__('os').path.dirname(__file__), '..', 'src', 'DesignStudio.Studio', 'Views', 'StudioTheme.axaml'), 'w').write(doc)
