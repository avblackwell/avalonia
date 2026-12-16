using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene.Projects;

namespace DesignStudio.Studio.ViewModels;

/// <summary>File > Generate Build Files: CMake build files and C++ and Python entry points for the open project,
/// reported in Output. Port of the workspace's <c>generate_build_files</c>.</summary>
public sealed partial class EditorViewModel
{
    [RelayCommand]
    private void GenerateBuildFiles()
    {
        string text;
        var error = false;
        if (FilePath is null || Handoff.FindProject(FilePath) is not { } project)
        {
            text = "The open file is not in a project: no .qmlproject in its folder or above.";
            error = true;
        }
        else
        {
            try
            {
                text = Handoff.Write(project).Summary();
            }
            catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                text = e.Message;
                error = true;
            }
        }
        Output.Add(error ? $"error: {text}" : text);
        Status = text;
        if (error)
            ShowView("Output");
    }
}
