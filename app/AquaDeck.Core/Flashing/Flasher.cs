using System.Diagnostics;
using System.Text.RegularExpressions;

namespace AquaDeck.Core.Flashing;

public sealed record FlashProgress(int Percent, string Message);

public sealed record FlashResult(bool Ok, string Message);

/// <summary>Прошивання плати через esptool: один образ за адресою 0x0, як робить ядро Arduino.</summary>
public sealed class Flasher
{
    private static readonly Regex PercentPattern = new(@"(\d{1,3})\.\d\s*%", RegexOptions.Compiled);

    private readonly string _esptoolPath;

    public Flasher(string esptoolPath) => _esptoolPath = esptoolPath;

    public static Flasher? TryCreate()
    {
        string? path = EsptoolLocator.Find();
        return path is null ? null : new Flasher(path);
    }

    public string EsptoolPath => _esptoolPath;

    public async Task<FlashResult> FlashAsync(
        string port,
        string binPath,
        IProgress<FlashProgress>? progress = null,
        Action<string>? log = null,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(binPath))
            return new FlashResult(false, $"firmware not found: {binPath}");

        var startInfo = new ProcessStartInfo(_esptoolPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (string argument in new[]
                 {
                     "--chip", "esp8266",
                     "--port", port,
                     "--baud", "460800",
                     "write-flash", "0x0", binPath,
                 })
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => OnLine(e.Data);
        process.ErrorDataReceived += (_, e) => OnLine(e.Data);

        void OnLine(string? line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            log?.Invoke(line);

            Match match = PercentPattern.Match(line);
            if (match.Success && int.TryParse(match.Groups[1].Value, out int percent))
            {
                progress?.Report(new FlashProgress(Math.Clamp(percent, 0, 100), line.Trim()));
            }
        }

        try
        {
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            return new FlashResult(false, "cancelled");
        }
        catch (Exception exception)
        {
            return new FlashResult(false, exception.Message);
        }

        progress?.Report(new FlashProgress(100, "done"));
        return process.ExitCode == 0
            ? new FlashResult(true, "firmware flashed")
            : new FlashResult(false, $"esptool exited with code {process.ExitCode}");
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception)
        {
            // процес міг уже завершитися
        }
    }
}
