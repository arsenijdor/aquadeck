using System.IO;
using Velopack;
using Velopack.Sources;

namespace AquaDeck.App.Update;

/// <summary>
/// Оновлення застосунку через Velopack. Velopack ставить застосунок у %LocalAppData%,
/// тримає там одну поточну версію (старі прибирає сам), а при оновленні запускає свій
/// апдейтер: він чекає, поки застосунок закриється, розпаковує нову версію поверх,
/// видаляє стару й перезапускає застосунок.
/// </summary>
public sealed class AppUpdater
{
    private readonly UpdateManager _manager;

    public AppUpdater(string? source)
    {
        string? resolved = string.IsNullOrWhiteSpace(source) ? null : source.Trim();
        HasSource = resolved is not null;
        _manager = HasSource ? Create(resolved!) : new UpdateManager();
    }

    /// <summary>Чи налаштоване джерело оновлень (без нього перевірка неможлива).</summary>
    public bool HasSource { get; }

    /// <summary>true — це встановлена копія (Setup.exe), а не портативна тека з exe.</summary>
    public bool IsInstalled => _manager.IsInstalled;

    /// <summary>Версія з пакета Velopack; у портативній теці — версія збірки.</summary>
    public string CurrentVersion => _manager.CurrentVersion?.ToFullString() ?? AppVersion;

    /// <summary>Версія самої збірки (з csproj) — потрібна, коли застосунок не встановлений.</summary>
    public static string AppVersion =>
        typeof(AppUpdater).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    public Task<UpdateInfo?> CheckAsync(CancellationToken cancellationToken = default) =>
        _manager.CheckForUpdatesAsync();

    public Task DownloadAsync(UpdateInfo update, Action<int> progress, CancellationToken cancellationToken = default) =>
        _manager.DownloadUpdatesAsync(update, progress, cancellationToken);

    /// <summary>Поставити завантажене оновлення і перезапуститися на новій версії.</summary>
    public void ApplyAndRestart(UpdateInfo update) =>
        _manager.ApplyUpdatesAndRestart(update.TargetFullRelease);

    /// <summary>
    /// Джерело за замовчуванням: файли останнього релізу на GitHub. Саме `latest/download`,
    /// а не API списку релізів: GitHub інколи не віддає свіжі релізи у списку, а редирект
    /// `latest` працює завжди. Тут лежить releases.win.json і пакети поруч.
    /// </summary>
    public const string DefaultSource = "https://github.com/arsenijdor/aquadeck/releases/latest/download/";

    /// <summary>
    /// Звідки брати оновлення: змінна оточення AQUADECK_UPDATE_URL, потім
    /// %APPDATA%\AquaDeck\update-source.txt, потім update-source.txt поруч з exe,
    /// інакше — GitHub-релізи проєкту.
    /// </summary>
    public static string ResolveSource()
    {
        string? fromEnv = Environment.GetEnvironmentVariable("AQUADECK_UPDATE_URL");
        if (!string.IsNullOrWhiteSpace(fromEnv)) return fromEnv.Trim();

        string appData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AquaDeck", "update-source.txt");
        string besideExe = Path.Combine(AppContext.BaseDirectory, "update-source.txt");

        foreach (string file in new[] { appData, besideExe })
        {
            try
            {
                if (!File.Exists(file)) continue;
                string text = File.ReadAllText(file).Trim();
                if (text.Length > 0) return text;
            }
            catch (IOException)
            {
                // файл зайнятий або недоступний — пробуємо наступний
            }
        }

        return DefaultSource;
    }

    private static UpdateManager Create(string source)
    {
        // github:owner/repo — релізи Velopack лежать асетами GitHub Release
        if (source.StartsWith("github:", StringComparison.OrdinalIgnoreCase))
        {
            string slug = source["github:".Length..].Trim().Trim('/');
            return new UpdateManager(new GithubSource($"https://github.com/{slug}", null, false));
        }

        return source.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? new UpdateManager(new SimpleWebSource(source))
            : new UpdateManager(new SimpleFileSource(new DirectoryInfo(source)));
    }
}
