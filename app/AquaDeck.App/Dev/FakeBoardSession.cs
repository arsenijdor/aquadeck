using AquaDeck.Core.Devices;

namespace AquaDeck.App.Dev;

/// <summary>
/// Підроблена плата для автотесту майстра WiFi (режим --flow-test).
/// Поводиться як справжня: віддає мережі, підключається, запам'ятовує ключ.
/// </summary>
internal sealed class FakeBoardSession : IBoardSession
{
    public const string Ip = "192.168.1.57";
    public const string Mac = "FAKEMAC123456";

    private readonly bool _failConnect;
    private readonly bool _failPair;

    public FakeBoardSession(bool failConnect = false, bool failPair = false)
    {
        _failConnect = failConnect;
        _failPair = failPair;
    }

    public string? PairedKey { get; private set; }

    public (string Firmware, string Mac, string Ip, bool Wifi, bool Paired)? Info() =>
        ("2.0.0", Mac, string.Empty, false, PairedKey is not null);

    public List<WifiNetwork> ScanWifi(int timeoutMs = 15000) => new()
    {
        new WifiNetwork("TestHome", -52, "wpa2"),
        new WifiNetwork("CafeOpen", -74, "open"),
        new WifiNetwork("Neighbour", -88, "wpa2"),
    };

    public ConnectResult Connect(string ssid, string password, int timeoutMs = 20000) =>
        _failConnect || ssid == "Neighbour"
            ? ConnectResult.Failure(6)
            : ConnectResult.Success(Ip);

    public bool Pair(string key)
    {
        if (_failPair) return false;
        PairedKey = key;
        return true;
    }

    public bool Forget()
    {
        PairedKey = null;
        return true;
    }

    public void Dispose()
    {
    }
}
