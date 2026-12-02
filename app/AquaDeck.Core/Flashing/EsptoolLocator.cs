using System.Diagnostics;
using System.IO;

namespace AquaDeck.Core.Flashing;

/// <summary>
/// Шукає esptool.exe. Коли почнемо пакувати застосунок — покладемо свій примірник
/// поруч із exe (папка tools), а поки що годиться встановлений на машині.
/// </summary>
public static class EsptoolLocator
{
    public static string? Find()
    {
        foreach (string candidate in Candidates())
        {
            if (File.Exists(candidate)) return candidate;
        }

        string? onPath = FindOnPath("esptool.exe");
        return onPath;
    }

    private static IEnumerable<string> Candidates()
    {
        string appDir = AppContext.BaseDirectory;
        yield return Path.Combine(appDir, "tools", "esptool.exe");
        yield return Path.Combine(appDir, "esptool.exe");

        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        yield return Path.Combine(roaming, "AquaDeck", "esptool.exe");

        // dev-оточення: pip ставить esptool у Scripts поруч із python
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string dsh = Path.Combine(home, ".dsh", "dsh-runtimes");
        if (Directory.Exists(dsh))
        {
            foreach (string dir in Directory.EnumerateDirectories(dsh, "python", SearchOption.AllDirectories))
            {
                yield return Path.Combine(dir, "Scripts", "esptool.exe");
            }
        }
    }

    private static string? FindOnPath(string fileName)
    {
        string? path = Environment.GetEnvironmentVariable("PATH");
        if (path is null) return null;

        foreach (string part in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string candidate = Path.Combine(part.Trim(), fileName);
                if (File.Exists(candidate)) return candidate;
            }
            catch (ArgumentException)
            {
                // кривий запис у PATH — пропускаємо
            }
        }

        return null;
    }
}
