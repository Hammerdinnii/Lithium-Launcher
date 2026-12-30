using Avalonia.Controls;
using Avalonia.Threading;

namespace LithiumLauncher.App.Views;

public sealed partial class SteamPromptView : UserControl
{
    public SteamPromptView()
    {
        InitializeComponent();
        FocusWhenShown(CredentialsPage, AccountNameBox);
        FocusWhenShown(CodePage, GuardCodeBox);
    }

    private static void FocusWhenShown(Control page, TextBox box) => page.PropertyChanged += (_, change) =>
    {
        if (change.Property == IsVisibleProperty && page.IsVisible)
        {
            Dispatcher.UIThread.Post(() => box.Focus(), DispatcherPriority.Input);
        }
    };
}
