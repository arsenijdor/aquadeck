using System.Diagnostics;
using System.Globalization;
using System.IO.Ports;
using System.Text;

namespace AquaDeck.Core.Devices;

/// <summary>Плата, яка відповіла на PING.</summary>
public sealed record BoardInfo(string Port, string Firmware, string Mac)
{
    public string Display => $"{Port} · {Firmware} · {Mac}";
}

/// <summary>
/// Спілкування з платою по USB: рядки через \n, поля через \t.
/// Протокол описано в docs/05-protocol.md.
/// </summary>
public sealed class BoardLink : IBoardSession
{
    private readonly SerialPort _port;
    private readonly object _gate = new();

    public BoardLink(string portName)
    {
        _port = new SerialPort(portName, 115200, Parity.None, 8, StopBits.One)
        {
            DtrEnable = false,
            RtsEnable = false,
            ReadTimeout = 200,
            WriteTimeout = 1000,
            NewLine = "\n",
        };
        _port.Open();
        _port.DiscardInBuffer();
        // Відкриття порту смикає DTR/RTS, а на платі це авто-reset:
        // чекаємо, поки вона знову почне відповідати, інакше перша команда губиться.
        EnsureReady(4000);
    }

    /// <summary>Шле PING, поки плата не відповість (після перезавантаження від відкриття порту).</summary>
    public bool EnsureReady(int timeoutMs = 7000)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.ElapsedMilliseconds < timeoutMs)
        {
            if (Command("PING", line => line.StartsWith("PONG\t", StringComparison.Ordinal), 1200) is not null)
            {
                return true;
            }
        }
        return false;
    }

    public string PortName => _port.PortName;

    /// <summary>Пробує знайти плату на порту. null — це не наша плата або порт зайнятий.</summary>
    public static BoardInfo? Probe(string portName, int timeoutMs = 1500)
    {
        try
        {
            using var link = new BoardLink(portName);
            string? pong = link.Command("PING", line => line.StartsWith("PONG\t", StringComparison.Ordinal), timeoutMs);
            if (pong is null) return null;

            string[] parts = pong.Split('\t');
            // PONG \t deck \t <fw> \t <mac>
            return parts.Length >= 4
                ? new BoardInfo(portName, parts[2], parts[3])
                : new BoardInfo(portName, "?", "?");
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Шукає плату серед портів, які взагалі вдалося відкрити.</summary>
    public static BoardInfo? FindBoard(IEnumerable<string>? ports = null)
    {
        foreach (string port in ports ?? SerialPort.GetPortNames().OrderBy(p => p))
        {
            BoardInfo? board = Probe(port);
            if (board is not null) return board;
        }
        return null;
    }

    /// <summary>Повертає саме той рядок, який збігся зі шаблоном відповіді.</summary>
    public string? Command(string command, Func<string, bool> isAnswer, int timeoutMs = 3000)
        => CommandLines(command, isAnswer, timeoutMs).LastOrDefault(isAnswer);

    /// <summary>Шле команду й збирає рядки відповіді, поки не спрацює фільтр.</summary>
    public List<string> CommandLines(string command, Func<string, bool> isAnswer, int timeoutMs = 3000)
    {
        lock (_gate)
        {
            var answer = new List<string>();
            _port.DiscardInBuffer();
            Trace($">>> {command}");
            _port.Write(command + "\n");

            var deadline = Stopwatch.StartNew();
            var buffer = new StringBuilder();

            while (deadline.ElapsedMilliseconds < timeoutMs)
            {
                string chunk;
                try
                {
                    chunk = _port.ReadExisting();
                }
                catch (TimeoutException)
                {
                    continue;
                }

                if (chunk.Length > 0)
                {
                    buffer.Append(chunk);
                    string all = buffer.ToString();
                    int newline;
                    while ((newline = all.IndexOf('\n')) >= 0)
                    {
                        string line = all[..newline].TrimEnd('\r');
                        all = all[(newline + 1)..];
                        buffer.Clear().Append(all);

                        if (line.Length == 0) continue;
                        Trace($"<<< {line}");
                        answer.Add(line);
                        if (isAnswer(line)) return answer;
                    }
                }

                Thread.Sleep(20);
            }

            return answer;
        }
    }

    /// <summary>Сканує мережі: список за спаданням сигналу.</summary>
    public List<WifiNetwork> ScanWifi(int timeoutMs = 15000)
    {
        var found = new List<WifiNetwork>();
        EnsureReady(7000);

        CommandLines("SCAN", line =>
        {
            if (line.StartsWith("SCAN_BEGIN", StringComparison.Ordinal)) return false;
            if (line.StartsWith("SCAN_END", StringComparison.Ordinal)) return true;

            if (line.StartsWith("NET\t", StringComparison.Ordinal))
            {
                string[] parts = line.Split('\t');
                if (parts.Length >= 4 && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rssi))
                {
                    found.Add(new WifiNetwork(parts[1], rssi, parts[3]));
                }
            }
            return false;
        }, timeoutMs);

        return found.OrderByDescending(n => n.Rssi).ToList();
    }

    /// <summary>Підключає до мережі. Повертає IP або код відмови плати (див. docs/05-protocol.md).</summary>
    public ConnectResult Connect(string ssid, string password, int timeoutMs = 30000)
    {
        // прошивка чекає мережу до 20 с, тому таймаут застосунку має бути більшим
        EnsureReady(7000);
        string? answer = Command($"CONNECT\t{ssid}\t{password}",
            line => line.StartsWith("OK", StringComparison.Ordinal) || line.StartsWith("ERR", StringComparison.Ordinal),
            timeoutMs);

        if (answer is null) return ConnectResult.Failure(ConnectResult.NoAnswer);

        string[] parts = answer.Split('\t');
        if (answer.StartsWith("OK", StringComparison.Ordinal))
        {
            return ConnectResult.Success(parts.Length >= 2 ? parts[1] : "?");
        }

        return ConnectResult.Failure(
            parts.Length >= 2 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int code)
                ? code
                : ConnectResult.NoAnswer);
    }

    /// <summary>Прив'язує ключ: лише цей ПК зможе керувати платою по WiFi.</summary>
    public bool Pair(string key) =>
        Command($"PAIR\t{key}", line => line == "OK" || line.StartsWith("ERR", StringComparison.Ordinal), 2000) == "OK";

    public bool Forget() =>
        Command("FORGET", line => line == "OK", 3000) == "OK";

    /// <summary>INFO: fw, mac, ip, wifi, paired, rssi.</summary>
    public (string Firmware, string Mac, string Ip, bool Wifi, bool Paired)? Info()
    {
        string? info = Command("INFO", line => line.StartsWith("INFO\t", StringComparison.Ordinal), 2000);
        if (info is null) return null;
        string[] parts = info.Split('\t');
        if (parts.Length < 7) return null;
        return (parts[1], parts[2], parts[3], parts[4] == "1", parts[5] == "1");
    }

    /// <summary>Трасування обміну в %TEMP%\boardlink.log, вмикається AQUADECK_TRACE=1.</summary>
    private static readonly bool TraceEnabled =
        Environment.GetEnvironmentVariable("AQUADECK_TRACE") == "1";

    private static void Trace(string text)
    {
        if (!TraceEnabled) return;
        try
        {
            File.AppendAllText(
                Path.Combine(Path.GetTempPath(), "boardlink.log"),
                $"{DateTime.Now:HH:mm:ss.fff} {text}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // діагностика не повинна заважати
        }
    }

    public void Dispose()
    {
        try
        {
            if (_port.IsOpen) _port.Close();
        }
        catch (Exception)
        {
            // закриття порту не повинно валити застосунок
        }
        _port.Dispose();
    }
}
