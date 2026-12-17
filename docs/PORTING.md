# Porting the GPUI editor to Avalonia

The Rust editor ([avblackwell/gpui](https://github.com/avblackwell/gpui)) has four crates and
about 86,000 lines. This repository ports it in the same shape, a layer at a time, keeping
the rule that each layer below the UI has no UI dependency.

## How the pieces map

| Rust | C# | Notes |
| --- | --- | --- |
| `scene::SceneDocument`, `Item`, `State` | `DesignStudio.Scene.SceneDocument`, `Item`, `State` | A flat arena keyed by `ItemId`. Ids loaded from a file derive from QML ids with the same UUID v5 namespace as the Rust code. |
| `scene::Op`, `Applied`, `Transaction` | `Op` records, `SceneDocument.Apply` / `ApplyAll` | Each op returns its inverse; `ApplyAll` is all or nothing. |
| `scene::History`, `Gesture` | `History<TMeta>`, `Gesture<TMeta>` | Same coalescing window (500 ms) and saved-position tracking. |
| `scene::qml::syntax` | `Qml/Syntax.cs` (`QmlParser`) | A line-for-line port of the structural parser: JavaScript is kept as text. |
| `scene::qml::read` / `write` | `QmlReader` / `QmlWriter` | See "Saving" below. |
| `scene::TypeRegistry` | `TypeRegistry` | Types as data; the Properties view is generated from them. |
| `scene::eval` (expr, layout) | `Eval/SceneLayout` + `DesignStudio.Runtime` | Bindings are evaluated by Jint instead of a hand-written evaluator, so any JavaScript works. |
| `runtime` (Boa) | `DesignStudio.Runtime` (Jint) | `ScriptRuntime` for bindings, `PlaySession` for Play mode. `prelude.js` holds QML's helpers. |
| `player` (render, paint) | `DesignStudio.Player` (`SceneView`, `Painter`) | Avalonia `DrawingContext` instead of GPUI's painter. |
| `studio` (workspace, panels) | `DesignStudio.Studio` | MVVM: `EditorViewModel` holds the document and history; views bind to it. |

## Done

- Scene model, ops with inverses, undo/redo with coalescing and gestures, save point / dirty.
- QML parser (header, objects, members, groups, arrays, comments, strings, templates, regexes),
  reader (ids, literals by property kind, groups, custom properties, root states with
  `PropertyChanges`, `extend`, `when` and the default state) and writer.
- Layout: anchors (fill, centerIn, edges, centers, margins, offsets), Row, Column, Flow, Grid,
  RowLayout, ColumnLayout (fill and preferred sizes), implicit sizes of text, images and controls.
- Bindings in Jint with every item reachable by id, the file's root in scope, binding loops and
  errors reported instead of thrown.
- Drawing: Rectangle (radius, border, gradients), Text and Label (font, wrap, alignment), Image
  (fill modes), Window, and the Basic style's Button, CheckBox, Switch, Slider, ProgressBar and
  TextField; opacity, rotation, clip, z order.
- Editor: Navigator, Components, 2D canvas (select, move, resize, hover, zoom), Properties,
  Code (two-way), States, Output, Play mode, menus and shortcuts, open and save, all docked
  with Dock.Avalonia.
- Designer block: hidden and locked items saved as `D{i:N;locked:true}` / `invisible:true`,
  other keys kept.
- Design Player app.

## Next, in order

1. **Finish format-preserving save.** Unchanged objects are written exactly as read, and a
   changed object keeps its member order, comments and blank lines (`Qml/Slots.cs`). Still to
   port from `qml/write.rs`: members written together on one line (`width: 160; height: 90`)
   and trailing `// comments` in a changed object, and the Designer block
   (`D{i:N;locked:true}`) for hidden, locked and annotated items.
2. **Workspaces.** Every view now docks with [Dock.Avalonia](https://github.com/wieslawsoltes/Dock)
   12.2: drag a tab to another group, beside one, or out to float. Workspaces
   (`Services/Workspaces.cs`, `Views/DockLayouts.cs` for `dock/workspaces.rs`): the built-in
   Design, Animation, Code and Basic layouts and the user's own, kept in `workspaces.json`, with
   the layout saved into the current workspace on switching and closing; save as new, reset,
   delete, and a Workspace Manager (`ViewModels/WorkspaceManagerViewModel.cs`) that renames,
   duplicates, exports and imports them. View > Workspace > Lock Layout stops views being dragged, floated, pinned, closed or resized.
3. **Transitions, Timeline and Curves.** Done: Qt's easing curves (`Easing.cs`), reading
   transitions (`TransitionSpec`: from, to, reversible, Parallel/Sequential/Pause, Number, Color,
   Property and Rotation animations), playing them in Play mode, and a read-only Transitions
   view. Keyframe timelines (`Scene/Timelines.cs` for `scene::timeline` and `qml/timeline.rs`):
   `Timeline`, `KeyframeGroup`, `Keyframe` (easing types and bezier curves) and
   `TimelineAnimation` read from the file and written back as Qt Design Studio writes them, as
   one `ReplacePreserved` op per edit; states that hold a frame or run an animation
   (`State.Kept`); the canvas showing a frame; a Timeline view (add and remove timelines, key a
   property, Record mode for typed values and drags, easing per keyframe, frame range); and Play
   mode running animations, `onFinished` states, `currentFrame` bindings and
   `timeline.currentFrame`/`anim.start()` from code. Editing transitions: add, delete, from/to,
   reversible, and each bar's delay, duration and easing, writing unchanged transitions back as
   read and edited ones in Qt Design Studio's form (`TransitionSpec.WriteMember`). The easing editor
   (`EasingEditorViewModel`, `Controls/EasingGraph.cs` for `easing_editor.rs`): presets, multi-segment
   Bezier curves with draggable points and handles, text, preview and a saved-curve library, for
   keyframes and transition bars (written as `easing.bezierCurve`). Dragging keyframes to
   other frames and transition bars and their ends is done too, and so is the Curves view
   (`EditorViewModel.Curves.cs`, `Controls/CurvesGraph.cs` for `panels/curves.rs`): shown and
   locked curves, dragging keyframes and spline handles, Linear/Spline, adding and deleting.
4. **Connections.** Done: a Connections view with the selected item's signal handlers (add,
   edit, remove), bindings and custom properties (`property real speed: 1.5`), and
   `Connections { target: ...; function onClicked() { ... } }` objects (`SignalConnections.cs`):
   read, written back as read or in Qt Design Studio's form when edited, listed for the selected
   item, added, edited (target, handlers) and removed, and run in Play mode when their target
   signals. The action builder (`Scene/Logic.cs` for `scene::logic`, `Views/HandlerEditor.axaml`): Call
   Function, Assign, Change State, Set Property and Print Message, with IF/AND/OR conditions and
   ELSE, for handlers and Connections objects alike, is done too.
5. **Play mode beyond clicks**: hover, Timers, press/move/release, drag targets, sliders,
   keys and focus, text input, popups (Popup, Dialog, Menu, Drawer, tool tips;
   `Scene/Popups.cs` for `scene/src/qml/popups.rs`), Behaviors (`Scene/Behaviors.cs`) and wheel
   scrolling with `onWheel`, and standalone animations (`Scene/Animations.cs`,
   `NumberAnimation on x`, `start()`, `running` bindings) clicks in views' delegates and ListModels that code changes, Loader and StackView are done, and so are
   StackView's page transitions and flicking by drag (`Runtime/PlaySession.Flick.cs`), which the
   Rust editor does not have yet (`player/play.rs`, `runtime/instances.rs`, `runtime/motion.rs`).
6. **Projects**: New Project presets, New File templates, `.qmlproject`, project components and
   the Assets view, `qmldir` modules and singletons such as `Constants` are done
   (`Scene/Projects`, `Scene/Components.cs`). The Welcome page and recent projects are
   done too, and so are Move to Component, Go into Component and Extract Component
   (`Scene/ComponentExtraction.cs`). Placeholder data from `dummydata/` is done (`Scene/Projects/Placeholders.cs`), and so is
   simulated data (`Runtime/Simulation.cs` for `simulation.rs`): singletons and placeholder
   objects with timers, functions, handlers or imported scripts run on a clock the ▶ Data
   button drives. Design tokens and the Design Tokens view are done
   (`Scene/Projects/DesignTokens.cs`), and so is importing Figma variables (`Scene/Projects/TokenImport.cs` for `token_import.rs`).
   Translations and the Translations view are done (`Scene/Projects/Translations.cs`).
   Clicks inside component instances in Play mode, with signals the component's root emits
   reaching the instance's handlers (`Runtime/PlaySession.Instances.cs`), are done too, and so are CMake modules (a `qt_add_qml_module` with no qmldir yet, and a CMake
   `project()` folder as the project root; `Scene/Projects/Modules.cs`) and File > Generate Build Files
   (`Scene/Projects/Handoff.cs` for `handoff.rs`): CMake files and C++ and Python entry points.
7. **More types and styles**: Qt Quick Controls in the five styles are done
   (`Player/ControlPainter.cs`, `Scene/Eval/ControlMetrics.cs`), and so are the Studio
   Components shapes (`Scene/StudioShapes.cs`) and ListView / GridView / Repeater with their
   models and delegates (`Scene/Views.cs`), Flickable, and popups kept as code until opened
   (`Scene/Popups.cs`). PathView with its `path` (`Scene/ViewPath.cs`), TextInput, TextEdit,
   AnimatedImage (GIF frames, `Player/GifDecoder.cs`) and BorderImage are done too, and so is
   dragging PathView path points on the canvas (`ViewModels/EditorViewModel.PathView.cs`). Logic helpers are done
   (`Scene/LogicHelpers.cs`, `logic_helper.rs`), and so are the list model editor and rich
   text (`Scene/RichText.cs`, `rich_text.rs`).
   The editor's clipboard (`Scene/Fragments.cs`), the color picker (Avalonia's `ColorView`) and
   the gradient editor (`Scene/Gradients.cs`, `Controls/GradientBar.cs` for
   `gradient_editor.rs`) are done, and so are snapping (`Scene/Snapping.cs` for `snap.rs`) and
   align and distribute (`Scene/Eval/Arrange.cs`, from `layout_commands.rs`), the rotation
   handle, and the anchors editor (`Scene/Eval/AnchorEditing.cs`). Preferences (`settings.rs`,
   `preferences.rs`) are done, with the interface scale, and so is snapping with anchors (`EditorViewModel.AnchorSnappedMove`).
   The List Model editor (`Scene/ListModels.cs`, `list_model_editor.rs`) and annotations
   (`Scene/Annotations.cs`, `annotation_editor.rs`) are done.
   `MultiEffect` is a known type, as in `multi_effect.rs`; unlike the Rust editor, the canvas
   draws an approximation of it (`Painter.DrawMultiEffect`).
