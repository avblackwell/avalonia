using DesignStudio.Scene.Eval;
using DesignStudio.Scene.Projects;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene.Tests;

public sealed class TranslationTests
{
    [Fact]
    public void QsTrCallsAreReadAndWritten()
    {
        Assert.Equal(("Hello", false), Translations.ParseTranslatable("qsTr(\"Hello\")"));
        Assert.Equal(("menu.open", true), Translations.ParseTranslatable("qsTrId('menu.open')"));
        Assert.Equal(("Say \"hi\"\n", false), Translations.ParseTranslatable(Translations.Wrap("Say \"hi\"\n")));
        Assert.Equal(("Welcome, %1", false), Translations.ParseTranslatable("qsTr(\"Welcome, %1\").arg(name)"));
        Assert.Null(Translations.ParseTranslatable("\"Hello\""));
        Assert.Null(Translations.ParseTranslatable("qsTr(name)"));

        var doc = QmlReader.Load("import QtQuick\n\nItem {\n    Text { id: a; text: qsTr(\"Hello\") }\n    Text { id: b; text: \"plain\" }\n    Text { id: c; text: qsTrId(\"bye\") }\n}\n");
        Assert.Equal(["Hello", "bye"], Translations.Translatables(doc).Select(t => t.Key));
    }

    [Fact]
    public void JsonMatchesQtDesignStudiosFormat()
    {
        var set = Translations.FromJson("""
            {
              "languages": ["fi"],
              "translatables": [
                { "trId": "Hello", "translations": [ { "language": "fi", "translation": "Hei" }, { "language": "de", "translation": "Hallo" } ] }
              ]
            }
            """);
        Assert.Equal(["fi", "de"], set.Languages);
        Assert.Equal("Hallo", set.Get("Hello", "de"));
        var again = Translations.FromJson(set.ToJson());
        Assert.True(again.SameAs(set));
        Assert.Contains("\"trId\": \"Hello\"", set.ToJson());
        Assert.DoesNotContain("Hello", set.ToJson(["Other"]));

        var other = new Translations();
        other.AddLanguage("sv");
        other.Set("Hello", "fi", "Moi");
        set.Merge(other);
        Assert.Equal("Moi", set.Get("Hello", "fi"));
        Assert.Contains("sv", set.Languages);
        set.RemoveLanguage("fi");
        Assert.Null(set.Get("Hello", "fi"));
        Assert.False(set.AddLanguage("not a code"));
        Assert.Throws<InvalidOperationException>(() => Translations.FromJson("[1, 2]"));
    }

    [Fact]
    public void QtFilesAndTestsCoverEachString()
    {
        var set = new Translations();
        set.AddLanguage("fi");
        set.AddLanguage("de");
        set.Set("Hello", "fi", "Hei");
        set.Set("Hello", "de", "Hallo");
        set.Set("Settings", "fi", "Asetukset ja paljon muuta tekstiä");
        var doc = QmlReader.Load("import QtQuick\n\nItem {\n    width: 400\n    height: 200\n    Text { id: hello; text: qsTr(\"Hello\") }\n    Text { id: settings; width: 60; text: qsTr(\"Settings\") }\n    Text { id: id; text: qsTrId(\"menu.quit\") }\n}\n");
        var strings = Translations.Translatables(doc);

        var ts = set.TsFile("fi", [("Screen01", strings)]);
        Assert.Contains("<TS version=\"2.1\" language=\"fi\">", ts);
        Assert.Contains("<source>Hello</source>\n        <translation>Hei</translation>", ts);
        Assert.Contains("<message id=\"menu.quit\">", ts);
        Assert.Contains("<translation type=\"unfinished\"></translation>", ts);

        var qm = set.QmFile("fi", [("Screen01", strings)]);
        Assert.Equal(0x3C, qm[0]);
        Assert.Equal(0xa7, qm[16]);
        // Each translated string once, as UTF-16 big-endian.
        Assert.Contains(System.Text.Encoding.BigEndianUnicode.GetBytes("Hei"), Chunks(qm, 6));
        Assert.Equal(1u, Translations.ElfHash([]));

        var results = set.Test(new SceneLayout(doc)).ToDictionary(r => doc[r.String.Item].Name, r => r.Result);
        Assert.Equal(TranslationResult.Success, results["hello"]);
        Assert.Equal(TranslationResult.Missing, results["settings"]);
        Assert.Equal(TranslationResult.Missing, results["id"]);
        set.Set("Settings", "de", "Einstellungen");
        Assert.Equal(TranslationResult.Exceeds, set.Test(new SceneLayout(doc)).Single(r => r.String.Key == "Settings").Result);
        Assert.Contains("\"errorType\": \"Exceeds\"", Translations.ReportJson(doc, set.Test(new SceneLayout(doc))));
    }

    private static IEnumerable<byte[]> Chunks(byte[] bytes, int length)
    {
        for (var i = 0; i + length <= bytes.Length; i++)
            yield return bytes[i..(i + length)];
    }
}
