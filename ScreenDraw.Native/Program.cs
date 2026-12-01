using Avalonia;
using ScreenDraw.Services;

namespace ScreenDraw;

internal sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (UpdateService.TryApplyPendingUpdateOnStartup())
        {
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
