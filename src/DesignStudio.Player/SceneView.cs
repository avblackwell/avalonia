using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using DesignStudio.Runtime;
using DesignStudio.Scene;
using DesignStudio.Scene.Eval;

namespace DesignStudio.Player;

/// <summary>Shows a scene document as Qt Quick would draw it, scaled by <see cref="Zoom"/>.</summary>
public class SceneView : Control
{
    public static readonly StyledProperty<SceneDocument?> DocumentProperty =
        AvaloniaProperty.Register<SceneView, SceneDocument?>(nameof(Document));

    public static readonly StyledProperty<StateId?> StateProperty =
        AvaloniaProperty.Register<SceneView, StateId?>(nameof(State));

    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<SceneView, double>(nameof(Zoom), 1.0);

    public static readonly StyledProperty<string?> BaseDirectoryProperty =
        AvaloniaProperty.Register<SceneView, string?>(nameof(BaseDirectory));

    public static readonly StyledProperty<PlaySession?> SessionProperty =
        AvaloniaProperty.Register<SceneView, PlaySession?>(nameof(Session));

    public static readonly StyledProperty<DesignStudio.Scene.Projects.ControlStyle> ControlStyleProperty =
        AvaloniaProperty.Register<SceneView, DesignStudio.Scene.Projects.ControlStyle>(nameof(ControlStyle));

    public static readonly StyledProperty<TimelinePosition?> TimelineProperty =
        AvaloniaProperty.Register<SceneView, TimelinePosition?>(nameof(Timeline));

    /// <summary>A timeline and frame to show, as the Timeline view does while editing keyframes.</summary>
    public TimelinePosition? Timeline
    {
        get => GetValue(TimelineProperty);
        set => SetValue(TimelineProperty, value);
    }

    /// <summary>The Qt Quick Controls style controls are drawn in.</summary>
    public DesignStudio.Scene.Projects.ControlStyle ControlStyle
    {
        get => GetValue(ControlStyleProperty);
        set => SetValue(ControlStyleProperty, value);
    }

    private SceneLayout? _layout;
    private PlaySession? _subscribedSession;
    private SceneDocument? _subscribed;

    static SceneView()
    {
        AffectsMeasure<SceneView>(DocumentProperty, StateProperty, ZoomProperty, TimelineProperty);
        AffectsRender<SceneView>(DocumentProperty, StateProperty, ZoomProperty, ControlStyleProperty, TimelineProperty);
    }

    public SceneView()
    {
        ClipToBounds = true;
        Focusable = true;
    }

    public SceneDocument? Document
    {
        get => GetValue(DocumentProperty);
        set => SetValue(DocumentProperty, value);
    }

    /// <summary>The state shown. Null is the document's default state.</summary>
    public StateId? State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>Whether a null <see cref="State"/> shows the document's default state (the player)
    /// rather than the base state (the editor).</summary>
    public bool NullStateIsDefault { get; set; } = true;

    /// <summary>A running design: when set, it decides what shows and clicks go to it.</summary>
    public PlaySession? Session
    {
        get => GetValue(SessionProperty);
        set => SetValue(SessionProperty, value);
    }

