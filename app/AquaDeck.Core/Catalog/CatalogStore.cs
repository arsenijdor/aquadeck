using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AquaDeck.Core.Aqa;

namespace AquaDeck.Core.Catalog;

/// <summary>Запис каталогу: файл .aqa і підпис до нього (усередині блоба метаданих немає).</summary>
public sealed class CatalogEntry
{
    public string File { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public int Frames { get; set; }
    public int FrameMs { get; set; } = 33;
}

/// <summary>Готова анімація каталогу разом із кадрами (уже розтиснутими для прев'ю).</summary>
public sealed record CatalogItem(CatalogEntry Entry, IReadOnlyList<byte[]> Frames)
{
    public int DurationMs => Entry.Frames * Entry.FrameMs;
}

/// <summary>
/// Каталог на диску: `%APPDATA%\AquaDeck\catalog`, файли `.aqa` + `catalog.json` з підписами.
/// Креатор кладе сюди збережене, каталог у застосунку читає це під час старту.
/// </summary>
public sealed class CatalogStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public CatalogStore(string? directory = null)
    {
        Dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AquaDeck", "catalog");
    }

    public string Dir { get; }

    private string IndexPath => Path.Combine(Dir, "catalog.json");

    /// <summary>Усі вцілілі записи; биті файли пропускаємо, а не валимо старт застосунку.</summary>
    public IReadOnlyList<CatalogItem> Load()
    {
        List<CatalogEntry> entries = ReadIndex();
        var items = new List<CatalogItem>(entries.Count);

        foreach (CatalogEntry entry in entries)
        {
            string path = Path.Combine(Dir, entry.File);
            if (!File.Exists(path)) continue;

            try
            {
                DecodedAnimation decoded = AnimationBlob.Decode(File.ReadAllBytes(path));
                entry.Frames = decoded.Frames.Count;
                entry.FrameMs = decoded.DurationMs;
                items.Add(new CatalogItem(entry, decoded.Frames));
            }
            catch (Exception)
            {
                // файл поламався (недописаний, чужий) — лишаємо каталог живим
            }
        }

        return items;
    }

    /// <summary>Зберігає блоб у каталог і повертає запис (його ж показуємо як картку).</summary>
    public CatalogEntry Save(string title, byte[] blob, int frames, int frameMs)
    {
        Directory.CreateDirectory(Dir);

        string name = Slug(title);
        string file = $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.aqa";
        File.WriteAllBytes(Path.Combine(Dir, file), blob);

        List<CatalogEntry> entries = ReadIndex();
        var entry = new CatalogEntry
        {
            File = file,
            Title = string.IsNullOrWhiteSpace(title) ? name : title.Trim(),
            CreatedUtc = DateTime.UtcNow,
            Frames = frames,
            FrameMs = frameMs,
        };
        entries.Insert(0, entry);
        WriteIndex(entries);
        return entry;
    }

    private List<CatalogEntry> ReadIndex()
    {
        try
        {
            if (!File.Exists(IndexPath)) return new List<CatalogEntry>();
            string json = File.ReadAllText(IndexPath, Encoding.UTF8);
            return JsonSerializer.Deserialize<List<CatalogEntry>>(json, JsonOptions) ?? new List<CatalogEntry>();
        }
        catch (Exception)
        {
            return new List<CatalogEntry>();
        }
    }

    private void WriteIndex(IReadOnlyList<CatalogEntry> entries)
    {
        string json = JsonSerializer.Serialize(entries, JsonOptions);
        string temp = IndexPath + ".tmp";
        File.WriteAllText(temp, json, new UTF8Encoding(false));
        File.Move(temp, IndexPath, overwrite: true);
    }

    /// <summary>Ім'я файлу з назви: латиниця/цифри/дефіс, решта — дефіс.</summary>
    private static string Slug(string title)
    {
        var builder = new StringBuilder();
        foreach (char c in title.Trim().ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') builder.Append(c);
            else if (char.IsLetterOrDigit(c)) builder.Append(c);
            else if (builder.Length > 0 && builder[^1] != '-') builder.Append('-');
        }

        string slug = builder.ToString().Trim('-');
        return slug.Length == 0 ? "animation" : slug[..Math.Min(slug.Length, 40)];
    }
}
