using DesignStudio.Scene;

namespace DesignStudio.Scene.Tests;

public class LogicTests
{
    [Theory]
    [InlineData("panel.open()")]
    [InlineData("label.text = input.text")]
    [InlineData("root.state = \"expanded\"")]
    [InlineData("box.x = 120")]
    [InlineData("box.color = \"red\"")]
    [InlineData("console.log(\"Hello \\\"you\\\"\")")]
    public void ActionsReadAndWriteTheSameCode(string code)
    {
        var action = HandlerAction.Parse(code);
        Assert.NotNull(action);
        Assert.Equal(code, action.ToJs());
    }

    [Fact]
    public void ActionsAreTheRightKind()
    {
        Assert.Equal(new HandlerAction.CallFunction("panel", "open"), HandlerAction.Parse("panel.open();"));
        Assert.Equal(new HandlerAction.Assign("label", "text", "input", "text"), HandlerAction.Parse("label.text = input.text"));
        Assert.Equal(new HandlerAction.ChangeState("root", "expanded"), HandlerAction.Parse("root.state = 'expanded'"));
        Assert.Equal(new HandlerAction.SetProperty("box", "visible", "false"), HandlerAction.Parse("box.visible = false"));
        Assert.Null(HandlerAction.Parse("if (a) b()"));
        Assert.Null(HandlerAction.Parse("x === 3"));
        Assert.Null(HandlerAction.Parse("doThing(1, 2)"));
    }

    [Fact]
    public void StatementsWithConditionsRoundTrip()
    {
        var statement = new HandlerStatement(
            [new Comparison(true, "slider.value", Compare.Greater, "50"), new Comparison(false, "root.state", Compare.Equal, "\"big\"")],
            new HandlerAction.ChangeState("root", "big"), new HandlerAction.PrintMessage("small"));
        var code = statement.ToJs();
        Assert.Equal("if (slider.value > 50 || root.state === \"big\") {\n    root.state = \"big\"\n} else {\n    console.log(\"small\")\n}", code);
        Assert.Equal(statement, HandlerStatement.Parse(code));
        Assert.Equal(statement with { Otherwise = null }, HandlerStatement.Parse("if (slider.value > 50 || root.state == \"big\") root.state = \"big\""));
        Assert.Equal(new HandlerStatement(new HandlerAction.CallFunction("a", "b")), HandlerStatement.Parse("{ a.b() }"));
        Assert.Null(HandlerStatement.Parse("a.b()\nc.d()"));
        Assert.Null(HandlerStatement.Parse("if (f(x) > 1) a.b()"));
    }
}
