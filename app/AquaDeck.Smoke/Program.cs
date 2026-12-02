using AquaDeck.Core.Devices;
using AquaDeck.Core.Flashing;

// Димовий тест «як у застосунку»: ті самі сервіси, що натискають кнопки інтерфейсу.
//   dotnet run --project app/AquaDeck.Smoke -- <шлях до deck.bin> [COMx]
// Перевіряє: знаходить плату, читає info, сканує мережі, прошиває упакований
// бінарник через esptool і знову питає версію.

string bin = args.Length > 0
    ? args[0]
    : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
        "AquaDeck.App", "Resources", "firmware", "deck.bin"));

string? forcedPort = args.Length > 1 ? args[1] : null;

if (!File.Exists(bin))
{
    Console.WriteLine($"немає файлу прошивки: {bin}");
    return 2;
}

Console.WriteLine($"прошивка: {bin} ({new FileInfo(bin).Length} байт)");
Console.WriteLine("шукаю плату за портами...");

BoardInfo? board = forcedPort is null ? BoardLink.FindBoard() : BoardLink.Probe(forcedPort);
if (board is null)
{
    Console.WriteLine("плата не відповіла на PING");
    return 1;
}

Console.WriteLine($"знайдено: {board.Display}");

using (var link = new BoardLink(board.Port))
{
    var info = link.Info();
    Console.WriteLine($"info: fw={info?.Firmware} mac={info?.Mac} ip={info?.Ip} wifi={info?.Wifi} paired={info?.Paired}");

    var networks = link.ScanWifi();
    Console.WriteLine($"мереж знайдено: {networks.Count}");
    foreach (var net in networks.Take(5))
    {
        Console.WriteLine($"  {net.Ssid} ({net.Rssi} dBm, {net.Security})");
    }

    // перевіряємо шлях прив'язки тими самими викликами, що й майстер Wi-Fi
    if (networks.Count > 0)
    {
        string testKey = "0123456789abcdef0123456789abcdef";
        Console.WriteLine($"pair: {link.Pair(testKey)}");
        var status = link.Info();
        Console.WriteLine($"після pair: paired={status?.Paired}");
        Console.WriteLine($"forget: {link.Forget()}");
    }
}

// перевіряємо сховище прив'язки тим самим кодом, що й майстер Wi-Fi
var store = new DeviceStore();
var probeRecord = new DeviceRecord
{
    Mac = "TESTMAC",
    Port = "COM4",
    Ip = "192.168.1.57",
    Ssid = "test",
    Key = "0123456789abcdef0123456789abcdef",
    Firmware = "2.0.0",
    PairedAt = DateTime.UtcNow,
};
store.Save(probeRecord);
var loaded = store.Load();
Console.WriteLine($"store: файл {store.FilePath}");
Console.WriteLine($"store: прочитано mac={loaded?.Mac} ip={loaded?.Ip} key={loaded?.KeyPreview}");
store.Clear();
Console.WriteLine($"store: після очищення {(store.Load() is null ? "порожньо" : "залишилося!")}");

Flasher? flasher = Flasher.TryCreate();
if (flasher is null)
{
    Console.WriteLine("esptool не знайдено");
    return 3;
}

Console.WriteLine($"esptool: {flasher.EsptoolPath}");
int lastPercent = -1;
var progress = new Progress<FlashProgress>(p =>
{
    if (p.Percent / 10 != lastPercent / 10)
    {
        lastPercent = p.Percent;
        Console.WriteLine($"  {p.Percent,3}%");
    }
});

FlashResult result = await flasher.FlashAsync(board.Port, bin, progress);
Console.WriteLine($"прошивка: ok={result.Ok} ({result.Message})");
if (!result.Ok) return 4;

Console.WriteLine("чекаю перезавантаження плати...");
await Task.Delay(2500);

BoardInfo? after = await Task.Run(() => BoardLink.Probe(board.Port));
Console.WriteLine(after is null
    ? "після прошивки плата не відповіла"
    : $"після прошивки: {after.Display}");

return after is null ? 5 : 0;
