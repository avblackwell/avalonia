using Avalonia.Headless.XUnit;
using DesignStudio.Scene.Projects;
using DesignStudio.Studio.ViewModels;

namespace DesignStudio.Studio.Tests;

public class HandoffViewTests
{
    [AvaloniaFact]
    public void TheFileMenuWritesBuildFilesForTheOpenProject()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"ds-handoff-menu-{Guid.NewGuid():N}");
        try
        {
            var editor = new EditorViewModel();
            // An untitled file is in no project.
            editor.GenerateBuildFilesCommand.Execute(null);
            Assert.StartsWith("error: The open file is not in a project", editor.Output.Last());

            var screen = Templates.CreateProject(new ProjectSpec("Demo", dir, 640, 480, ProjectPreset.Empty));
            editor.OpenPath(screen);
            editor.GenerateBuildFilesCommand.Execute(null);
            Assert.True(File.Exists(Path.Combine(dir, "Demo", "CMakeLists.txt")));
            Assert.True(File.Exists(Path.Combine(dir, "Demo", "Python", "main.py")));
            Assert.StartsWith("Generated 7 build files", editor.Output.Last());

            // The project's components still load with the content folder's CMakeLists.txt beside them.
            editor.OpenPath(screen);
            Assert.DoesNotContain(editor.Output, line => line.Contains("Unknown type", StringComparison.Ordinal));
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }
}
