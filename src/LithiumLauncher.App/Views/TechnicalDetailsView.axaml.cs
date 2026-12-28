using Avalonia;
using Avalonia.Controls;

namespace LithiumLauncher.App.Views;

public sealed partial class TechnicalDetailsView : UserControl
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<TechnicalDetailsView, string?>(nameof(Text));

    public TechnicalDetailsView() => InitializeComponent();

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }
}
