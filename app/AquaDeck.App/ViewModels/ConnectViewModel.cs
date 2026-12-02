using System.Collections.ObjectModel;
using System.IO;
using System.ComponentModel;
using AquaDeck.App.Infrastructure;
using AquaDeck.App.Localization;
using AquaDeck.Core.Devices;
using AquaDeck.Core.Flashing;
using AquaDeck.Core.Net;

namespace AquaDeck.App.ViewModels;

/// <summary>
/// Потік «Підключення плати»: знайти саме нашу плату → підтвердити прошивку →
/// прошити → налаштувати WiFi → прив'язати ключ до цього ПК.
/// </summary>
public sealed class ConnectViewModel : INotifyPropertyChanged
{
    public enum Stage
    {
        Idle,
        Searching,
        NotFound,
        Found,
        Confirming,
        Flashing,
        WifiScanning,
        WifiChoice,
        WifiConnecting,
        WifiDone,
        Done,
        Error,
    }

    private readonly IReadOnlyDictionary<string, FirmwareBundle> _bundles;
    private readonly Flasher? _flasher;
    private readonly DeviceStore _store;
    private readonly Func<BoardInfo?> _findBoard;
    private readonly Func<string, BoardInfo?> _probePort;
    private readonly Func<string, IBoardSession> _openSession;
    private readonly Func<string, string, Task<PairCheck>> _checkPairing;
    private readonly string? _pairingLogPath;

    private FirmwareBundle? _firmware;
    private string _profileId = BoardProfiles.Default.Id;

    private Stage _stage = Stage.Idle;
    private BoardInfo? _board;
    private WifiNetwork? _selectedNetwork;
    private int _percent;
    private string _password = string.Empty;
    private string _status = string.Empty;
    private string _wifiError = string.Empty;
    private string _logTail = string.Empty;
    private string _errorText = string.Empty;
    private string _ipAddress = string.Empty;
    private string _keyPreview = string.Empty;
    private string _verifyText = string.Empty;
    private bool _verifyOk;

