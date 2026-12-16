namespace DesignStudio.Scene.Projects;

/// <summary>The built-in Qt Quick Controls styles.</summary>
public enum ControlStyle
{
    Basic,
    Fusion,
    Material,
    Universal,
    Imagine,
}

/// <summary>The project's Qt Quick Controls style, kept where Qt reads it: <c>Style=</c> in the <c>[Controls]</c>
/// section of <c>qtquickcontrols2.conf</c> beside the project's files.</summary>
public static class ControlStyles
{
    public const string ConfFile = "qtquickcontrols2.conf";

    public static ControlStyle? Parse(string name) =>
        Enum.GetValues<ControlStyle>().Cast<ControlStyle?>().FirstOrDefault(s => s.ToString()!.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The <c>qtquickcontrols2.conf</c> that applies to a file in <paramref name="dir"/>: the nearest one in it
    /// or its parents, up to the project folder.</summary>
    public static string? FindConf(string dir)
    {
        var folder = new DirectoryInfo(dir);
        for (var i = 0; i < 4 && folder is not null; i++, folder = folder.Parent)
        {
            var conf = Path.Combine(folder.FullName, ConfFile);
            if (File.Exists(conf))
                return conf;
            if (folder.Exists && folder.EnumerateFiles("*.qmlproject").Any())
                break;
        }
        return null;
    }

    /// <summary>The style named in a <c>qtquickcontrols2.conf</c>.</summary>
    public static ControlStyle? ReadStyle(string conf)
    {
        var inControls = false;
        foreach (var raw in conf.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('['))
                inControls = line.Equals("[Controls]", StringComparison.OrdinalIgnoreCase);
            else if (inControls && line.IndexOf('=') is var eq and > 0 && line[..eq].Trim() == "Style")
                return Parse(line[(eq + 1)..]);
        }
        return null;
    }

    /// <summary><paramref name="conf"/> with its <c>[Controls]</c> <c>Style=</c> set, keeping everything else.</summary>
    public static string WriteStyle(string conf, ControlStyle style)
    {
        var output = new List<string>();
        var inControls = false;
        var done = false;
        foreach (var line in conf.Split('\n').Select(l => l.TrimEnd('\r')).Reverse().SkipWhile(l => l.Length == 0).Reverse())
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith('['))
            {
                if (inControls && !done)
                {
                    output.Add($"Style={style}");
                    done = true;
                }
                inControls = trimmed.Equals("[Controls]", StringComparison.OrdinalIgnoreCase);
            }
            else if (inControls && trimmed.IndexOf('=') is var eq and > 0 && trimmed[..eq].Trim() == "Style")
            {
                output.Add($"Style={style}");
                done = true;
                continue;
            }
            output.Add(line);
        }
        if (!done)
        {
            if (!inControls)
            {
                if (output.Count > 0 && output[^1].Trim().Length > 0)
                    output.Add("");
                output.Add("[Controls]");
            }
            output.Add($"Style={style}");
        }
        return string.Join('\n', output) + "\n";
    }

    /// <summary>The style for a file in <paramref name="dir"/>: its conf's, else Basic.</summary>
    public static ControlStyle StyleFor(string? dir)
    {
        if (dir is null || FindConf(dir) is not { } conf)
            return ControlStyle.Basic;
        try
        {
            return ReadStyle(File.ReadAllText(conf)) ?? ControlStyle.Basic;
        }
        catch (IOException)
        {
            return ControlStyle.Basic;
        }
    }
}
