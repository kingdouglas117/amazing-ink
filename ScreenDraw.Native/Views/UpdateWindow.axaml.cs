using Avalonia.Controls;
using ScreenDraw.Services;

namespace ScreenDraw.Views;

public partial class UpdateWindow : Window
{
    private readonly UpdateManifest _manifest;
    public event Func<UpdateManifest, bool, Action<string>, Task>? PerformUpdateRequested;
    public event Action<string>? DismissRequested;

    public UpdateWindow(UpdateManifest manifest)
    {
        InitializeComponent();
        _manifest = manifest;

        HeaderLabel.Text = $"🚀 Screen Draw v{manifest.Version} is Available!";
        SubLabel.Text = $"You are currently on v{App.AppVersion}. What's new:";
        NotesLabel.Text = string.IsNullOrWhiteSpace(manifest.Notes)
            ? "Bug fixes, smoother drawing performance, and new tools."
            : manifest.Notes;

        UpdateNowBtn.Click += async (_, _) => await RunUpdateAsync(applyImmediately: true);
        NextLaunchBtn.Click += async (_, _) => await RunUpdateAsync(applyImmediately: false);
        DismissBtn.Click += (_, _) =>
        {
            DismissRequested?.Invoke(_manifest.Version);
            Close();
        };
    }

    private async Task RunUpdateAsync(bool applyImmediately)
    {
        UpdateNowBtn.IsEnabled = false;
        NextLaunchBtn.IsEnabled = false;
        StatusLabel.Text = applyImmediately ? "Downloading and installing update..." : "Staging update for next launch...";

        if (PerformUpdateRequested != null)
        {
            await PerformUpdateRequested.Invoke(_manifest, applyImmediately, msg => StatusLabel.Text = msg);
        }
    }

    public void EnableButtons()
    {
        UpdateNowBtn.IsEnabled = true;
        NextLaunchBtn.IsEnabled = true;
    }
}