8. **Issues view** is done (`Scene/Diagnostics.cs`). **Packaging** is done
   (`.github/workflows/package.yml`: self-contained single-file apps for Windows, macOS and
   Linux, x64 and Arm64, and a draft release on `v*` tags). The **QML debugger** (`debugger/`) is done as
   `Runtime/ScriptDebugger.cs`: the Rust editor drives Qt's runtime over its debug protocol;
   here handlers and functions are compiled at their lines in the file and Jint's stepping
   stops at breakpoints, with the editor waiting in a nested message loop while paused. The
   **Performance view** (`profiler.rs`) times the canvas's own frames (`Services/Profiler.cs`,
   `Controls/FrameChart.cs`) instead of Qt's scene graph log.

## Decisions

- **.NET 10 and Avalonia 12.2.** Avalonia 12 targets .NET 10 and compiles bindings by default.
- **Jint instead of a port of Boa.** Jint is a mature JavaScript interpreter for .NET; with it,
  bindings get full JavaScript, so `scene::eval::expr` did not need porting.
- **Fluent2 theme, dark by default**, as the Avalonia 12 templates use.
- **Unknown members are kept as text on their item** (`Item.Preserved`), and each item remembers
  the order its members were read in (`Item.Slots`), instead of the Rust editor's source map.
