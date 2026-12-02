using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AquaDeck.Core.Flashing;

public sealed class FirmwareManifest
{
    [JsonPropertyName("version")] public string Version { get; set; } = "?";
    [JsonPropertyName("file")] public string File { get; set; } = "deck.bin";
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("sha256")] public string Sha256 { get; set; } = "";
}

/// <summary>Прошивка, упакована в застосунок (app/.../Resources/firmware).</summary>
public sealed class FirmwareBundle
{
    private FirmwareBundle(FirmwareManifest manifest, string binPath)
    {
        Manifest = manifest;
        BinPath = binPath;
    }

    public FirmwareManifest Manifest { get; }

    public string BinPath { get; }

    public string Version => Manifest.Version;

    /// <summary>
    /// Читає маніфест профілю: Resources/firmware/&lt;профіль&gt;/manifest.json.
    /// null — ресурсів немає. Порожній profile — типовий.
    /// </summary>
    public static FirmwareBundle? Load(string profile = "")
    {
        string root = Path.Combine(AppContext.BaseDirectory, "Resources", "firmware");
        string dir = string.IsNullOrEmpty(profile) ? root : Path.Combine(root, profile);
        string manifestPath = Path.Combine(dir, "manifest.json");

        // сумісність зі старою розкладкою (файли прямо в Resources/firmware)
        if (!File.Exists(manifestPath) && dir != root) manifestPath = Path.Combine(root, "manifest.json");
        if (!File.Exists(manifestPath)) return null;

        try
        {
            var manifest = JsonSerializer.Deserialize<FirmwareManifest>(File.ReadAllText(manifestPath));
            if (manifest is null) return null;

            string binPath = Path.Combine(Path.GetDirectoryName(manifestPath)!, manifest.File);
            return File.Exists(binPath) ? new FirmwareBundle(manifest, binPath) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
