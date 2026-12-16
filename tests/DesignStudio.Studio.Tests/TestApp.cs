using Avalonia;
using Avalonia.Headless;

[assembly: AvaloniaTestApplication(typeof(DesignStudio.Studio.Tests.TestApp))]

namespace DesignStudio.Studio.Tests;

/// <summary>Runs the editor headless, drawing with Skia so tests can take screenshots.</summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .WithInterFont();
}
