using Avalonia.Controls;
using Avalonia.Threading;

namespace LithiumLauncher.App.Views;

public sealed partial class CreateAccountView : UserControl
{
    public CreateAccountView()
    {
        InitializeComponent();
        FormPage.PropertyChanged += (_, change) =>
        {
            if (change.Property == IsVisibleProperty && FormPage.IsVisible)
            {
                Dispatcher.UIThread.Post(() => UsernameBox.Focus(), DispatcherPriority.Input);
            }
        };
    }
}
