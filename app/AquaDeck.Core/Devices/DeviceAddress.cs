using AquaDeck.Core.Net;

namespace AquaDeck.Core.Devices;

/// <summary>
/// Як достукатися до плати по мережі. Роутер може видати інший IP після перезавантаження,
/// тому спершу пробуємо збережену адресу, потім IP із запису про прив'язку і в кінці
/// ім'я mDNS <c>aquadeck.local</c> — воно від DHCP не залежить.
/// </summary>
public static class DeviceAddress
{
    /// <summary>Ім'я, яким плата представляється в мережі (WiFi.hostname + mDNS).</summary>
    public const string MdnsName = "aquadeck.local";

    private static readonly TimeSpan LocalTimeout = TimeSpan.FromSeconds(3);

    // перший запит за ім'ям вимагає multicast-пошуку, він буває повільнішим за прямий IP
    private static readonly TimeSpan MdnsTimeout = TimeSpan.FromSeconds(8);

    /// <summary>Кандидати в порядку перевірки: без порожніх рядків і повторів.</summary>
    public static IReadOnlyList<string> Candidates(DeviceRecord record)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>(3);

        foreach (string? host in new[] { record.Host, record.Ip, MdnsName })
        {
            string candidate = (host ?? string.Empty).Trim();
            if (candidate.Length == 0) continue;
            if (!seen.Add(candidate)) continue;
            list.Add(candidate);
        }

        return list;
    }

    /// <summary>
    /// Перша адреса, на яку плата відповіла зі своїм ключем. null — плата не на зв'язку.
    /// <paramref name="log"/> — необов'язковий приймач рядків для звіту/діагностики.
    /// </summary>
    public static async Task<string?> ResolveAsync(
        DeviceRecord record,
        Action<string>? log = null,
        CancellationToken cancellationToken = default)
    {
        foreach (string host in Candidates(record))
        {
            TimeSpan timeout = IsMdnsName(host) ? MdnsTimeout : LocalTimeout;
            bool answered;
            using (var http = new DeviceHttp(timeout))
            {
                answered = await http.PingAsync(host, record.Key, cancellationToken).ConfigureAwait(false);
            }

            log?.Invoke($"{host}: {(answered ? "відповіла" : "мовчить")}");
            if (answered) return host;
        }

        return null;
    }

    private static bool IsMdnsName(string host) =>
        host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
}
