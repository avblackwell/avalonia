using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DesignStudio.Scene;
using DesignStudio.Studio.ViewModels;
using DesignStudio.Studio.Views;

namespace DesignStudio.Studio.Tests;

public sealed class EasingEditorTests : IDisposable
{
    private readonly string _library = Path.Combine(Path.GetTempPath(), $"ds-curves-{Guid.NewGuid():N}.txt");

    public void Dispose() => File.Delete(_library);

    [Fact]
    public void PresetsTextAndDraggingChangeTheCurve()
    {
        var vm = new EasingEditorViewModel("Easing.OutBack");
        Assert.Equal("OutBack", vm.Preset);
        Assert.False(vm.IsBezier);
        Assert.Equal("OutBack", vm.Text);

        vm.Preset = "InOutQuad";
        Assert.Equal("InOutQuad", vm.Easing);

        vm.MakeBezierCommand.Execute(null);
        Assert.True(vm.IsBezier);
        Assert.Null(vm.Preset);
        Assert.Equal("[0.455, 0.03, 0.515, 0.955, 1, 1]", vm.Text);

        // Dragging the first handle; times stay in 0..1.
        vm.MovePoint(0, 1.4, 0.5);
        Assert.Equal([1, 0.5, 0.515, 0.955, 1, 1], vm.Curve);
        // The last point stays at (1, 1).
        vm.MovePoint(2, 0.5, 0.5);
        Assert.Equal(1, vm.Curve![4]);

        // Typed text sets the curve; bad text leaves it and says why.
        vm.Text = "[0.2, 0, 0, 1, 1, 1]";
        Assert.Equal("Bezier(0.2, 0, 0, 1, 1, 1)", vm.Easing);
        vm.Text = "Wobbly";
        Assert.NotNull(vm.Error);
        Assert.Equal("Bezier(0.2, 0, 0, 1, 1, 1)", vm.Easing);
        vm.Text = "Easing.OutBounce";
        Assert.Equal("OutBounce", vm.Easing);
        Assert.Null(vm.Error);
    }

    [Fact]
    public void PointsAreAddedOnTheCurveAndRemoved()
    {
        var vm = new EasingEditorViewModel("Bezier(0, 0, 1, 1, 1, 1)");
        vm.AddPoint(0.5);
        Assert.Equal(12, vm.Curve!.Count);
        Assert.Equal(2, vm.SelectedPoint);
        Assert.Equal(0.5, vm.ValueAt(0.5), 2);
        // Moving the new point moves its handles with it.
        var before = vm.Points();
        vm.MovePoint(2, 0.5, 0.8);
        var after = vm.Points();
        Assert.Equal(0.8, after[2].Y, 6);
        Assert.Equal(before[1].Y + 0.3, after[1].Y, 6);
        Assert.Equal(before[3].Y + 0.3, after[3].Y, 6);
        vm.SelectedPoint = 2;
        vm.RemovePointCommand.Execute(null);
        Assert.Equal(6, vm.Curve!.Count);
    }

    [Fact]
    public void CurvesAreSavedToTheLibrary()
    {
        var vm = new EasingEditorViewModel("Bezier(0.2, 0, 0, 1, 1, 1)", libraryFile: _library);
        vm.SaveName = "Snappy";
        vm.SaveToLibraryCommand.Execute(null);
        var again = new EasingEditorViewModel("Linear", libraryFile: _library);
        var saved = Assert.Single(again.Saved);
        Assert.Equal("Snappy", saved.Name);
        again.UseSavedCommand.Execute(saved);
        Assert.Equal("Bezier(0.2, 0, 0, 1, 1, 1)", again.Easing);
        string? result = "unset";
        again.Done += (_, _) => result = again.Result;
        again.ApplyCommand.Execute(null);
        Assert.Equal("Bezier(0.2, 0, 0, 1, 1, 1)", result);
    }

    private sealed class CurveDialogs(string answer) : IFileDialogs
    {
        public string? Asked;
        public Task<string?> OpenAsync() => Task.FromResult<string?>(null);
        public Task<string?> SaveAsync(string suggestedName) => Task.FromResult<string?>(null);
        public Task<Scene.Projects.ProjectSpec?> NewProjectAsync(Scene.Projects.ProjectPreset preset = default) => Task.FromResult<Scene.Projects.ProjectSpec?>(null);
        public Task<(Scene.Projects.FileTemplate Template, string Name)?> NewFileAsync() => Task.FromResult<(Scene.Projects.FileTemplate, string)?>(null);
        public Task<IReadOnlyList<string>> PickFilesAsync() => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<string?> EditEasingAsync(string easing, string title)
        {
            Asked = easing;
            return Task.FromResult<string?>(answer);
        }
    }

    [AvaloniaFact]
    public void AKeyframeTakesTheEditedCurve()
    {
        var editor = new EditorViewModel();
        var window = new MainWindow { DataContext = editor, Width = 1400, Height = 860 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var dialogs = new CurveDialogs("Bezier(0.3, 0, 0.1, 1, 1, 1)");
        editor.Dialogs = dialogs;
        editor.AddTimelineCommand.Execute(null);
        editor.Select([editor.Document.FindByName("card")!.Id]);
        editor.PropertyToKey = "x";
        editor.CurrentFrame = 0;
        editor.AddKeyframeCommand.Execute(null);
        editor.CurrentFrame = 500;
        editor.AddKeyframeCommand.Execute(null);
        editor.SelectKeyframeCommand.Execute(editor.Tracks.Single().Keys[1]);
        editor.EditKeyframeCurveCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Linear", dialogs.Asked);
        Assert.Contains("easing.bezierCurve: [0.3, 0, 0.1, 1, 1, 1]", editor.CodeText);
        Assert.Equal("Bezier(0.3, 0, 0.1, 1, 1, 1)", editor.SelectedKeyframe?.Easing);
    }

    [AvaloniaFact]
    public void TheEditorWindowDraws()
    {
        var vm = new EasingEditorViewModel("OutBack", "Easing into card.x at frame 500");
        vm.MakeBezierCommand.Execute(null);
        vm.AddPoint(0.6);
        vm.PreviewProgress = 0.35;
        var window = new EasingEditorWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
#pragma warning disable CS0618 // The default PNG encoding is what we want.
        frame!.Save(Path.Combine(Environment.GetEnvironmentVariable("SCREENSHOT_DIR") ?? AppContext.BaseDirectory, "studio-easing.png"));
#pragma warning restore CS0618
        window.Close();
    }
}
