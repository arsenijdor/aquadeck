using AquaDeck.Core.Drawing;

namespace AquaDeck.Core.Scenes;

/// <summary>
/// Сцена «відскок»: квадратик летить і відбивається від чотирьох країв. Швидкості та розмір
/// взято з прошивки (42 і 29 px/с, 6x6), тому прев'ю повторює плату.
/// </summary>
public sealed class BounceSim : SceneSimulator
{
    private const int Size = 6;
    private const float StartVX = 42f;
    private const float StartVY = 29f;

    private float _x = 10f;
    private float _y = 10f;
    private float _vx = StartVX;
    private float _vy = StartVY;

    public override string Id => "bounce";

    public override void Draw(MonoCanvas canvas, float seconds, float dt)
    {
        _x += _vx * dt;
        _y += _vy * dt;

        if (_x <= 0f) { _x = 0f; _vx = MathF.Abs(_vx); }
        if (_x >= MonoCanvas.Width - Size) { _x = MonoCanvas.Width - Size; _vx = -MathF.Abs(_vx); }
        if (_y <= 0f) { _y = 0f; _vy = MathF.Abs(_vy); }
        if (_y >= MonoCanvas.Height - Size) { _y = MonoCanvas.Height - Size; _vy = -MathF.Abs(_vy); }

        canvas.FillRect((int)MathF.Round(_x), (int)MathF.Round(_y), Size, Size);
    }
}
