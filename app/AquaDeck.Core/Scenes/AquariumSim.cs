using AquaDeck.Core.Drawing;

namespace AquaDeck.Core.Scenes;

/// <summary>
/// Сцена «акваріум»: рибка із символів пливе й відбивається від країв, по символах біжить
/// хвиля, з дна піднімаються бульбашки, водорості гойдаються. Числа взято з прошивки (2.2),
/// щоб прев'ю в застосунку рухалося так само, як на екранчику.
/// </summary>
public sealed class AquariumSim : SceneSimulator
{
    private const float FishVX = 7.5f;
    private const float FishVY = 4.0f;
    private const float WaveAmp = 2.5f;
    private const float WaveSpeed = 3.2f;
    private const float WaveStep = 0.7f;
    private const float LineHeight = 11f;
    private const int MaxBubbles = 14;

    // крок між символами та ширина рядка: на платі це рахує u8g2 за шрифтом
    private const int CharStep = 6;
    private const float FishBoxW = CharStep * 6 + 5;

    private const string FishLeft = "<o)))><";
    private const string FishRight = "><(((o>";

    /// <summary>
    /// Як малювати один символ рибки. Застосунок підміняє це справжнім шрифтом,
    /// щоб прев'ю виглядало як на платі; у ядрі лишається простий fallback 5x7.
    /// </summary>
    public static Action<MonoCanvas, char, int, int>? CharPainter;

    private readonly bool[] _bubbleOn = new bool[MaxBubbles];
    private readonly float[] _bubbleX = new float[MaxBubbles];
    private readonly float[] _bubbleY = new float[MaxBubbles];
    private readonly float[] _bubbleVy = new float[MaxBubbles];
    private readonly float[] _bubbleAmp = new float[MaxBubbles];
    private readonly float[] _bubblePhase = new float[MaxBubbles];
    private readonly float[] _bubbleR = new float[MaxBubbles];
    private readonly Random _random = new();

    private readonly (int X, int Height, float Phase, float Amp)[] _weeds =
    {
        (16, 13, 0.0f, 6.0f),
        (52, 9, 1.7f, 4.5f),
        (104, 15, 3.1f, 7.0f),
    };

    private float _fishX = 18f;
    private float _fishY = 22f;
    private float _fishVX = FishVX;
    private float _fishVY = FishVY;
    private float _nextBubble;

    public override string Id => "aquarium";

    public override void Draw(MonoCanvas canvas, float seconds, float dt)
    {
        if (seconds >= _nextBubble) SpawnBubble(seconds);

        foreach ((int x, int height, float phase, float amp) in _weeds)
        {
            DrawWeed(canvas, x, height, phase, amp, seconds);
        }

        DrawBubbles(canvas, dt);
        DrawFish(canvas, seconds, dt);
    }

    private void DrawFish(MonoCanvas canvas, float seconds, float dt)
    {
        _fishX += _fishVX * dt;
        _fishY += _fishVY * dt;
        if (_fishX <= 0f) { _fishX = 0f; _fishVX = MathF.Abs(_fishVX); }
        if (_fishX >= MonoCanvas.Width - FishBoxW)
        {
            _fishX = MonoCanvas.Width - FishBoxW;
            _fishVX = -MathF.Abs(_fishVX);
        }
        if (_fishY <= WaveAmp) { _fishY = WaveAmp; _fishVY = MathF.Abs(_fishVY); }
        if (_fishY >= MonoCanvas.Height - LineHeight - WaveAmp)
        {
            _fishY = MonoCanvas.Height - LineHeight - WaveAmp;
            _fishVY = -MathF.Abs(_fishVY);
        }

        string fish = _fishVX >= 0 ? FishRight : FishLeft;
        int fx = (int)MathF.Round(_fishX);
        int fy = (int)MathF.Round(_fishY);

        for (int i = 0; i < fish.Length; i++)
        {
            int dy = (int)MathF.Round(MathF.Sin(seconds * WaveSpeed + i * WaveStep) * WaveAmp);
            DrawChar(canvas, fish[i], fx + i * CharStep, fy + dy);
        }
    }

    private static void DrawChar(MonoCanvas canvas, char ch, int x, int y)
    {
        if (CharPainter is not null)
        {
            CharPainter(canvas, ch, x, y);
            return;
        }

        canvas.Glyph(Glyphs.For(ch), x, y);
    }

    private static void DrawWeed(MonoCanvas canvas, int baseX, int height, float phase, float amp, float t)
    {
        float prevX = baseX, prevY = MonoCanvas.Height - 1;
        for (int i = 1; i <= height; i++)
        {
            float k = i / (float)height;
            float x = baseX + MathF.Sin(t * 1.4f + phase + k * 4.2f) * amp * k * k;
            float y = MonoCanvas.Height - 1 - i;
            canvas.Line((int)MathF.Round(prevX), (int)MathF.Round(prevY),
                        (int)MathF.Round(x), (int)MathF.Round(y));
            prevX = x;
            prevY = y;
        }
    }

    private void SpawnBubble(float seconds)
    {
        for (int i = 0; i < MaxBubbles; i++)
        {
            if (_bubbleOn[i]) continue;

            _bubbleOn[i] = true;
            _bubbleX[i] = 6 + (float)_random.NextDouble() * (MonoCanvas.Width - 12);
            _bubbleY[i] = MonoCanvas.Height - 2;
            _bubbleR[i] = 1 + _random.Next(0, 2);
            _bubbleVy[i] = 7f + (float)_random.NextDouble() * 9f;
            _bubbleAmp[i] = 0.8f + (float)_random.NextDouble() * 1.7f;
            _bubblePhase[i] = (float)_random.NextDouble() * 6.28f;
            break;
        }

        _nextBubble = seconds + 1.6f + (float)_random.NextDouble() * 1.8f;
    }

    private void DrawBubbles(MonoCanvas canvas, float dt)
    {
        for (int i = 0; i < MaxBubbles; i++)
        {
            if (!_bubbleOn[i]) continue;

            _bubbleY[i] -= _bubbleVy[i] * dt;
            if (_bubbleY[i] < -5f)
            {
                _bubbleOn[i] = false;
                continue;
            }

            int x = (int)MathF.Round(_bubbleX[i] + MathF.Sin(_bubblePhase[i] + _bubbleY[i] * 0.13f) * _bubbleAmp[i]);
            int y = (int)MathF.Round(_bubbleY[i]);
            int r = (int)_bubbleR[i];

            if (r <= 1)
            {
                canvas.Set(x, y);
                continue;
            }

            canvas.Circle(x, y, r);
            if (r >= 3) canvas.Set(x - r + 1, y - r + 1);
        }
    }
}
