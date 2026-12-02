using AquaDeck.Core.Drawing;
using AquaDeck.Core.Models;

namespace AquaDeck.Core.Demo;

/// <summary>
/// Демонстраційний каталог. Три картки: дві сцени (рух рахує код — плата
/// і прев'ю в застосунку) та одна кадрова анімація (кадри малює застосунок і заливає
/// на плату блобом AQD1).
/// </summary>
public static class DemoLibrary
{
    private const int FrameMs = 33;

    public static IReadOnlyList<AnimationInfo> CreateAll() => new[]
    {
        AquariumScene(),
        Ripple(),
        BounceScene(),
    };

    /// <summary>
    /// Сцени кадрів не мають: і плата, і прев'ю рахують рух кодом
    /// (див. Core/Scenes). Один порожній кадр потрібен лише як заглушка до першого тіка.
    /// </summary>
    private static byte[] BlankFrame() => new MonoCanvas().ToBytes();

    private static AnimationInfo AquariumScene() => new()
    {
        Id = "scene.aqua",
        TitleKey = "anim.aqua",
        Author = "arsenii",
        SceneId = "aquarium",
        Frames = new[] { BlankFrame() },
        DurationsMs = new[] { FrameMs },
    };

    /// <summary>Три плавні хвилі — перевірка «ліній без сходинок».</summary>
    private static AnimationInfo Ripple()
    {
        const int frames = 60;
        // швидкість хвилі кратна довжині кліпу, інакше на стику петлі видно стрибок
        float duration = frames * FrameMs / 1000f;
        float waveW = 2f * MathF.PI / duration;

        var list = new byte[frames][];
        for (int f = 0; f < frames; f++)
        {
            float t = f * FrameMs / 1000f;
            var c = new MonoCanvas();
            for (int line = 0; line < 3; line++)
            {
                int baseY = 18 + line * 14;
                int prev = 0;
                for (int x = 0; x < MonoCanvas.Width; x++)
                {
                    int y = baseY + (int)MathF.Round(MathF.Sin(x * 0.14f + t * waveW + line) * 5f);
                    if (x == 0) { c.Set(x, y); prev = y; continue; }
                    c.Line(x - 1, prev, x, y);
                    prev = y;
                }
            }
            list[f] = c.ToBytes();
        }

        return new AnimationInfo
        {
            Id = "demo.ripple",
            TitleKey = "anim.ripple",
            Frames = list,
            DurationsMs = Enumerable.Repeat(FrameMs, frames).ToArray(),
        };
    }

    private static AnimationInfo BounceScene() => new()
    {
        Id = "scene.bounce",
        TitleKey = "anim.bounce",
        SceneId = "bounce",
        Frames = new[] { BlankFrame() },
        DurationsMs = new[] { FrameMs },
    };
}
