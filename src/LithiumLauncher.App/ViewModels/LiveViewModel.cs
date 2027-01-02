using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LithiumGameplay;
using LithiumLauncher.App.Services;
using LithiumLauncher.Core.Configuration;

namespace LithiumLauncher.App.ViewModels;

public sealed partial class LiveViewModel(AppServices services, IShell shell, Action createAccount) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible), nameof(Title), nameof(Summary), nameof(HasSummary), nameof(Status), nameof(HasStatus), nameof(NewsLabel))]
    private GameplayConfig? _config;

    public bool IsVisible => Config is not null;

    public string? Title => Config is null ? null : Config.Headline?.Title ?? Event?.Title ?? "LithiumRR is live";

    public string? Summary => Config?.Headline is { } headline ? headline.Summary : Event?.Description;

    public bool HasSummary => Summary is not null;

    public string Status => string.Join("  ·  ", DescribeStatus());

    public bool HasStatus => Status.Length > 0;

    public string NewsLabel => MoreInfo is null ? "News" : "Read more";

    private LiveEvent? Event => Config?.ActiveEvents.FirstOrDefault();

    private Uri? Server => ServerUrlPolicy.Evaluate(services.Config.ServerUrl).Address;

    private Uri? MoreInfo =>
        Uri.TryCreate(Config?.Headline?.MoreInfoUrl, UriKind.Absolute, out var address)
        && Server is { } server
        && string.Equals(ServerUrlPolicy.ToOrigin(address), ServerUrlPolicy.ToOrigin(server), StringComparison.OrdinalIgnoreCase)
            ? address
            : null;

    public async Task RefreshAsync(CancellationToken cancellationToken) => Config = await services.GetGameplayConfigAsync(cancellationToken);

    [RelayCommand]
    private void OpenNews() => Open(MoreInfo, "news");

    [RelayCommand]
    private void CreateAccount() => createAccount();

    [RelayCommand]
    private void OpenRooms() => Open(null, "rooms");

    [RelayCommand]
    private void OpenLeaderboards() => Open(null, "leaderboards");

    [RelayCommand]
    private void OpenTerms() => Open(null, "www/terms");

    [RelayCommand]
    private void OpenPrivacy() => Open(null, "www/privacy");

    private void Open(Uri? address, string page)
    {
        if (Server is { } server)
        {
            shell.OpenLink(address ?? new Uri(server, page));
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
