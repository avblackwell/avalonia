using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Tests;

public sealed class AnnotationTests
{
    private const string Screen = """
        import QtQuick

        Rectangle {
            id: root
            width: 400
            height: 300

            Rectangle {
                id: card
            }
        }

        /*##^##
        Designer {
            D{i:0;autoSize:true;globalAnnotation:"1 //;;// Review //;;// Ada //;;// Check spacing //;;// 1700000000";globalAnnotationStatus:"1"}
            D{i:1;customId:"Hero card";locked:true}
        }
        ##^##*/
        """;

    [Fact]
    public void ReadsAndWritesQtDesignStudiosAnnotations()
    {
        var doc = QmlReader.Load(Screen);
        var root = doc[doc.RootId];
        Assert.Equal(ReviewStatus.InReview, root.FileAnnotation!.Status);
        Assert.Equal(new Comment("Review", "Ada", "Check spacing", 1700000000), root.FileAnnotation.Comments.Single());
        var card = doc.FindByName("card")!;
        Assert.Equal("Hero card", card.Annotation!.Name);
        Assert.True(card.Editor.Locked);
        // Unchanged annotations leave the block as it was.
        Assert.Contains("D{i:1;customId:\"Hero card\";locked:true}", QmlWriter.Write(doc));

        // Awkward text survives: quotes, newlines, and a comment end.
        var tricky = new Annotation("Card", [new Comment("Note \"1\"", "Grace", "line one\nline two */ done", 42)]);
        doc.Apply(new Op.SetAnnotation(card.Id, tricky));
        var inverse = doc.Apply(new Op.SetFileAnnotation(new FileAnnotation([], ReviewStatus.Done)));
        var written = QmlWriter.Write(doc);
        Assert.Contains("globalAnnotationStatus:\"2\"", written);
        Assert.DoesNotContain("done\"", written.Split("##^##*/")[0].Split("/*##^##")[0]);
        var back = QmlReader.Load(written);
        Assert.Equal(tricky, back.FindByName("card")!.Annotation);
        Assert.Equal(ReviewStatus.Done, back[back.RootId].FileAnnotation!.Status);
        Assert.Empty(back[back.RootId].FileAnnotation!.Comments);

        // Clearing removes the keys; an empty annotation is none.
        doc.Apply(inverse);
        doc.Apply(new Op.SetAnnotation(card.Id, new Annotation(" ", [])));
        doc.Apply(new Op.SetFileAnnotation(null));
        Assert.Null(doc.FindByName("card")!.Annotation);
        written = QmlWriter.Write(doc);
        Assert.DoesNotContain("customId", written);
        Assert.DoesNotContain("globalAnnotation", written);
        Assert.Contains("locked:true", written);
    }

    [Fact]
    public void MalformedCommentsReadAsNone()
    {
        Assert.Empty(Annotations.CommentsFromString("2 //;;// only one"));
        Assert.Empty(Annotations.CommentsFromString("x"));
        var comments = new List<Comment> { new("a", "b", "c", 1), new("d", "e", "f", 2) };
        Assert.Equal(comments, Annotations.CommentsFromString(Annotations.CommentsToString(comments)));
    }
}
