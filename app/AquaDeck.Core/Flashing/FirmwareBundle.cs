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

    /// <summary>Читає маніфест поруч із застосунком. null — ресурсів немає.</summary>
    public static FirmwareBundle? Load()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "Resources", "firmware");
        string manifestPath = Path.Combine(dir, "manifest.json");
        if (!File.Exists(manifestPath)) return null;

        try
        {
            var manifest = JsonSerializer.Deserialize<FirmwareManifest>(File.ReadAllText(manifestPath));
            if (manifest is null) return null;

            string binPath = Path.Combine(dir, manifest.File);
            return File.Exists(binPath) ? new FirmwareBundle(manifest, binPath) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
