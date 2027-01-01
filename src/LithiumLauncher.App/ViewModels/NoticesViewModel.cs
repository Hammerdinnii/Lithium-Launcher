using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LithiumLauncher.App.Services;
using LithiumLauncher.Core;

namespace LithiumLauncher.App.ViewModels;

public sealed partial class NoticesViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly IShell _shell;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnnouncement))]
    private string? _announcement;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdate), nameof(IsUpdateRequired), nameof(CanDismissUpdate), nameof(CanDownloadUpdate), nameof(UpdateText), nameof(ShowUpdate))]
    private UpdateAdvice? _update;

    public NoticesViewModel(AppServices services, IShell shell, SelfUpdateViewModel updater)
    {
        _services = services;
        _shell = shell;
        Updater = updater;
        updater.PropertyChanged += (_, arguments) =>
        {
            if (arguments.PropertyName is nameof(SelfUpdateViewModel.IsBusy) or nameof(SelfUpdateViewModel.Failure))
            {
                OnPropertyChanged(nameof(ShowUpdate));
                OnPropertyChanged(nameof(CanDismissUpdate));
                OnPropertyChanged(nameof(CanDownloadUpdate));
                OnPropertyChanged(nameof(DownloadLabel));
                OfferUpdate();
            }
        };
        services.ConfigChanged += (_, _) => Refresh();
        Refresh();
    }

    public SelfUpdateViewModel Updater { get; }

    public bool HasAnnouncement => Announcement is not null;

    public bool HasUpdate => Update is not null;

    public bool ShowUpdate => HasUpdate || Updater.IsBusy || Updater.HasFailure;

    public bool IsUpdateRequired => Update is { IsRequired: true };

    public bool CanDismissUpdate => !IsUpdateRequired && !Updater.IsBusy;

    public bool CanDownloadUpdate => _services.IsPublicRelease && !Updater.IsBusy;

    public string DownloadLabel => Updater.HasFailure ? "Open Release Page" : "Manual Download / Release Notes";

    public string? UpdateText => Update is not { } update
        ? null
        : (update.IsRequired
            ? $"This launcher is too old for the LithiumRR server. You need version {update.Version}, and you have {_services.CurrentVersion}."
            : $"Version {update.Version} of the launcher is ready. You have {_services.CurrentVersion}.")
        + (_services.IsPublicRelease ? "" : " Ask the person who gave you this launcher for the new file.");

    public void Refresh()
    {
        Announcement = _services.Announcement is { } text && !_services.DismissedNotices.Contains(AnnouncementKey(text)) ? text : null;
        Update = _services.Update is { } update && (update.IsRequired || !_services.DismissedNotices.Contains(UpdateKey(update))) ? update : null;
        OfferUpdate();
    }

    private void OfferUpdate()
    {
        if (!Updater.IsBusy)
        {
            Updater.Version = Update?.Version;
        }
    }

    [RelayCommand]
    private void DismissAnnouncement()
    {
        if (Announcement is { } text)
        {
            _services.DismissedNotices.Add(AnnouncementKey(text));
            Refresh();
        }
    }

    [RelayCommand]
    private void DismissUpdate()
    {
        if (!CanDismissUpdate)
        {
            return;
        }

        Updater.ForgetFailure();
        if (Update is { } update)
        {
            _services.DismissedNotices.Add(UpdateKey(update));
            Refresh();
        }
    }

    [RelayCommand]
    private void DownloadUpdate()
    {
        if (CanDownloadUpdate)
        {
            _shell.OpenLink(new Uri($"{BuildInfo.RepositoryUrl}/releases/latest"));
        }
    }

    private static string AnnouncementKey(string text) => $"announcement:{text}";

    private static string UpdateKey(UpdateAdvice update) => $"update:{update.Version}";
}
