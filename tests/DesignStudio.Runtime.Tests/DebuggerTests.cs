using DesignStudio.Scene;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Runtime.Tests;

public class DebuggerTests
{
    private const string Design = """
        import QtQuick

        Rectangle {
            id: root
            width: 200
            height: 200
            property int count: 0

            function bump(by) {
                var next = count + by
                count = next
            }

            MouseArea {
                anchors.fill: parent
                onClicked: {
                    var step = 2
                    root.bump(step)
                    console.log("count", root.count)
                }
            }
        }
        """;

    private static int LineOf(string text) => Design.Split('\n').ToList().FindIndex(l => l.Contains(text)) + 1;

    [Fact]
    public void BreakpointsPauseHandlersWithTheirStackAndVariables()
    {
        var doc = QmlReader.Load(Design);
        var debugger = new ScriptDebugger { Text = Design };
        // The code starts on the handler's line, with its first statement on the next.
        Assert.Equal(LineOf("onClicked"), debugger.LineOf("\n    var step = 2\n    root.bump(step)"));
        debugger.SetBreakpoint(LineOf("var step = 2"), true);
        var pauses = new List<DebugPause>();
        var actions = new Queue<DebugAction>([DebugAction.StepOver, DebugAction.StepInto, DebugAction.StepOut, DebugAction.Continue]);
        var evaluated = new List<string>();
        debugger.Paused = pause =>
        {
            pauses.Add(pause);
            evaluated.Add(pause.Evaluate("count * 10"));
            if (pauses.Count == 1)
                evaluated.Add(pause.Evaluate("(function () { throw new Error('boom') })()"));
            return actions.Dequeue();
        };
        var session = new PlaySession(doc, runtime: new ScriptRuntime(debugger));
        session.Click(100, 100);
        Assert.DoesNotContain(session.Runtime.Output, m => m.Level == "error");

        var trace = string.Join(" / ", pauses.Select(p => $"{p.Line} {p.Function} [{string.Join(",", p.Stack)}] [{string.Join(",", p.Locals)}]"));
        Assert.True(pauses.Count == 4, trace);
        Assert.Equal(
            [LineOf("var step = 2"), LineOf("root.bump(step)"), LineOf("var next = count + by"), LineOf("console.log")],
            pauses.Select(p => p.Line));
        Assert.Empty(actions);
        // In bump, its argument and the handler below it on the stack.
        var inBump = pauses[2];
        Assert.Equal("bump", inBump.Function);
        Assert.Equal(["bump", "(handler)"], inBump.Stack.Select(f => f.Function));
        Assert.Equal(LineOf("root.bump(step)"), inBump.Stack[1].Line);
        Assert.Contains(new DebugVariable("by", "2"), inBump.Locals);
        Assert.Contains(new DebugVariable("step", "2"), pauses[1].Locals);
        Assert.Equal("0", evaluated[0]);
        Assert.StartsWith("Error: ", evaluated[1]);
        Assert.Contains("boom", evaluated[1]);
        Assert.Equal(["0", "0", "20"], evaluated.Skip(2));
        // Once it runs on, there is nothing to evaluate in.
        Assert.StartsWith("Error: ", pauses[0].Evaluate("count"));
        Assert.Equal(2.0, session.Layout.Get(doc.RootId, "count"));
        Assert.Contains(session.Runtime.Output, m => m.Text == "count 2");

        // Detached, it runs on.
        debugger.Paused = _ => DebugAction.Detach;
        session.Click(100, 100);
        session.Click(100, 100);
        Assert.True(debugger.Detached);
        Assert.Equal(6.0, session.Layout.Get(doc.RootId, "count"));
    }
}