    public ConnectViewModel(
        FirmwareBundle? firmware = null,
        Flasher? flasher = null,
        DeviceStore? store = null,
        Func<BoardInfo?>? boardFinder = null,
        Func<string, BoardInfo?>? portProbe = null,
        Func<string, IBoardSession>? sessionFactory = null,
        Func<string, string, Task<PairCheck>>? pairingChecker = null,
        string? pairingLogPath = null)
    {
        _bundles = firmware is null
            ? BoardProfiles.LoadBundles()
            : new Dictionary<string, FirmwareBundle> { [BoardProfiles.Default.Id] = firmware };
        _firmware = firmware ?? _bundles.GetValueOrDefault(_profileId);
        _flasher = flasher ?? Flasher.TryCreate();
        _store = store ?? new DeviceStore();

        // плату вже шили цим застосунком — тримаємось того ж профілю екрана
        DeviceRecord? known = _store.Load();
        if (known is not null && _bundles.TryGetValue(known.Profile, out FirmwareBundle? savedBundle))
        {
            _profileId = known.Profile;
            _firmware = savedBundle;
        }
        _findBoard = boardFinder ?? (() => BoardLink.FindBoard());
        _probePort = portProbe ?? (port => BoardLink.Probe(port));
        _openSession = sessionFactory ?? (port => new BoardLink(port));
        _checkPairing = pairingChecker ?? CheckPairingOverHttpAsync;
        _pairingLogPath = pairingLogPath;

        SearchCommand = new RelayCommand(async _ => await SearchAsync());
        ContinueCommand = new RelayCommand(async _ => await ScanWifiAsync());
        FlashCommand = new RelayCommand(_ => SetStage(Stage.Confirming));
        ConfirmCommand = new RelayCommand(async _ => await FlashAsync());
        CancelCommand = new RelayCommand(_ => SetStage(Stage.Found));
        ScanWifiCommand = new RelayCommand(async _ => await ScanWifiAsync());
        ConnectWifiCommand = new RelayCommand(async _ => await ConnectWifiAsync());
        BackCommand = new RelayCommand(() => RequestedBack?.Invoke());
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Користувач попросив повернутися до каталогу.</summary>
    public event Action? RequestedBack;

    /// <summary>Плату прошито, підключено й прив'язано до цього ПК.</summary>
    public event Action<DeviceRecord>? Paired;

    public RelayCommand SearchCommand { get; }

    public RelayCommand FlashCommand { get; }

    public RelayCommand ConfirmCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand ContinueCommand { get; }

    public RelayCommand ScanWifiCommand { get; }

    public RelayCommand ConnectWifiCommand { get; }

    public RelayCommand BackCommand { get; }

    public ObservableCollection<WifiNetwork> Networks { get; } = new();

    public BoardInfo? Board => _board;

    public WifiNetwork? SelectedNetwork
    {
        get => _selectedNetwork;
        set
        {
            _selectedNetwork = value;
            Raise(nameof(SelectedNetwork));
            Raise(nameof(NeedsPassword));
            Raise(nameof(CanConnect));
        }
    }

    public string Password
    {
        get => _password;
        set
        {
            _password = value;
            Raise(nameof(CanConnect));
        }
    }

    public bool NeedsPassword => _selectedNetwork is { IsOpen: false };

    public bool CanConnect => _stage == Stage.WifiChoice
                              && _selectedNetwork is not null
                              && (!NeedsPassword || _password.Length > 0);

    public string IpAddress
    {
        get => _ipAddress;
        private set
        {
            _ipAddress = value;
            Raise(nameof(IpAddress));
        }
    }

    public string KeyPreview
    {
        get => _keyPreview;
        private set
        {
            _keyPreview = value;
            Raise(nameof(KeyPreview));
        }
    }

    /// <summary>Результат самоперевірки: ключ приймається, без ключа — 403.</summary>
    public string VerifyText
    {
        get => _verifyText;
        private set
        {
            _verifyText = value;
            Raise(nameof(VerifyText));
        }
    }

    public bool VerifyOk
    {
        get => _verifyOk;
        private set
        {
            _verifyOk = value;
            Raise(nameof(VerifyOk));
        }
    }

    // ---------- видимість для XAML ----------

    public bool IsIdle => _stage is Stage.Idle;

    public bool IsSearching => _stage == Stage.Searching;

    public bool IsNotFound => _stage == Stage.NotFound;

    public bool IsFound => _stage == Stage.Found;

    public bool IsConfirming => _stage == Stage.Confirming;

    public bool IsFlashing => _stage == Stage.Flashing;

    public bool IsError => _stage == Stage.Error;

    /// <summary>На платі вже актуальна прошивка — прошивати не потрібно.</summary>
    public bool IsFirmwareLatest => _board is not null && _firmware is not null
                                    && AquaDeck.Core.Flashing.FirmwareVersion.IsAtLeast(_board.Firmware, _firmware.Version);

    /// <summary>Прошивка на платі старіша за ту, що в застосунку.</summary>
    public bool IsFirmwareOutdated => _board is not null && _firmware is not null && !IsFirmwareLatest;

    public bool IsWifiStep => _stage is Stage.WifiScanning or Stage.WifiChoice or Stage.WifiConnecting;

    public bool IsWifiScanning => _stage == Stage.WifiScanning;

    public bool IsWifiChoice => _stage == Stage.WifiChoice;

    public bool IsWifiConnecting => _stage == Stage.WifiConnecting;

    public bool IsWifiDone => _stage == Stage.WifiDone;

    /// <summary>Кнопки «далі» і «перешити» — лише на кроці знайденої плати.</summary>
    public bool ShowsFirmwareActions => _stage is Stage.Found or Stage.Confirming;

    public bool ShowsContinueWifi => ShowsFirmwareActions && IsFirmwareLatest;

    public bool ShowsFlashOffer => ShowsFirmwareActions && IsFirmwareOutdated;

    /// <summary>На екрані «плата онлайн» статус не потрібен: та сама думка вже в картці нижче.</summary>
    public bool ShowsBoardStatus => _stage is not Stage.WifiDone;

    public bool ShowsSearchButton => _stage is Stage.Idle or Stage.NotFound or Stage.Error;

    /// <summary>Профілі, для яких у застосунку є упакована прошивка.</summary>
    public bool HasProfileSh1106 => _bundles.ContainsKey("sh1106");

    public bool HasProfileSsd1306 => _bundles.ContainsKey("ssd1306");

    /// <summary>Обраний профіль екрана. Чипи в картці плати перемикають саме його.</summary>
    public bool IsProfileSh1106
    {
        get => _profileId == "sh1106";
        set
        {
            if (value) SelectProfile("sh1106");
        }
    }

    public bool IsProfileSsd1306
    {
        get => _profileId == "ssd1306";
        set
        {
            if (value) SelectProfile("ssd1306");
        }
    }

    public BoardProfile SelectedProfile => BoardProfiles.ById(_profileId);

    private void SelectProfile(string id)
    {
        if (_profileId == id || !_bundles.ContainsKey(id)) return;

        _profileId = id;
        _firmware = _bundles.GetValueOrDefault(id);
        foreach (string name in new[]
                 {
                     nameof(IsProfileSh1106), nameof(IsProfileSsd1306), nameof(SelectedProfile),
                     nameof(FirmwareVersion), nameof(IsFirmwareLatest), nameof(IsFirmwareOutdated),
                     nameof(ShowsContinueWifi), nameof(ShowsFlashOffer),
                 })
        {
            Raise(name);
        }
    }

    // ---------- тексти ----------

    public string BoardTitle => _board is null
        ? Loc.I["connect.notfound.short"]
        : $"{Loc.I["connect.found"]} · {_board.Port}";

    public string BoardDetails => _board is null
        ? string.Empty
        : $"fw {_board.Firmware} · MAC {_board.Mac}";

    public string FirmwareVersion => _firmware is null
        ? Loc.I["connect.firmware.missing"]
        : $"deck {_firmware.Version} · {SelectedProfile.Display}";

    public string FlasherStatus => _flasher is null
        ? Loc.I["connect.esptool.missing"]
        : string.Empty;

    /// <summary>
    /// esptool не знайдено — без нього прошивання не піде. Показуємо лише коли це
    /// справжня проблема: рядок «esptool знайдено» людині нічого не дає.
    /// </summary>
    public bool HasFlasherProblem => _flasher is null;

    public string Status
    {
        get => _status;
        private set
        {
            _status = value;
            Raise(nameof(Status));
        }
    }

    public string WifiError
    {
        get => _wifiError;
        private set
        {
            _wifiError = value;
            Raise(nameof(WifiError));
            Raise(nameof(HasWifiError));
        }
    }

    public bool HasWifiError => _wifiError.Length > 0;

    public int Percent
    {
        get => _percent;
        private set
        {
            _percent = value;
            Raise(nameof(Percent));
        }
    }

    public string LogTail
    {
        get => _logTail;
        private set
        {
            _logTail = value;
            Raise(nameof(LogTail));
        }
    }

    public string ErrorText
    {
        get => _errorText;
        private set
        {
            _errorText = value;
            Raise(nameof(ErrorText));
        }
    }

    /// <summary>Викликається під час входу на екран: одразу шукаємо плату.</summary>
    public void StartSearch()
    {
        if (_stage is Stage.Idle or Stage.NotFound or Stage.Error)
        {
            _ = SearchAsync();
        }
    }

    // ---------- кроки ----------

    private async Task SearchAsync()
    {
        SetStage(Stage.Searching);
        Status = Loc.I["connect.searching"];
        _board = null;
        Raise(nameof(Board));

        BoardInfo? found = await Task.Run(() =>
        {
            try
            {
                return _findBoard();
            }
            catch (Exception)
            {
                return null;
            }
        }).ConfigureAwait(true);

        if (found is null)
        {
            SetStage(Stage.NotFound);
            Status = Loc.I["connect.notfound.hint"];
            return;
        }

        _board = found;
        Raise(nameof(Board));
        Raise(nameof(BoardTitle));
        Raise(nameof(BoardDetails));
        Status = IsFirmwareLatest ? Loc.I["connect.upToDate.hint"] : Loc.I["connect.found.hint"];
        VisitFound();
    }

    private async Task FlashAsync()
    {
        if (_board is null || _firmware is null || _flasher is null)
        {
            ErrorText = Loc.I["connect.firmware.missing"];
            SetStage(Stage.Error);
            return;
        }

        SetStage(Stage.Flashing);
        Status = Loc.I["connect.flashing"];
        Percent = 0;
        LogTail = string.Empty;

        var progress = new Progress<FlashProgress>(p =>
        {
            Percent = p.Percent;
            LogTail = p.Message;
        });

        FlashResult result = await _flasher
            .FlashAsync(_board.Port, _firmware.BinPath, progress, _ => { })
            .ConfigureAwait(true);

        if (!result.Ok)
        {
            ErrorText = result.Message;
            SetStage(Stage.Error);
            return;
        }

        // плата перезавантажується — даємо їй піднятися й перевіряємо, що вона відповідає
        Status = Loc.I["connect.verifying"];
        await Task.Delay(2000).ConfigureAwait(true);

        BoardInfo? after = await Task.Run(() => _probePort(_board.Port)).ConfigureAwait(true);
        if (after is null)
        {
            ErrorText = Loc.I["connect.verify.failed"];
            SetStage(Stage.Error);
            return;
        }

        _board = after;
        Raise(nameof(Board));
        Raise(nameof(BoardTitle));
        Raise(nameof(BoardDetails));
        Percent = 100;

        // наступний крок за сценарієм — WiFi
        await ScanWifiAsync().ConfigureAwait(true);
    }

    private async Task ScanWifiAsync()
    {
        if (_board is null)
        {
            SetStage(Stage.Error);
            ErrorText = Loc.I["connect.notfound.short"];
            return;
        }

        SetStage(Stage.WifiScanning);
        WifiError = string.Empty;
        Status = Loc.I["connect.wifi.scanning"];

        List<WifiNetwork> found = await Task.Run(() =>
        {
            try
            {
                using var link = _openSession(_board.Port);
                return link.ScanWifi();
            }
            catch (Exception)
            {
                return new List<WifiNetwork>();
            }
        }).ConfigureAwait(true);

        Networks.Clear();
        foreach (WifiNetwork network in found) Networks.Add(network);

        SelectedNetwork = Networks.FirstOrDefault();
        SetStage(Stage.WifiChoice);
        Status = found.Count > 0
            ? Loc.I["connect.wifi.choose"]
            : Loc.I["connect.wifi.empty"];
    }

    private async Task ConnectWifiAsync()
    {
        if (_board is null || _selectedNetwork is null) return;

        SetStage(Stage.WifiConnecting);
        WifiError = string.Empty;
        Status = Loc.I["connect.wifi.connecting"];

        string ssid = _selectedNetwork.Ssid;
        string password = _selectedNetwork.IsOpen ? string.Empty : _password;
        string port = _board.Port;

        ConnectResult? ip = await Task.Run(() =>
        {
            try
            {
                using var link = _openSession(port);
                return link.Connect(ssid, password);
            }
            catch (Exception)
            {
                return ConnectResult.Failure(ConnectResult.NoAnswer);
            }
        }).ConfigureAwait(true);

        if (ip is null || !ip.Ok)
        {
            SetStage(Stage.WifiChoice);
            WifiError = DescribeConnectError(ip?.ErrorCode ?? ConnectResult.NoAnswer);
            Status = Loc.I["connect.wifi.choose"];
            return;
        }

        // ключ прив'язки: той ПК, який прошивав плату, отримує доступ по WiFi
        string key = Guid.NewGuid().ToString("N");
        bool paired = await Task.Run(() =>
        {
            try
            {
                using var link = _openSession(port);
                return link.Pair(key);
            }
            catch (Exception)
            {
                return false;
            }
        }).ConfigureAwait(true);

        if (!paired)
        {
            SetStage(Stage.WifiChoice);
            WifiError = Loc.I["connect.wifi.pairfailed"];
            Status = Loc.I["connect.wifi.choose"];
            return;
        }

        string address = ip.Ip!;
        var record = new DeviceRecord
        {
            Mac = _board.Mac,
            Port = port,
            Ip = address,
            Host = address,   // відомо, що звідси плата відповідає; далі підхопиться aquadeck.local
            Ssid = ssid,
            Key = key,
            Firmware = _board.Firmware,
            Profile = _profileId,
            PairedAt = DateTime.UtcNow,
        };
        _store.Save(record);

        IpAddress = address;
        KeyPreview = record.KeyPreview;
        Status = Loc.I["connect.wifi.done"];
        VerifyText = Loc.I["connect.verify.pending"];
        SetStage(Stage.WifiDone);
        Paired?.Invoke(record);

        // самоперевірка: плата має пускати з нашим ключем і відмовляти без нього
        PairCheck check = await _checkPairing(address, key).ConfigureAwait(true);
        VerifyOk = check.Passed;
        VerifyText = check.Passed ? Loc.I["connect.verify.ok"] : Loc.I["connect.verify.bad"];
        AppendPairingLog(record, check);
    }

    // ---------- службове ----------

    /// <summary>Код wl_status_t від плати → зрозуміла людині причина.</summary>
    private static string DescribeConnectError(int code) => code switch
    {
        1 => Loc.I["connect.wifi.err.nossid"],     // WL_NO_SSID_AVAIL
        4 => Loc.I["connect.wifi.err.failed"],     // WL_CONNECT_FAILED
        6 => Loc.I["connect.wifi.err.password"],   // WL_WRONG_PASSWORD
        7 => Loc.I["connect.wifi.err.timeout"],    // WL_DISCONNECTED
        _ => Loc.I["connect.wifi.err.silent"],
    };

    private static async Task<PairCheck> CheckPairingOverHttpAsync(string ip, string key)
    {
        using var http = new DeviceHttp();
        return await http.CheckPairingAsync(ip, key).ConfigureAwait(false);
    }

    /// <summary>Пише результат самоперевірки в %APPDATA%\AquaDeck\logs\pairing.log.</summary>
    private void AppendPairingLog(DeviceRecord record, PairCheck check)
    {
        try
        {
            string file = _pairingLogPath ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "AquaDeck", "logs", "pairing.log");
            string? directory = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            string line = string.Join(
                ' ',
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                $"ip={record.Ip}",
                $"mac={record.Mac}",
                $"ssid={record.Ssid}",
                $"withKey={check.WithKey}",
                $"withoutKey={check.WithoutKey}",
                $"wrongKey={check.WrongKey}",
                $"result={(check.Passed ? "PASS" : "FAIL")}");

            File.AppendAllText(file, line + Environment.NewLine);
        }
        catch (Exception)
        {
            // лог не повинен ламати потік налаштування
        }
    }

