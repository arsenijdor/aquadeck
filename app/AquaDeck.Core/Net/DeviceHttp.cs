using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;

namespace AquaDeck.Core.Net;

/// <summary>Результат перевірки прив'язки: плата має пускати лише з нашим ключем.</summary>
public sealed record PairCheck(int WithKey, int WithoutKey, int WrongKey, string Body)
{
    public bool Passed => WithKey == 200 && WithoutKey == 403 && WrongKey == 403;
}

/// <summary>
/// HTTP-спілкування з платою після налаштування WiFi. Зараз використовується для самоперевірки:
/// /api/info з ключем має дати 200, без ключа і з чужим ключем — 403.
/// </summary>
public sealed class DeviceHttp : IDisposable
{
    private readonly HttpClient _http;

    public DeviceHttp(TimeSpan? timeout = null)
    {
        _http = new HttpClient { Timeout = timeout ?? TimeSpan.FromSeconds(6) };
    }

    /// <summary>Швидка перевірка, що плата на зв'язку (і ключ підходить).</summary>
    public async Task<bool> PingAsync(string ip, string key, CancellationToken cancellationToken = default)
    {
        (int status, _) = await GetInfoAsync(ip, key, cancellationToken).ConfigureAwait(false);
        return status == 200;
    }

    /// <summary>
    /// Завантажує анімацію на плату. ESP8266WebServer розуміє лише multipart-завантаження,
    /// тому блоб загортаємо у форму з одним файлом. Повертає кількість кадрів.
    /// </summary>
    public async Task<int> UploadAnimationAsync(
        string ip, string key, byte[] blob, CancellationToken cancellationToken = default)
    {
        const string boundary = "----AquaDeckBoundary7d3f";
        byte[] head = Encoding.UTF8.GetBytes(
            $"--{boundary}\r\n" +
            "Content-Disposition: form-data; name=\"file\"; filename=\"anim.bin\"\r\n" +
            "Content-Type: application/octet-stream\r\n\r\n");
        byte[] tail = Encoding.UTF8.GetBytes($"\r\n--{boundary}--\r\n");

        var body = new byte[head.Length + blob.Length + tail.Length];
        Buffer.BlockCopy(head, 0, body, 0, head.Length);
        Buffer.BlockCopy(blob, 0, body, head.Length, blob.Length);
        Buffer.BlockCopy(tail, 0, body, head.Length + blob.Length, tail.Length);

        using var content = new ByteArrayContent(body);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse($"multipart/form-data; boundary={boundary}");

        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://{ip}/api/anim") { Content = content };
        request.Headers.Add("X-Key", key);

        using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        string text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"HTTP {(int)response.StatusCode}: {text.Trim()}");
        }

        string[] parts = text.Trim().Split(' ');
        return parts.Length > 1 && int.TryParse(parts[1], out int frames) ? frames : 0;
    }

    /// <summary>Просить плату грати вбудовану сцену (рух рахує сама плата).</summary>
    public async Task PlaySceneAsync(string ip, string key, string sceneId, CancellationToken cancellationToken = default)
    {
        using var content = new StringContent(sceneId, Encoding.UTF8, "text/plain");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://{ip}/api/scene") { Content = content };
        request.Headers.Add("X-Key", key);

        using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"HTTP {(int)response.StatusCode}");
        }
    }

    /// <summary>Стирає анімацію з плати — вона повертається до тихої заставки.</summary>
    public async Task ClearAnimationAsync(string ip, string key, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://{ip}/api/anim/clear");
        request.Headers.Add("X-Key", key);
        using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"HTTP {(int)response.StatusCode}");
        }
    }

    public async Task<PairCheck> CheckPairingAsync(string ip, string key, CancellationToken cancellationToken = default)
    {
        (int withKey, string body) = await GetInfoAsync(ip, key, cancellationToken).ConfigureAwait(false);
        int withoutKey = await StatusAsync(ip, null, cancellationToken).ConfigureAwait(false);
        string wrongKey = new('0', Math.Max(1, key.Length));
        int badKey = await StatusAsync(ip, wrongKey, cancellationToken).ConfigureAwait(false);
        return new PairCheck(withKey, withoutKey, badKey, body);
    }

    public async Task<(int Status, string Body)> GetInfoAsync(
        string ip, string key, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"http://{ip}/api/info");
            if (!string.IsNullOrEmpty(key)) request.Headers.Add("X-Key", key);
            using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return ((int)response.StatusCode, body.Trim());
        }
        catch (Exception exception)
        {
            return (0, exception.Message);
        }
    }

    private async Task<int> StatusAsync(string ip, string? key, CancellationToken cancellationToken)
    {
        (int status, _) = await GetInfoAsync(ip, key ?? string.Empty, cancellationToken).ConfigureAwait(false);
        return status;
    }

    public void Dispose() => _http.Dispose();
}
