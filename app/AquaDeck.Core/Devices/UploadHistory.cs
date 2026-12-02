using System.Text.Json;

namespace AquaDeck.Core.Devices;

/// <summary>Один запис в історії відправок на плату.</summary>
public sealed class HistoryEntry
{
    public DateTime WhenUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Ключ локалізації назви («anim.aqua»); якщо порожньо — береться Title.</summary>
    public string TitleKey { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public bool Ok { get; set; }

    public string Detail { get; set; } = string.Empty;
}

/// <summary>Історія завантажень у %APPDATA%\AquaDeck\history.json, нові згори.</summary>
public sealed class UploadHistory
{
    private const int MaxEntries = 50;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;

    public UploadHistory(string? path = null)
    {
        string directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AquaDeck");
        Directory.CreateDirectory(directory);
        _path = path ?? Path.Combine(directory, "history.json");
    }

    public string FilePath => _path;

    public List<HistoryEntry> Load()
    {
        if (!File.Exists(_path)) return new List<HistoryEntry>();
        try
        {
            return JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(_path))
                   ?? new List<HistoryEntry>();
        }
        catch (Exception)
        {
            return new List<HistoryEntry>();
        }
    }

    public List<HistoryEntry> Add(HistoryEntry entry)
    {
        List<HistoryEntry> entries = Load();
        entries.Insert(0, entry);
        if (entries.Count > MaxEntries) entries.RemoveRange(MaxEntries, entries.Count - MaxEntries);

        try
        {
            AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(entries, JsonOptions));
        }
        catch (Exception)
        {
            // історія не повинна валити інтерфейс
        }

        return entries;
    }
}
