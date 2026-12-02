namespace AquaDeck.Core.Aqa;

/// <summary>Розібраний блоб: розміри, тривалість кадру й самі кадри 128x64 у 1 біт.</summary>
public sealed record DecodedAnimation(
    int Width, int Height, int DurationMs, IReadOnlyList<byte[]> Frames);