    /// <summary>Лише для режиму --shot: показати екран у потрібному стані без заліза.</summary>
    public void ApplyDemoState(string stage)
    {
        string name = stage.ToLowerInvariant();

        _board = name is "notfound" or "searching" or "idle"
            ? null
            : new BoardInfo("COM4", name == "found-outdated" ? "1.9.0" : "2.2.3", "A0B1C2D3E4F5");

        Raise(nameof(Board));
        Raise(nameof(BoardTitle));
        Raise(nameof(BoardDetails));

        if (name is "wifi" or "wifi-done")
        {
            Networks.Clear();
            Networks.Add(new WifiNetwork("HomeWiFi", -57, "wpa2"));
            Networks.Add(new WifiNetwork("Neighbour_5G", -87, "wpa2"));
            Networks.Add(new WifiNetwork("Cafe_Guest", -94, "wpa2"));
            SelectedNetwork = Networks[0];
        }

        Stage target = name switch
        {
            "searching" => Stage.Searching,
            "notfound" => Stage.NotFound,
            "found" => Stage.Found,
            "found-outdated" => Stage.Found,
            "confirm" => Stage.Confirming,
            "flashing" => Stage.Flashing,
            "wifi" => Stage.WifiChoice,
            "wifi-done" => Stage.WifiDone,
            "error" => Stage.Error,
            _ => Stage.Idle,
        };

        Status = target switch
        {
            Stage.Searching => Loc.I["connect.searching"],
            Stage.NotFound => Loc.I["connect.notfound.hint"],
            Stage.Found => Loc.I["connect.found.hint"],
            Stage.Flashing => Loc.I["connect.flashing"],
            Stage.WifiChoice => Loc.I["connect.wifi.choose"],
            Stage.WifiDone => Loc.I["connect.wifi.done"],
            _ => string.Empty,
        };

        if (target == Stage.Flashing)
        {
            Percent = 62;
            LogTail = "Writing at 0x0002c000... (62 %)";
        }

        if (target == Stage.WifiDone)
        {
            IpAddress = "192.168.1.57";
            KeyPreview = "8f3c2a1b...";
            VerifyOk = true;
            VerifyText = Loc.I["connect.verify.ok"];
        }

        if (target == Stage.Error)
        {
            ErrorText = "esptool exited with code 2";
        }

        SetStage(target);

        if (target == Stage.Found)
        {
            VisitFound();
        }
    }

