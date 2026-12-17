# Design Studio (Avalonia)

A Qt Design Studio-style editor for Qt Quick designs, built with .NET 10 and
[Avalonia UI](https://avaloniaui.net) 12. It is a port of the GPUI editor in
[avblackwell/gpui](https://github.com/avblackwell/gpui): the same document model, the same
QML files, and the same idea that designs run and draw **without Qt installed**.

![The editor with the dashboard example open](docs/screenshots/studio.png)

## Projects

| Project | Rust crate | What it is |
| --- | --- | --- |
| `src/DesignStudio.Scene` | `scene` | The document model: items, typed properties, states, reversible ops, undo history, the QML parser, reader and writer, and layout (anchors, positioners, layouts). No UI dependency. |
| `src/DesignStudio.Runtime` | `runtime` | Runs a design's JavaScript in [Jint](https://github.com/sebastienros/jint): bindings, handlers, functions, states' `when`, and QML's helpers (`qsTr`, `"%1".arg()`, `Qt.lighter`, ...). No UI dependency. |
| `src/DesignStudio.Player` | `player` | `SceneView`, an Avalonia control that draws a design as Qt Quick shows it, and runs it when given a `PlaySession`. |
| `src/DesignStudio.Player.App` | `player` (bin) | `design-player`: opens a `.qml` file in its own window and runs it. |
| `src/DesignStudio.Studio` | `studio` | `design-studio`: the editor. |
| `tests/*` | `tests/` | xUnit v3 tests, including headless Avalonia tests that drive the editor and save a screenshot. |

## What works

- **Open and save QML** (`.qml`, `.ui.qml`). A file you open and save unchanged is written back
  byte for byte; an edit changes only the objects it touches, and within them keeps the order,
  comments, blank lines and the text of unchanged values. Everything the editor does not model
  (handlers, functions, `Timer`s, gradients) is kept and written back in place.
- **Look and file tabs**: Figma's UI3 desktop look. Open files are tabs in a title bar that also
  holds the home button, a list of open tabs and the window buttons (drawn on the right; macOS keeps
  its own). A navigation rail on the left switches the left panel between File (pages and layers),
  Assets, Tools and Variables, with the main menu behind its logo; the right panel holds the selected
  item's property sections, and a floating tool pill at the bottom of the canvas adds items, undoes,
  snaps, plays and zooms. Icons are [Lucide](https://lucide.dev) (ISC licence) and the type is Inter.
  Each tab keeps its own undo history, selection and state; Ctrl+W closes a tab (asking to save
  changes), Ctrl+Tab moves between them. The dark and light palettes are made by
  `tools/studio_theme.py`, the icons by `tools/lucide_icons.py`.

  ![Two files open as tabs](docs/screenshots/studio-tabs.png)

  ![The light theme](docs/screenshots/studio-light.png)

- **Welcome** (File > Welcome, shown at start without a file): recent projects, New Project from
  a preset, and examples.
- **Projects**: File > New Project writes a Qt Design Studio project (`.qmlproject`, `content/`,
  `imports/<Name>/Constants.qml`, `qtquickcontrols2.conf`) from one of five presets (Empty, Scroll,
  Stack, Swipe, Launcher) and opens its first screen. Opening a `.qmlproject` opens its
  `mainUiFile`. File > New File adds a Qt Quick file, UI form, custom control (button, check box,
  switch, slider, spin box, dial), list model, JavaScript library or data singleton.
- **Docking**: every view sits in a dock tab ([Dock.Avalonia](https://github.com/wieslawsoltes/Dock));
  drag tabs to regroup, split or float views.
- **Navigator**: the item tree; select, reorder (▲ ▼), hide (eye) and lock (lock) items on the canvas
  (saved in the file's Designer block, as Qt Design Studio does).
- **Rich text**: Text, Label and TextEdit draw the HTML subset Qt draws (`b`, `i`, `u`, `s`, `a`,
  `font color`, `span style`, headings, `p`, `br`, entities) for `Text.RichText`,
  `Text.StyledText` and `Text.AutoText` when it looks like rich text, and inline Markdown for
  `Text.MarkdownText`; tags are not measured. See `examples/text/richtext.qml`.

  ![Rich text and Markdown](docs/screenshots/canvas-richtext.png)
- **Simulated data**: a singleton or `dummydata/` object with code (a `Timer`, functions,
  signals, `on<Property>Changed` and `Component.onCompleted` handlers, `import "x.js" as X`
  scripts) runs in a JavaScript engine. Its values feed the design's bindings on the canvas
  and in Play mode, and ▶ Data in the tool pill runs or pauses its clock. Errors go to Output.
  See `examples/simulation/Speed.qmlproject`.

  ![Simulated data moving a gauge](docs/screenshots/studio-simulation.png)
- **Logic helpers** (Components > Logic Helpers): And, Or and Not Operator, Min Max, Range and
  String Mapper, and Bidirectional Binding from `QtQuick.Studio.LogicHelper`. They are not drawn;
  their outputs (`output`, `outOfRange`, `text`...) follow their inputs, so bindings such as
  `visible: both.output` work on the canvas and in Play mode, and Connections offers their
  `onOutputChanged` signals.
- **Effects**: Qt Quick's `MultiEffect` (`QtQuick.Effects`, in Components under Effects) is a
  known type whose properties show in Properties. The canvas draws an approximation: the source
  item (even when hidden, as Qt does) with a soft shadow, a blur, colorization and brightness;
  contrast, saturation and masks are kept but not drawn. See `examples/effects/effects.qml`.

  ![MultiEffect shadow, blur and colorization](docs/screenshots/canvas-effects.png)
- **List Model editor** (Edit > Edit List Model): the selected view's model, or a ListModel the
  selected item keeps, as a grid with a row per `ListElement` and a column per role. Rows and
  columns can be added, removed, moved and renamed; a view with a count or no model gets an
  inline `ListModel`. Applying is one undo step.

  ![The List Model editor](docs/screenshots/studio-list-model.png)
- **Annotations** (Edit > Edit Annotation, Edit File Annotation): a name and review comments for
  an item, or comments and a review status (In Progress, In Review, Done) for the file, saved in
  the Designer block as Qt Design Studio saves them (`customId`, `annotation`,
  `globalAnnotation`, `globalAnnotationStatus`). Annotated items show ✎ in the Navigator.
- **Components**: the built-in types grouped like Qt Design Studio (Basic, Controls, Positioner,
  Layout, Containers). Adding one imports its module (`import QtQuick.Layouts`) if the file lacks it.
  **My Components** lists the `.qml` files of the open file's folder whose names are types, such
  as `BigButton.qml`: an instance draws its file at its own size, with the values it sets and its
  `property` and `property alias` declarations as properties. Components that a project module's
  `qmldir` lists are there too once the file imports the module (`import Demo`), and the
  module's singletons, such as `Constants.width`, can be read by any binding. A CMake project's
  modules (`qt_add_qml_module(... URI Controls QML_FILES ...)`) are found before they are built.
  **File ▸ Generate Build Files** writes CMake files for `content` and each module in `imports`,
  `App/main.cpp` and a PySide6 `Python/main.py`; the entry points are kept once written.
  **Edit ▸ Move to Component** puts the selected item and its children in a new file next to the
  open one (`card` becomes `Card.qml`) and leaves an instance with the item's id, position and
  state changes in its place; it refuses items whose ids code on the other side still uses.
  **Go into Component** (F2) opens an instance's file and **Go Back** returns, saving on the way.
  **Extract Component** does the reverse: the file's contents replace the instance, keeping the
  values the instance set and renaming ids that clash.
- **Placeholder data**: as in Qt Design Studio, `dummydata/<name>.qml` beside the file or at the
  project root stands in for the backend: a ListModel there fills any view whose `model` names it
  (and Play mode can change it), any other object is a global such as `profile.owner`, and
  `dummydata/context/<file>.qml` gives the root a `parent` to fill. See `examples/placeholder`.
- **Design Tokens**: collections of color, number, string and flag tokens with a value per mode
  (Light, Dark, ...), where a value may name another token. They are saved at once to the project's
  `Generated/DesignSystem` folder as `tokens.json` plus a generated QML singleton per collection
  and a `qmldir`, so the app binds to `Brand.colors.primary` and switches with `currentTheme`. The
  canvas shows the active mode; a property's ⋯ menu binds it to a token and imports the module.
  **Import from Figma…** reads Figma variables (the REST API's JSON) or the Design Tokens JSON
  files Figma's Export modes writes, with modes and aliases; importing again replaces a collection.
- **Translations**: the project's languages and a table of the file's `qsTr` / `qsTrId` strings with a
  field per language, kept in `i18n/translations.json` in Qt Design Studio's JSON format. Preview
  any language on the canvas, import and export JSON, write Qt Linguist `.ts` and compiled `.qm`
  files, and **Test** the file: each string is outlined green, red (missing) or orange (too wide),
  with a JSON report. Text typed into `text`, `title` and the like is saved as `qsTr("...")`.
- **Assets**: the images, fonts and other files of the project, with thumbnails and a filter.
  ＋ copies files into `images/`, `fonts/` and so on; double-click an image to add it as an
  `Image` at its pixel size.
- **2D canvas**: drawn as Qt would show it, with bindings evaluated, anchors, Row / Column /
  Flow / Grid, RowLayout / ColumnLayout, gradients, images, text and 30 Qt Quick Controls
  (buttons, check boxes, radio buttons, switches, delegates, sliders, range sliders, dial, spin
  box, combo box, tumbler, progress and busy indicators, page indicator, tab and tool bars, text
  fields and areas, frames, group boxes, panes, swipe views) and the Qt Quick Studio Components
  shapes (Rectangle with per-corner radii and bevels, Border, Ellipse, Triangle, Pie, Arc, Group,
  Flipable) with fills, gradients, dashed strokes, joins and caps. ListView, GridView and
  Repeater show a delegate per row of their model (a `ListModel` written inline or named by id,
  an array or a count), with the row's roles, `index`, `modelData` and `model.*` in scope;
  PathView lays them along its `path` of lines and curves (shown dashed when selected; drag its
  round points and square controls to reshape it, as one undo step).
  AnimatedImage plays GIFs in Play mode, BorderImage keeps its corners while it stretches or
  tiles the rest, and TextInput (with password echo) and TextEdit draw and take typing. See
  `examples/media/media.qml`.
  Controls are drawn in the project's
  style (Basic, Fusion, Material, Universal or Imagine), set with View > Controls Style and kept
  in `qtquickcontrols2.conf` as Qt does. Click to select (Shift or Ctrl adds), drag to move,
  drag a marker to resize (Shift keeps the aspect ratio, Alt resizes around the center), Escape
  cancels, Ctrl with the wheel zooms. The round handle above a selected item rotates it (Shift
  snaps to 5°, Alt to 45°). Moving and resizing snap to the parent's edges, padding and
  center and to the siblings' edges, centers and spacing, with the lines shown while dragging
  (the magnet in the tool pill turns it off; Ctrl skips it). With ⚓ Anchors on, a moved item is
  anchored to what it snapped to, with the margin that keeps it there. With several items selected, Properties
  shows **Align** (edges or centers, to the selection, the root or the first selected item) and
  **Distribute** (evenly spaced edges, or equal or fixed gaps). Arrows nudge the selection
  (Shift for 10 px); Cut, Copy, Paste, Duplicate (Ctrl+D) and Select All work on items, which go
  on the clipboard as QML, so they paste into other files, code editors or Qt Design Studio.

  ![examples/controls/gallery.qml in the Material style](docs/screenshots/controls-material.png)
- **Properties**: generated from each type's description; geometry that anchors or a layout
  decide shows where the item actually is. Type a value and press Enter;
  anything that is not a plain value becomes a binding (shown with ƒ). ↺ resets. A color's
  swatch opens a picker (spectrum, value and alpha, palette) that previews on the canvas as you
  drag and is one undo step. Rectangles and shapes with a fill have a **Gradient** section: add
  one, pick a preset, flip it horizontal, click the bar to add a stop, drag stops, and pick each
  stop's color; it is written as Qt Design Studio's `gradient: Gradient { GradientStop ... }`.

  ![The Gradient section](docs/screenshots/studio-gradient.png)
- **Anchors** (in Properties): anchor each side to the parent or a sibling, keeping the item
  where it is (the margin is worked out for you), pick the target's line, set margins and
  offsets, Fill or Center in a target, or Reset to turn anchors back into x, y, width and height.

  ![The Anchors section](docs/screenshots/studio-anchors.png)
- **States**: a chip per state; edits made with a state selected are stored as that state's
  `PropertyChanges`. ☆ marks the state the design starts in.
- **Connections**: the selected item's signal handlers (`onClicked: ...`), bindings and custom
  properties, each editable as one undo step, and the `Connections { target: ... }` objects
  that listen to it: + Connection adds one, and its target and handlers can be edited. Play
  mode runs them when their target signals. The action builder shows a handler as an action
  (Call Function, Assign, Change State, Set Property, Print Message) picked from the file's ids,
  functions, properties and states, with an optional IF of comparisons joined by AND/OR and an
  ELSE; code it cannot show stays code.

  ![The action builder in the Connections view](docs/screenshots/studio-actions.png)
- **Transitions**: each transition between states, with a bar per animation on a time ruler.
  + Transition adds one that animates every property the states change, as Qt Design Studio
  does; pick its from and to states, make it reversible, and set each bar's delay, duration and
  easing, or drag a bar to delay it and its end to change its duration. Edited transitions are written in Qt Design Studio's form; ones that use more than
  the view models (such as a `ScriptAction`) are shown and kept as written.
- **Timeline**: keyframe animation as Qt Design Studio's `QtQuick.Timeline` writes it. Add a
  timeline, scrub its frames to see the canvas animate, key the selected item's properties
  (◆ Key), or turn on Record so typed values and drags become keyframes at the current frame.
  Pick a keyframe to change its easing or delete it, or drag it to another frame; set the frame
  range. Play mode runs its
  `TimelineAnimation`s, follows `currentFrame` bindings, and switches state when an animation
  with `onFinished` ends. Try `examples/timeline/intro.qml`.

  ![The Timeline view with examples/timeline/intro.qml](docs/screenshots/studio-timeline.png)
- **Curves**: the current timeline's number properties as curves, frames across and values up.
  Pick the curves shown and lock ones you don't want to change; drag a keyframe to another frame
  and value, drag the handles of the spline into the selected keyframe, make it Linear or a
  Spline, double-click a curve to add a keyframe, and Delete removes one.

  ![The Curves view with examples/timeline/intro.qml](docs/screenshots/studio-curves.png)
- **Easing curve editor**: ∿ beside a keyframe's or a transition bar's easing opens it. Pick one of
  Qt's named curves, or edit a Bezier curve: drag its points and handles, double-click to add a
  point, type the numbers of `easing.bezierCurve`, preview it at a duration, and save curves to a
  library every file shares. Bezier curves are written as `easing.bezierCurve: [...]`.

  ![The easing curve editor with a two-segment curve](docs/screenshots/studio-easing.png)
- **Code**: the scene as QML, kept in step both ways. Typed code applies once it parses, as one
  undo step; a syntax error names its line and the design stays as it was.
- **Play** (F5): runs the design on the canvas. Clicks go to its MouseAreas, buttons and check
  boxes, including those inside project components' instances; `onClicked`, functions and
  `Component.onCompleted` run, and declared signals (`signal picked(string label)`) run their
  handlers and Connections, so a component's `root.clicked()` reaches `MyButton { onClicked: ... }`; values code writes break their
  bindings, as in Qt; states follow their `when` and `state = "..."`, and the root's
  `transitions` animate between them with Qt's easing curves; running `Timer`s fire, and hovered
  MouseAreas (`hoverEnabled`) and controls set `containsMouse`/`hovered` and run `onEntered` and
  `onExited`. Presses run `onPressed`/`onPositionChanged`/`onReleased` with `mouse`; sliders, range
  sliders and dials follow the pointer; `drag.target` moves its item within `drag.minimumX`… on
  `drag.axis`; radio buttons are exclusive, tabs set their bar's `currentIndex`, spin boxes step
  and combo boxes cycle. Clicked text fields take typing (`onAccepted` on Enter), and the focused
  item's `Keys.onLeftPressed`… and `Keys.onPressed` run with `event`. `Popup`, `Dialog`, `Menu`
  and `Drawer` (kept as code in the editor) open with `open()` and `menu.popup()`, draw above the
  design over a dim when modal, and close on Escape, a press outside, `close()`, or a dialog's
  standard buttons (`onAccepted`/`onRejected`); menu items run `onTriggered`, and attached
  `ToolTip.visible`/`ToolTip.text` show tool tips. `Behavior on x { NumberAnimation { ... } }`
  animates what code writes (numbers and colors). Standalone animations run: `NumberAnimation on x`
  and `SequentialAnimation on y` loop from the start (`loops: Animation.Infinite`), and an
  animation with an id runs on `start()`, `restart()`, `stop()`, `pause()`, `resume()`, or its
  `running` binding, with Sequential/Parallel groups, pauses, `ScriptAction`, `PropertyAction` and
  `onFinished`. The wheel scrolls the `Flickable`,
  `ScrollView`, `ListView` or `GridView` under the pointer within its content, after a
  MouseArea's `onWheel` (with `wheel.angleDelta`) has had it; dragging one moves its content and a
  quick release flicks it on, slowing by `flickDeceleration`, with `dragging`, `flicking`,
  `moving` and their handlers. Clicks reach a view's delegates, with
  the row's `index` and roles in scope; delegate code and bindings can name the ids of the file the
  view is in (`list.currentIndex = index`). A `ListModel { id: fruits }` changes as code calls
  `append`, `insert`, `remove`, `clear`, `set`, `setProperty` and `move`, with `get(i)` and
  `count`, and the views that show it follow. A `Loader` shows a project file (`source: "Card.qml"`)
  or a kept `Component` (`sourceComponent: card`), and a `StackView` its `initialItem`, with
  `push`, `pop`, `replace`, `clear` and `depth`, sliding between pages as Qt's StackView does;
  clicks reach what they show.

  ![examples/controls/animations.qml running: a turning square, a bouncing ball and a pulsing card](docs/screenshots/play-animations.png) The file never changes.
  `console.log` goes to the Output view.

  ![examples/controls/popups.qml running, with its dialog open](docs/screenshots/play-popups.png)
- **Debugger** (Run > Debug, and the Debugger view): runs the design in Play mode under a
  JavaScript debugger. F9 in the Code view sets a breakpoint on the caret's line; handlers and
  functions stop there, the Code view selects the line, and the view shows the call stack, the
  variables in scope and watched expressions. Continue (F8), Step Over (F10), Step Into (F11) and
  Step Out (Shift+F11) go on; the window keeps working while paused.

  ![The debugger paused in a click handler](docs/screenshots/studio-debugger.png)
- **Performance** view: ● Record times every frame the canvas draws, in design or Play mode,
  split into the running design's clock, bindings and handlers, and drawing, with frames,
  frames per second, average, worst and frames over the 16.7 ms budget.

  ![Frame times against the 60 fps budget](docs/screenshots/studio-performance.png)
- **Issues**: bindings that read names nothing defines, and types the editor does not know (kept
  as code and not drawn), errors first; click one to select its item. The warning icon at the bottom of the rail opens them.
- **Undo and redo** for every edit (Ctrl+Z, Ctrl+Shift+Z); quick edits of one property merge,
  and a drag is one step.
- **Preferences** (Edit > Preferences): dark or light theme, the interface scale (90% to 150%), the snapping gaps (parent item
  padding and sibling item spacing), whether to show the Welcome page at start, and whether
  typed text is wrapped in `qsTr()`. Saved in `settings.json` beside the workspaces.

  ![Preferences](docs/screenshots/studio-preferences.png)
- **Workspaces** (View > Workspace): Design, Animation (a tall Timeline), Code (the code in front,
  Issues and Output below) and Basic (navigator, canvas and properties), plus layouts saved as
  new workspaces. Moving views around is kept in the current workspace, and the last one used
  opens next time. View > Workspace > Manage... makes, duplicates, renames, resets, deletes and
  switches workspaces, and exports and imports them as JSON files. View > Workspace > Lock Layout
  keeps views from being dragged, floated, closed or resized until unlocked.

  ![The Workspace Manager](docs/screenshots/studio-workspace-manager.png)

See [docs/PORTING.md](docs/PORTING.md) for how the Rust code maps onto this one and what is
still to port.

## Build and run

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
dotnet build DesignStudio.slnx
dotnet run --project src/DesignStudio.Studio -- examples/dashboard/dashboard.qml
dotnet run --project src/DesignStudio.Player.App -- examples/dashboard/dashboard.qml
dotnet test DesignStudio.slnx
```

The editor tests run headless and save `studio-dashboard.png` to `$SCREENSHOT_DIR` (or the
test output folder). Set `AVALONIA_TELEMETRY_OPTOUT=1` to turn off Avalonia's build telemetry.

Packages: Actions > Package > Run workflow builds self-contained `design-studio` and
`design-player` apps for Windows, macOS and Linux (x64 and Arm64) as artifacts; pushing a tag
such as `v0.1.0` also drafts a GitHub release with them. Locally:

```sh
dotnet publish src/DesignStudio.Studio -c Release -r linux-x64 --self-contained -p:PublishSingleFile=true
```

## Conventions

- Central package versions in `Directory.Packages.props`, shared settings in
  `Directory.Build.props` (nullable on, warnings are errors), as Avalonia 12's own repository does.
- The document changes only through `Op`s, each of which returns its inverse; `History`
  records them, so every feature gets undo for free.
- The view models use [CommunityToolkit.Mvvm](https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/)
  source generators; views use compiled bindings (`x:DataType`).
