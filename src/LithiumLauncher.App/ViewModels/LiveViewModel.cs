using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LithiumGameplay;
using LithiumLauncher.App.Services;
using LithiumLauncher.Core.Configuration;

namespace LithiumLauncher.App.ViewModels;

public sealed partial class LiveViewModel(AppServices services, IShell shell) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible), nameof(Title), nameof(Summary), nameof(HasSummary), nameof(Status), nameof(HasStatus), nameof(CanReadMore))]
    private GameplayConfig? _config;

    public bool IsVisible => Config is not null;

    public string? Title => Config is null ? null : Config.Headline?.Title ?? Event?.Title ?? "LithiumRR is live";

    public string? Summary => Config?.Headline is { } headline ? headline.Summary : Event?.Description;

    public bool HasSummary => Summary is not null;

    public string Status => string.Join("  ·  ", DescribeStatus());

    public bool HasStatus => Status.Length > 0;

    public bool CanReadMore => MoreInfo is not null;

    private LiveEvent? Event => Config?.ActiveEvents.FirstOrDefault();

    private Uri? MoreInfo =>
        Uri.TryCreate(Config?.Headline?.MoreInfoUrl, UriKind.Absolute, out var address)
        && ServerUrlPolicy.Evaluate(services.Config.ServerUrl).Address is { } server
        && string.Equals(ServerUrlPolicy.ToOrigin(address), ServerUrlPolicy.ToOrigin(server), StringComparison.OrdinalIgnoreCase)
            ? address
            : null;

    public async Task RefreshAsync(CancellationToken cancellationToken) => Config = await services.GetGameplayConfigAsync(cancellationToken);

    [RelayCommand]
    private void ReadMore()
    {
        if (MoreInfo is { } address)
        {
            shell.OpenLink(address);
        }
    }

    [RelayCommand]
    private void CreateAccount()
    {
        if (ServerUrlPolicy.Evaluate(services.Config.ServerUrl).Address is { } server)
        {
            shell.OpenLink(new Uri(server, "www/register"));
        }
    }

    private IEnumerable<string> DescribeStatus()
    {
        if (Config is not { } config)
        {
            yield break;
        }

        if (config.DoubleTokens)
        {
            yield return "Double tokens are on";
        }

        if (config.ExtremeQuestWeekend)
        {
            yield return "Extreme quest weekend is on";
        }

        if (config.Spotlight is { } spotlight)
        {
            yield return $"Spotlight: {spotlight}";
        }

        if (config.Season is { } season)
        {
            yield return season.EndsAt is { } end
                ? $"Season {season.Id} {PlayViewModel.DescribeEnd(end - DateTimeOffset.UtcNow).ToLowerInvariant()}"
                : $"Season {season.Id}";
        }
    }
}