    /// <summary>Плату знайдено: тексти й кнопки залежать від версії прошивки на ній.</summary>
    private void VisitFound()
    {
        SetStage(Stage.Found);
        Status = IsFirmwareLatest ? Loc.I["connect.upToDate.hint"] : Loc.I["connect.found.hint"];
        Raise(nameof(IsFirmwareLatest));
        Raise(nameof(IsFirmwareOutdated));
        Raise(nameof(FirmwareVersion));
    }

    private void SetStage(Stage stage)
    {
        _stage = stage;
        Raise(nameof(CurrentStage));
        Raise(nameof(IsIdle));
        Raise(nameof(IsSearching));
        Raise(nameof(IsNotFound));
        Raise(nameof(IsFound));
        Raise(nameof(IsConfirming));
        Raise(nameof(IsFlashing));
        Raise(nameof(IsError));
        Raise(nameof(IsWifiStep));
        Raise(nameof(IsWifiScanning));
        Raise(nameof(IsWifiChoice));
        Raise(nameof(IsWifiConnecting));
        Raise(nameof(IsWifiDone));
        Raise(nameof(ShowsSearchButton));
        Raise(nameof(ShowsFirmwareActions));
        Raise(nameof(ShowsContinueWifi));
        Raise(nameof(ShowsFlashOffer));
        Raise(nameof(ShowsBoardStatus));
        Raise(nameof(BoardTitle));
        Raise(nameof(CanConnect));
    }

    public Stage CurrentStage => _stage;

    private void Raise(string property) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
