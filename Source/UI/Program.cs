using Avalonia;
using Avalonia.Wayland;
using System;
namespace SekaniUI;

public static class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    public static int Start(string[] args, string? initialPath = null)
    {
        App.InitialPath = initialPath;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new X11PlatformOptions
            {
                //Fixes deformed completion popups on xwayland
                OverlayPopups = true
            })
#if DEBUG
            .WithDeveloperTools()
#endif
            // .UseWayland()
            .WithInterFont();
}
