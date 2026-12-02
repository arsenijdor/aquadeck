using System.ComponentModel;
using AquaDeck.App.Infrastructure;
using AquaDeck.App.Localization;
using Velopack;

namespace AquaDeck.App.Update;

/// <summary>
/// Стан оновлення в сайдбарі: одна кнопка «перевірити» / «оновити до X».
/// Логіка: перевірка → (якщо є нова версія) завантаження з прогресом → перезапуск.
/// </summary>
public sealed class UpdateViewModel : INotifyPropertyChanged
{
    private readonly AppUpdater? _updater;
    private UpdateInfo? _pending;
    private bool _busy;
    private string _status = string.Empty;

    public UpdateViewModel(AppUpdater? updater)
    {
        _updater = updater;
        CheckOrInstallCommand = new RelayCommand(async _ => await CheckOrInstallAsync());
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public RelayCommand CheckOrInstallCommand { get; }

    /// <summary>Оновлення можливі лише у встановленої копії (Setup), не у портативній теці.</summary>
    public bool IsSupported => _updater is { IsInstalled: true };

    public bool HasStatus => _status.Length > 0;

    public string VersionLabel => $"v{_updater?.CurrentVersion ?? AppUpdater.AppVersion}";

    public string ActionLabel => _pending is null
        ? Loc.I["update.check"]
        : string.Format(Loc.I["update.install"], _pending.TargetFullRelease.Version);

    public string Status
    {
        get => _status;
        private set
        {
            _status = value;
            Raise(nameof(Status));
            Raise(nameof(HasStatus));
        }
    }

    /// <summary>Кнопка робить одну дію: спершу перевіряє, потім ставить знайдене.</summary>
    public async Task CheckOrInstallAsync()
    {
        if (_busy) return;

        if (_updater is null || !_updater.IsInstalled)
        {
            Status = Loc.I["update.notInstalled"];
            return;
        }

        if (_pending is null)
        {
            await CheckAsync().ConfigureAwait(true);
            return;
        }

        await InstallAsync(_pending).ConfigureAwait(true);
    }

    public async Task CheckAsync()
    {
        if (_updater is null) return;

        if (!_updater.HasSource)
        {
            Status = Loc.I["update.noSource"];
            return;
        }

        _busy = true;
        Status = Loc.I["update.checking"];
        try
        {
            UpdateInfo? update = await _updater.CheckAsync().ConfigureAwait(true);
            if (update is null)
            {
                Status = Loc.I["update.latest"];
                return;
            }

            _pending = update;
            Raise(nameof(ActionLabel));
            Status = string.Format(Loc.I["update.available"], update.TargetFullRelease.Version);
        }
        catch (Exception exception)
        {
            Status = $"{Loc.I["update.failed"]}: {exception.Message}";
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task InstallAsync(UpdateInfo update)
    {
        if (_updater is null) return;

        _busy = true;
        Status = Loc.I["update.downloading"];
        try
        {
            // прогрес приходить з фонового потоку — Progress поверне його в UI-потік
            IProgress<int> progress = new Progress<int>(percent => Status = $"{Loc.I["update.downloading"]} {percent} %");
            await _updater.DownloadAsync(update, progress.Report).ConfigureAwait(true);

            Status = Loc.I["update.restarting"];
            _updater.ApplyAndRestart(update);
        }
        catch (Exception exception)
        {
            Status = $"{Loc.I["update.failed"]}: {exception.Message}";
        }
        finally
        {
            _busy = false;
        }
    }

    private void Raise(string property) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));

    /// <summary>Тексти залежать від мови — перераховуємо підписи при перемиканні.</summary>
    public void RefreshTexts()
    {
        Raise(nameof(ActionLabel));
        Raise(nameof(VersionLabel));
    }
}
