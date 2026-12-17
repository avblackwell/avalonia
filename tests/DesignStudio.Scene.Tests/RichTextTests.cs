namespace DesignStudio.Scene.Tests;

public sealed class RichTextTests
{
    private static string Piece(Styled styled, TextSpan span) => styled.Text.Substring(span.Start, span.Length);

    [Fact]
    public void GuessesRichTextLikeQt()
    {
        Assert.True(RichText.MightBeRich("<b>Hi</b> there"));
        Assert.True(RichText.MightBeRich("Hi <b>there</b>"));
        Assert.True(RichText.MightBeRich("<font color=\"red\">x</font>"));
        Assert.False(RichText.MightBeRich("a &amp; b"));
        Assert.False(RichText.MightBeRich("1 < 2 > 0"));
        Assert.False(RichText.MightBeRich("<notatag>"));
        Assert.False(RichText.MightBeRich("plain\n<b>second line</b>"));
    }

    [Fact]
    public void ReadsTagsIntoSpans()
    {
        var styled = RichText.ParseHtml("Hi <b>bold <i>both</i></b> &amp; <font color='#ff0000'>red</font>");
        Assert.Equal("Hi bold both & red", styled.Text);
        Assert.Equal(3, styled.Spans.Count);
        Assert.Equal("bold ", Piece(styled, styled.Spans[0]));
        Assert.Equal(new SpanStyle(Bold: true), styled.Spans[0].Style);
        Assert.Equal("both", Piece(styled, styled.Spans[1]));
        Assert.Equal(new SpanStyle(Bold: true, Italic: true), styled.Spans[1].Style);
        Assert.Equal(Rgba.Rgb(0xff0000), styled.Spans[2].Style.Color);
    }

    [Fact]
    public void CollapsesWhitespaceBreaksLinesAndReadsStyles()
    {
        var lines = RichText.ParseHtml("<p>one\n   two</p><p>three<br>four</p>");
        Assert.Equal("one two\nthree\nfour", lines.Text);
        Assert.Empty(lines.Spans);

        var styled = RichText.ParseHtml("<span style=\"color: blue; font-weight: 700; text-decoration: underline\">x</span><s>y</s>");
        Assert.Equal("xy", styled.Text);
        Assert.Equal(new SpanStyle(Bold: true, Underline: true, Strike: false, Color: Rgba.Rgb(0x0000ff)), styled.Spans[0].Style);
        Assert.Equal(true, styled.Spans[1].Style.Strike);

        Assert.Equal("<a> AB &bogus; & x", RichText.Decode("&lt;a&gt; &#65;&#x42; &bogus; & x"));
    }

    [Fact]
    public void FormatsFollowTextFormat()
    {
        Assert.Null(RichText.Format("a &amp; b", "Text.AutoText"));
        Assert.Null(RichText.Format("<b>a</b>", "Text.PlainText"));
        Assert.Equal("a", RichText.Format("<b>a</b>", "Text.AutoText")!.Text);
        Assert.Equal("a & b", RichText.Format("a &amp; b", "Text.RichText")!.Text);

        var markdown = RichText.ParseMarkdown("# Title\n\nSome **bold** and *it* ~~x~~ 2*3");
        Assert.Equal("Title\nSome bold and it x 2*3", markdown.Text);
        Assert.Equal(["bold", "it", "x"], markdown.Spans.Select(s => Piece(markdown, s)));
    }
}
