using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ScreenDraw.Views;

namespace ScreenDraw;

public partial class App : Application
{
    public const string AppVersion = "5.0.10";

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var canvasWindow = new CanvasOverlayWindow();
            var dockWindow = new FloatingDockWindow(canvasWindow);
            desktop.MainWindow = dockWindow;

            canvasWindow.Show();
            dockWindow.Show();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
