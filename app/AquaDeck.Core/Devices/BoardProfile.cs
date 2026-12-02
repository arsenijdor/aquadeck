using AquaDeck.Core.Flashing;

namespace AquaDeck.Core.Devices;

/// <summary>
/// Профіль плати: чим шиємо і що на ній стоїть. Поки що відрізняються лише драйвером
/// екрана (SH1106 1.3" і SSD1306 0.96"), але саме тут з'являтимуться нові плати —
/// рядком у списку, без правок у трьох місцях.
/// </summary>
public sealed record BoardProfile(
    string Id,
    string TitleKey,
    string Fqbn,
    string Display,
    string FirmwareFolder);

public static class BoardProfiles
{
    /// <summary>Усі профілі, які вміє застосунок. Перший — типовий.</summary>
    public static readonly IReadOnlyList<BoardProfile> All = new[]
    {
        new BoardProfile("sh1106", "board.sh1106", "esp8266:esp8266:d1_mini", "SH1106 128x64", "sh1106"),
        new BoardProfile("ssd1306", "board.ssd1306", "esp8266:esp8266:d1_mini", "SSD1306 128x64", "ssd1306"),
    };

    public static BoardProfile Default => All[0];

    public static BoardProfile ById(string? id) =>
        All.FirstOrDefault(profile => profile.Id == id) ?? Default;

    /// <summary>Упаковані прошивки по профілях (те, що реально можна залити).</summary>
    public static IReadOnlyDictionary<string, FirmwareBundle> LoadBundles()
    {
        var bundles = new Dictionary<string, FirmwareBundle>(StringComparer.OrdinalIgnoreCase);
        foreach (BoardProfile profile in All)
        {
            FirmwareBundle? bundle = FirmwareBundle.Load(profile.FirmwareFolder);
            if (bundle is not null) bundles[profile.Id] = bundle;
        }

        return bundles;
    }
}
