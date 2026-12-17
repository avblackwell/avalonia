using DesignStudio.Scene;
using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Projects;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public sealed class SimulationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"ds-sim-{Guid.NewGuid():N}");

    public SimulationTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static SceneDocument Open(string path) => QmlReader.Load(File.ReadAllText(path), Modules.FileTypes(path, TypeRegistry.Builtin));

    private string Write(string relative, string text)
    {
        var path = Path.Combine(_dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void ASingletonsTimerRunsAnImportedScript()
    {
        Write("Demo.qmlproject", "import QmlProject\n\nProject {\n    importPaths: [ \"imports\" ]\n}\n");
        Write("imports/Data/qmldir", "module Data\nsingleton Values 1.0 Values.qml\n");
        Write("imports/Data/simulation.js", "function speedTimer() {\n    Values.speed = (Values.speed + 1) % 200\n}\n");
        Write("imports/Data/Values.qml", """
            pragma Singleton
            import QtQuick
            import "simulation.js" as JS

            QtObject {
                id: values
                property real speed: 0
                property string label: speed + " km/h"
                property Timer speedTimer: Timer {
                    running: true
                    repeat: true
                    interval: 10
                    onTriggered: JS.speedTimer()
                }
            }
            """);
        var path = Write("content/Screen01.ui.qml", "import QtQuick\nimport Data\n\nRectangle {\n    width: 400\n    height: 300\n\n    Text {\n        id: readout\n        text: Values.label\n    }\n}\n");
        var doc = Open(path);
        var runtime = new ScriptRuntime();
        string Readout() => new SceneLayout(doc, null, runtime).Text(doc.FindByName("readout")!.Id, "text");
        Assert.Equal("0 km/h", Readout());

        var sim = Simulation.For(doc.Types)!;
        Assert.True(sim.HasTimers);
        Assert.Equal(["Values"], sim.Objects);
        // Three frames of 33 ms: the 10 ms timer fires 9 times.
        for (var i = 0; i < 3; i++)
            sim.Advance(33);
        Assert.Empty(sim.Errors);
        Assert.Contains(("speed", "9"), sim.Values("Values"));
        doc.Types.Singletons = sim.Singletons;
        Assert.Equal("9 km/h", Readout());
        // 9 ms were left over: 5 more fire it once, and 1 more does nothing.
        Assert.True(sim.Advance(5));
        Assert.False(sim.Advance(1));
    }

    [Fact]
    public void PlaceholderObjectsRunHandlersFunctionsAndSignals()
    {
        Write("dummydata/clock.qml", """
            import QtQuick

            QtObject {
                property int ticks: 0
                property int doubled: ticks * 2
                property string state: "idle"
                property var log: []
                signal lap(int n)
                function tick() { ticks++ }
                onTicksChanged: if (ticks === 3) lap(ticks)
                onLap: (n) => { state = "lap " + n; log = log.concat([n]) }
                Component.onCompleted: state = "ready"
                Timer {
                    id: timer
                    interval: 100
                    running: true
                    repeat: true
                    triggeredOnStart: true
                    onTriggered: { tick(); if (ticks >= 5) timer.stop() }
                }
            }
            """);
        Write("dummydata/plain.qml", "import QtQuick\n\nQtObject {\n    property int size: 4\n}\n");
        var path = Write("Screen.qml", "import QtQuick\n\nRectangle {\n    width: clock.doubled\n    height: plain.size\n}\n");
        var doc = Open(path);
        var sim = Simulation.For(doc.Types)!;
        Assert.Equal(["clock"], sim.Objects);
        // Completed, and the timer fired once as it started.
        Assert.Contains(("state", "\"ready\""), sim.Values("clock"));
        Assert.Contains(("ticks", "1"), sim.Values("clock"));
        Assert.True(sim.Advance(250));
        Assert.Contains(("ticks", "3"), sim.Values("clock"));
        Assert.Contains(("state", "\"lap 3\""), sim.Values("clock"));
        Assert.Contains(("log", "[3]"), sim.Values("clock"));
        sim.Advance(1000);
        Assert.Contains(("ticks", "5"), sim.Values("clock"));
        Assert.Contains(("doubled", "10"), sim.Values("clock"));
        Assert.Empty(sim.Errors);
        doc.Types.Placeholders = sim.Placeholders;
        var layout = new SceneLayout(doc, null, new ScriptRuntime());
        Assert.Equal(new Rect(0, 0, 10, 4), layout.Geometry(doc.RootId));
    }

    [Fact]
    public void StaticDataNeedsNoSimulation()
    {
        Write("dummydata/plain.qml", "import QtQuick\n\nQtObject {\n    property int size: 4\n}\n");
        var path = Write("Screen.qml", "import QtQuick\n\nRectangle {\n    width: plain.size\n}\n");
        Assert.Null(Simulation.For(Open(path).Types));
    }
}
