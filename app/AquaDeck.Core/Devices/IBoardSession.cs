namespace AquaDeck.Core.Devices;

/// <summary>
/// Що застосунок уміє запитувати в плати по USB. Інтерфейс існує не «для краси»:
/// майстер WiFi перевіряється автотестом із підробленою платою (див. режим --flow-test).
/// </summary>
public interface IBoardSession : IDisposable
{
    (string Firmware, string Mac, string Ip, bool Wifi, bool Paired)? Info();

    List<WifiNetwork> ScanWifi(int timeoutMs = 15000);

    ConnectResult Connect(string ssid, string password, int timeoutMs = 20000);

    bool Pair(string key);

    bool Forget();
}
