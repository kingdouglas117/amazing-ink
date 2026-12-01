using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace ScreenDraw.Views;

public partial class EmojiPickerWindow : Window
{
    public static readonly string[] DefaultEmojis =
    [
        "😀", "😂", "😍", "🤔", "🤯", "😎", "🥳", "😢",
        "😡", "👀", "🙌", "👏", "👍", "👎", "🔥", "💯",
        "✅", "❌", "⭐", "⚡", "💡", "❗", "❓", "🎯",
        "📌", "🚀", "❤️", "🎉", "⚠️", "🏆", "💬", "👉"
    ];

    public event Action<string>? EmojiSelected;
    public event Action? PickerClosed;

    public EmojiPickerWindow()
    {
        InitializeComponent();

        var emojiFont = OperatingSystem.IsWindows() ? "Segoe UI Emoji"
            : OperatingSystem.IsMacOS() ? "Apple Color Emoji"
            : "Noto Color Emoji";

        foreach (var em in DefaultEmojis)
        {
            var btn = new Button
            {
                Content = em,
                Width = 36,
                Height = 36,
                Margin = new Avalonia.Thickness(2),
                Padding = new Avalonia.Thickness(0),
                FontSize = 18,
                FontFamily = new FontFamily(emojiFont)
            };
            var captured = em;
            btn.Click += (_, _) => PickEmoji(captured);
            EmojiGrid.Children.Add(btn);
        }

        UseBtn.Click += (_, _) => PickCustom();
        CustomInput.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                PickCustom();
                e.Handled = true;
            }
        };

        Closing += (_, e) =>
        {
            e.Cancel = true;
            Hide();
            PickerClosed?.Invoke();
        };
    }

    private void PickEmoji(string emoji)
    {
        Hide();
        EmojiSelected?.Invoke(emoji);
    }

    private void PickCustom()
    {
        var txt = (CustomInput.Text ?? "").Trim();
        if (!string.IsNullOrEmpty(txt))
        {
            CustomInput.Text = "";
            PickEmoji(txt);
        }
    }
}
