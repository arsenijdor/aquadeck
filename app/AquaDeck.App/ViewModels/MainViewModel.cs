using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Threading;
using AquaDeck.App.Infrastructure;
using AquaDeck.App.Localization;
using AquaDeck.App.Update;
using AquaDeck.Core.Aqa;
using AquaDeck.Core.Catalog;
using AquaDeck.Core.Demo;
using AquaDeck.Core.Devices;
using AquaDeck.Core.Models;
using AquaDeck.Core.Net;

namespace AquaDeck.App.ViewModels;

/// <summary>Модель головного вікна: секції, каталог, потік підключення, історія відправок, мова.</summary>
public sealed class MainViewModel : INotifyPropertyChanged
{
    private const int CatalogSection = 0;
    private const int CreatorSection = 1;
    private const int ConnectSection = 2;

    private readonly UploadHistory _historyStore = new();
    private int _section = CatalogSection;
    private DeviceRecord? _device;

    public MainViewModel(DeviceRecord? demoDevice = null)
    {
        Animations = new ObservableCollection<AnimationCardViewModel>(
            DemoLibrary.CreateAll().Select(animation => new AnimationCardViewModel(animation, SelectCard)));

        // анімації, які користувач зберіг креатором — додаємо в каталог одразу після демо
        LoadSavedAnimations();

        Creator = new CreatorViewModel();
        Creator.Saved += item => Animations.Insert(0, CreateSavedCard(item));

        // якщо плата вже прив'язана до цього ПК — показуємо це одразу.
        // demoDevice підставляє макет: у --shot не можна тягнути справжній IP і MAC.
        _device = demoDevice ?? new DeviceStore().Load();

        foreach (HistoryEntry entry in _historyStore.Load())
        {
            History.Add(new HistoryItemViewModel(entry));
        }

        Update = CreateUpdateViewModel();

        Connect = new ConnectViewModel();
        Connect.RequestedBack += () => SetSection(CatalogSection);
        Connect.Paired += record =>
        {
            _device = record;
            RefreshDevice();
        };
        Connect.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ConnectViewModel.CurrentStage) or nameof(ConnectViewModel.Board))
            {
                RefreshDevice();
            }
        };

        ShowConnectCommand = new RelayCommand(() =>
        {
            SetSection(ConnectSection);
            Connect.StartSearch();
        });

        SendCommand = new RelayCommand(async parameter =>
        {
            if (parameter is AnimationCardViewModel card)
            {
                await SendAsync(card);
            }
        });

        Loc.I.PropertyChanged += (_, _) =>
        {
            RefreshDevice();
            Update.RefreshTexts();
        };

        // Один таймер на все вікно: раніше в кожної картки був свій (16 мс), і це
        // навантажувало диспетчер. Рухаємо прев'ю лише коли каталог на екрані.
        // 30 мс, а не 33: системний крок таймера ~15,6 мс, і 33 перетворюються на 47 (21 к/с),
        // а 30 — на 31 (32 к/с). Сценам і кадрам це не заважає: обидві беруть час із годинника.
        _ticker = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(30),
        };
        _ticker.Tick += (_, _) =>
        {
            if (!IsCatalog) return;
            foreach (AnimationCardViewModel card in Animations)
            {
                card.Advance();
            }
        };
        _ticker.Start();
    }

    private readonly DispatcherTimer _ticker;

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<AnimationCardViewModel> Animations { get; }

    public ObservableCollection<HistoryItemViewModel> History { get; } = new();

    public ConnectViewModel Connect { get; }

    /// <summary>Креатор: полотно, кадри, збереження в каталог.</summary>
    public CreatorViewModel Creator { get; }

    /// <summary>Кнопка «перевірити / оновити» в сайдбарі.</summary>
    public UpdateViewModel Update { get; }

    public RelayCommand ShowConnectCommand { get; }

    public RelayCommand SendCommand { get; }

    public bool HistoryEmpty => History.Count == 0;

    public string DeviceLabel => _device is { Ip.Length: > 0 }
        ? $"{_device.Ip} · {_device.Mac}"
        : Connect.Board is not null
            ? $"{Connect.Board.Port} · {Connect.Board.Firmware}"
            : Loc.I["device.none"];

    public bool HasBoard => _device is not null || Connect.Board is not null;

    public bool IsCatalog
    {
        get => _section == CatalogSection;
        set
        {
            if (value) SetSection(CatalogSection);
            else Raise(nameof(IsCatalog));
        }
    }

    public bool IsCreator
    {
        get => _section == CreatorSection;
        set
        {
            if (value) SetSection(CreatorSection);
            else Raise(nameof(IsCreator));
        }
    }

    public bool IsConnect
    {
        get => _section == ConnectSection;
        set
        {
            if (value) SetSection(ConnectSection);
            else Raise(nameof(IsConnect));
        }
    }

    public bool IsEnglish
    {
        get => Loc.I.IsEnglish;
        set
        {
            if (!value) return;
            Loc.I.SetLang("en");
            RaiseLanguage();
        }
    }

    public bool IsUkrainian
    {
        get => Loc.I.IsUkrainian;
        set
        {
            if (!value) return;
            Loc.I.SetLang("uk");
            RaiseLanguage();
        }
    }

    /// <summary>Розкриваємо лише одну картку за раз.</summary>
    private void SelectCard(AnimationCardViewModel card)
    {
        foreach (AnimationCardViewModel other in Animations)
        {
            if (!ReferenceEquals(other, card)) other.IsSelected = false;
        }

        card.IsSelected = !card.IsSelected;
    }

    private async Task SendAsync(AnimationCardViewModel card)
    {
        DeviceRecord? device = new DeviceStore().Load();
        if (device is null)
        {
            Record(card, false, Loc.I["catalog.send.noDevice"]);
            return;
        }

        card.SetSendStatus(Loc.I["catalog.send.uploading"], false);

        try
        {
            // Адреса плати могла змінитися (роутер видав інший IP). Запитуємо по черзі
            // збережений хост, IP із прив'язки та ім'я aquadeck.local — хто відповість, той і наш.
            string? host = await DeviceAddress.ResolveAsync(device);
            if (host is null)
            {
                Record(card, false, Loc.I["catalog.send.offline"]);
                return;
            }

            if (!string.Equals(host, device.Host, StringComparison.OrdinalIgnoreCase))
            {
                device.Host = host;
                new DeviceStore().Save(device);
            }

            using var http = new DeviceHttp(TimeSpan.FromSeconds(90));
            string message;

            if (card.Animation.IsScene)
            {
                // сцену рахує сама плата: відправляємо лише її назву
                await http.PlaySceneAsync(host, device.Key, card.Animation.SceneId);
                message = Loc.I["catalog.send.scene"];
            }
            else
            {
                byte[] blob = AnimationBlob.Encode(card.Animation);
                int frames = await http.UploadAnimationAsync(host, device.Key, blob);
                message = $"{Loc.I["catalog.send.done"]} · {frames} {Loc.I["meta.frames"]}";
            }

            _device = device;
            RefreshDevice();
            Record(card, true, message);
        }
        catch (Exception exception)
        {
            Record(card, false, $"{Loc.I["catalog.send.failed"]}: {exception.Message}");
        }
    }

    private void Record(AnimationCardViewModel card, bool ok, string message)
    {
        card.SetSendStatus(message, !ok);

        List<HistoryEntry> entries = _historyStore.Add(new HistoryEntry
        {
            WhenUtc = DateTime.UtcNow,
            TitleKey = card.TitleKey,
            Title = card.Title,
            Ok = ok,
            Detail = message,
        });

        // старі рядки не перезбираємо: новий в'їжджає згори й плавно проявляється,
        // решта лишаються на місці (інакше список миготів би цілком).
        // У файлі історія обрізається до 50 записів, тому зайві прибираємо й на екрані.
        while (History.Count >= entries.Count)
        {
            History.RemoveAt(History.Count - 1);
        }

        History.Insert(0, new HistoryItemViewModel(entries[0]));

        Raise(nameof(HistoryEmpty));
    }

    /// <summary>
    /// Оновлення створюємо лише коли є джерело: без нього кнопка покаже пояснення,
    /// а не «мовчазну» помилку. Конструктор Velopack може кинути виняток у портативній
    /// теці — тоді просто лишаємось без оновлень.
    /// </summary>
    private static UpdateViewModel CreateUpdateViewModel()
    {
        try
        {
            return new UpdateViewModel(new AppUpdater(AppUpdater.ResolveSource()));
        }
        catch (Exception)
        {
            return new UpdateViewModel(null);
        }
    }

    private void SetSection(int section)
    {
        if (_section != section)
        {
            if (_section == CreatorSection) Creator.Leave();
            _section = section;
            Raise(nameof(IsCatalog));
            Raise(nameof(IsCreator));
            Raise(nameof(IsConnect));
        }
    }

    /// <summary>Свої анімації з диска — як звичайні картки каталогу.</summary>
    private void LoadSavedAnimations()
    {
        foreach (CatalogItem item in new CatalogStore().Load())
        {
            Animations.Add(CreateSavedCard(item));
        }
    }

    private AnimationCardViewModel CreateSavedCard(CatalogItem item)
    {
        var animation = new AnimationInfo
        {
            Id = item.Entry.File,
            TitleKey = "anim.user",
            Title = item.Entry.Title,
            Author = "you",
            Frames = item.Frames,
            DurationsMs = Enumerable.Repeat(item.Entry.FrameMs, item.Frames.Count).ToArray(),
        };

        return new AnimationCardViewModel(animation, SelectCard);
    }

    private void RefreshDevice()
    {
        Raise(nameof(DeviceLabel));
        Raise(nameof(HasBoard));
    }

    private void RaiseLanguage()
    {
        Raise(nameof(IsEnglish));
        Raise(nameof(IsUkrainian));
        RefreshDevice();
    }

    private void Raise(string property) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