    public double Zoom
    {
        get => GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    /// <summary>The folder image paths are relative to.</summary>
    public string? BaseDirectory
    {
        get => GetValue(BaseDirectoryProperty);
        set => SetValue(BaseDirectoryProperty, value);
    }

    public ScriptRuntime Runtime { get; } = new();
    public ImageCache Images { get; } = new();

    /// <summary>The current layout: values and geometry as shown.</summary>
    public SceneLayout? Layout
    {
        get
        {
            if (Session is { } session)
                return session.Layout;
            if (_layout is null && Document is { } doc)
            {
                Images.BaseDirectory = BaseDirectory ?? Environment.CurrentDirectory;
                _layout = new SceneLayout(doc, State ?? (NullStateIsDefault ? doc.DefaultState : null), Runtime, new AvaloniaMetrics(Images))
                {
                    TimelineFrame = Timeline is { } shown ? (shown.Timeline, shown.Frame) : null,
                };
                LayoutChanged?.Invoke(this, EventArgs.Empty);
            }
            return _layout;
        }
    }

    /// <summary>Raised when a new layout is built, after a document change.</summary>
    public event EventHandler? LayoutChanged;

    /// <summary>Forgets the layout so the next draw evaluates everything again.</summary>
    public void Refresh()
    {
        _layout = null;
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DocumentProperty)
        {
            if (_subscribed is not null)
                _subscribed.Changed -= OnDocumentChanged;
            _subscribed = Document;
            if (_subscribed is not null)
                _subscribed.Changed += OnDocumentChanged;
        }
        if (change.Property == SessionProperty)
        {
            if (_subscribedSession is not null)
                _subscribedSession.Changed -= OnDocumentChanged;
            _subscribedSession = Session;
            if (_subscribedSession is not null)
                _subscribedSession.Changed += OnDocumentChanged;
            Refresh();
            if (Session is { NeedsClock: true } && !_ticking)
                StartClock();
        }
        if (change.Property == BaseDirectoryProperty)
            Images.Clear();
        if (change.Property == DocumentProperty || change.Property == StateProperty || change.Property == BaseDirectoryProperty || change.Property == TimelineProperty)
            Refresh();
    }

    private void OnDocumentChanged(object? sender, EventArgs e)
    {
        Refresh();
        if (Session is { NeedsClock: true } && !_ticking)
            StartClock();
    }

    private bool _ticking;

    /// <summary>Advances a running design's animations once a frame until they finish.</summary>
    private void StartClock()
    {
        _ticking = true;
        var last = System.Diagnostics.Stopwatch.GetTimestamp();
        Avalonia.Threading.DispatcherTimer.Run(() =>
        {
            if (Session is not { NeedsClock: true } session)
            {
                _ticking = false;
                return false;
            }
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            if (Paused(session))
            {
                last = now;
                return true;
            }
            session.Advance(System.Diagnostics.Stopwatch.GetElapsedTime(last, now).TotalMilliseconds);
            _updateMs += System.Diagnostics.Stopwatch.GetElapsedTime(now).TotalMilliseconds;
            last = now;
            return true;
        }, TimeSpan.FromMilliseconds(16));
    }

    /// <summary>The scene's size at 100%.</summary>
    public Size SceneSize => Layout is { } l ? new Size(l.Geometry(l.Document.RootId).Width, l.Geometry(l.Document.RootId).Height) : default;

    protected override Size MeasureOverride(Size availableSize) => SceneSize * Zoom;

    /// <summary>Raised after each frame is drawn while <see cref="TimeFrames"/> is on, with where its time went.</summary>
    public event EventHandler<FrameTiming>? FrameTimed;

    /// <summary>Whether frames are timed for the Performance view.</summary>
    public bool TimeFrames { get; set; }

    private double _updateMs;

