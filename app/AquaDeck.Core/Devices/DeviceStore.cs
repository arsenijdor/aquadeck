using System.Text.Json;

namespace AquaDeck.Core.Devices;

/// <summary>Мережа, яку знайшла плата.</summary>
public sealed record WifiNetwork(string Ssid, int Rssi, string Encryption)
{
    public bool IsOpen => Encryption is "open";

    public string Security => IsOpen ? "open" : Encryption;

    /// <summary>Груба оцінка рівня сигналу 0..4 для значка.</summary>
    public int Bars => Rssi >= -55 ? 4 : Rssi >= -70 ? 3 : Rssi >= -80 ? 2 : 1;
}

/// <summary>
/// Прив'язка плати до цього ПК: MAC, IP, ключ. Лежить у %APPDATA%\AquaDeck\device.json.
/// Ключ — те, що плата отримала командою PAIR; без нього HTTP-запити відхиляються.
/// </summary>
public sealed class DeviceRecord
{
    public string Mac { get; set; } = string.Empty;

    public string Port { get; set; } = string.Empty;

    public string Ip { get; set; } = string.Empty;

    /// <summary>
    /// Робоча адреса, на якій плата реально відповіла минулого разу: IP, а якщо він
    /// змінився — ім'я mDNS. Порожньо — береться <see cref="Ip"/>.
    /// </summary>
    public string Host { get; set; } = string.Empty;

    public string Ssid { get; set; } = string.Empty;

    public string Key { get; set; } = string.Empty;

    public string Firmware { get; set; } = string.Empty;

    /// <summary>Профіль плати (драйвер екрана): sh1106 за замовчуванням.</summary>
    public string Profile { get; set; } = "sh1106";

    public DateTime PairedAt { get; set; }

    public string KeyPreview => Key.Length <= 8 ? Key : Key[..8] + "...";
}

public sealed class DeviceStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;

    public DeviceStore(string? path = null)
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AquaDeck");
        Directory.CreateDirectory(dir);
        _path = path ?? Path.Combine(dir, "device.json");
    }

    public string FilePath => _path;

    public DeviceRecord? Load()
    {
        if (!File.Exists(_path)) return null;
        try
        {
            return JsonSerializer.Deserialize<DeviceRecord>(File.ReadAllText(_path));
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void Save(DeviceRecord record)
    {
        string? directory = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(record, JsonOptions));
    }

    public void Clear()
    {
        if (File.Exists(_path)) File.Delete(_path);
    }
}
