namespace AquaDeck.Core.Models;

/// <summary>
/// Готова анімація: набір кадрів 128x64 у 1 біт (по 1024 байти, формат плати)
/// та тривалості кадрів у мілісекундах.
/// </summary>
public sealed class AnimationInfo
{
    public required string Id { get; init; }

    /// <summary>Ключ локалізації заголовка, наприклад "anim.aqua".</summary>
    public required string TitleKey { get; init; }

    /// <summary>Готова назва (анімації з каталогу користувача); null — беремо з локалізації.</summary>
    public string? Title { get; init; }

    public string Author { get; init; } = "demo";

    /// <summary>Не порожньо — це сцена: плата рахує рух сама, кадри не заливаються.</summary>
    public string SceneId { get; init; } = string.Empty;

    public bool IsScene => SceneId.Length > 0;

    public required IReadOnlyList<byte[]> Frames { get; init; }

    public required IReadOnlyList<int> DurationsMs { get; init; }

    public int Width { get; init; } = 128;

    public int Height { get; init; } = 64;

    public double DurationSeconds => DurationsMs.Sum() / 1000.0;

    public double Fps => DurationSeconds <= 0 ? 0 : Frames.Count / DurationSeconds;

    public int TotalBytes => Frames.Count * (Frames.Count > 0 ? Frames[0].Length : 0);
}