    public override void Render(DrawingContext context)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        var runtime = Session?.Runtime ?? Runtime;
        var scriptBefore = runtime.ScriptTime;
        if (Layout is not { } layout)
            return;
        using (context.PushTransform(Matrix.CreateScale(Zoom, Zoom)))
        {
            new Painter(layout, Images) { Style = ControlStyle }.Draw(context);
            RenderOverlay(context, layout);
        }
        if (TimeFrames)
        {
            var total = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var script = Math.Min(total, (runtime.ScriptTime - scriptBefore).TotalMilliseconds);
            FrameTimed?.Invoke(this, new FrameTiming(_updateMs, script, total - script));
        }
        _updateMs = 0;
    }

    /// <summary>Draws on top of the scene, in scene coordinates. The editor draws its selection here.</summary>
    protected virtual void RenderOverlay(DrawingContext context, SceneLayout layout)
    {
    }

    /// <summary>A new running session for the document, drawing text and images as this view does.</summary>
    /// <param name="runtime">The runtime its code runs in, such as one under the debugger.</param>
    public PlaySession StartSession(SceneDocument doc, ScriptRuntime? runtime = null)
    {
        Images.BaseDirectory = BaseDirectory ?? Environment.CurrentDirectory;
        return new PlaySession(doc, new AvaloniaMetrics(Images), runtime);
    }

    /// <summary>Whether the design's code is stopped in the debugger: input and the clock wait until it goes on.</summary>
    private static bool Paused(PlaySession session) => session.Runtime.Debugger?.IsPaused == true;

    protected override void OnPointerPressed(Avalonia.Input.PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Session is { } session && !Paused(session) && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            var p = ToScene(e.GetPosition(this));
            if (session.Press(p.X, p.Y))
            {
                e.Pointer.Capture(this);
                e.Handled = true;
            }
            Focus();
        }
    }

    protected override void OnPointerWheelChanged(Avalonia.Input.PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Session is { } session && !Paused(session))
        {
            var p = ToScene(e.GetPosition(this));
            // Qt counts a wheel notch as 120 eighths of a degree.
            if (session.Wheel(p.X, p.Y, e.Delta.X * 120, e.Delta.Y * 120))
                e.Handled = true;
        }
    }

    protected override void OnPointerMoved(Avalonia.Input.PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Session is { } session && !Paused(session))
        {
            var p = ToScene(e.GetPosition(this));
            session.Move(p.X, p.Y);
        }
    }

    protected override void OnPointerReleased(Avalonia.Input.PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (Session is { } session && !Paused(session))
        {
            var p = ToScene(e.GetPosition(this));
            session.Release(p.X, p.Y);
            e.Pointer.Capture(null);
        }
    }

    protected override void OnPointerExited(Avalonia.Input.PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Session?.Hover(double.NaN, double.NaN);
    }

    protected override void OnKeyDown(Avalonia.Input.KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // Keys that type text arrive again as text input; the rest go to the design here.
        if (Session is { } session && !Paused(session) && QtKey(e.Key) is { } key)
            e.Handled = session.KeyDown(key, null);
    }

    protected override void OnTextInput(Avalonia.Input.TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (Session is { } session && !Paused(session) && !string.IsNullOrEmpty(e.Text))
            e.Handled = session.KeyDown(char.ToUpperInvariant(e.Text[0]), e.Text);
    }

    /// <summary>Qt's code for a key that types no text, or null.</summary>
    public static int? QtKey(Avalonia.Input.Key key) => key switch
    {
        Avalonia.Input.Key.Escape => PlaySession.QtKeys.Escape,
        Avalonia.Input.Key.Tab => PlaySession.QtKeys.Tab,
        Avalonia.Input.Key.Back => PlaySession.QtKeys.Backspace,
        Avalonia.Input.Key.Return => PlaySession.QtKeys.Return,
        Avalonia.Input.Key.Delete => PlaySession.QtKeys.Delete,
        Avalonia.Input.Key.Left => PlaySession.QtKeys.Left,
        Avalonia.Input.Key.Up => PlaySession.QtKeys.Up,
        Avalonia.Input.Key.Right => PlaySession.QtKeys.Right,
        Avalonia.Input.Key.Down => PlaySession.QtKeys.Down,
        _ => null,
    };

    /// <summary>Converts a point in this control to scene coordinates.</summary>
    public Point ToScene(Point point) => new(point.X / Zoom, point.Y / Zoom);
}

/// <summary>Where a frame's time went, in milliseconds: advancing the running design's clock, running bindings and
/// handlers, and drawing.</summary>
public sealed record FrameTiming(double UpdateMs, double ScriptMs, double DrawMs)
{
    public double TotalMs => UpdateMs + ScriptMs + DrawMs;
}
