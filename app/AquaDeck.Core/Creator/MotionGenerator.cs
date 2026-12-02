using AquaDeck.Core.Drawing;

namespace AquaDeck.Core.Creator;

public enum MotionMode
{
    /// <summary>Рівно в один бік; біля краю зупиняється.</summary>
    Linear,

    /// <summary>Відскакує від країв — як кулька або DVD-логотип.</summary>
    Bounce,
}

/// <summary>
/// Генератор руху: бере виділений спрайт і домальовує кадри, де він стоїть на новому місці.
/// Саме це знімає потребу двигати об'єкт на піксель руками в кожному кадрі.
/// </summary>
public static class MotionGenerator
{
    /// <summary>
    /// Додає кадри після активного. Повертає кількість створених кадрів.
    /// trail = true — кожен кадр малюється поверх попереднього (слід), інакше фон чистий.
    /// </summary>
    public static int Generate(
        CreatorDocument document,
        byte[] sprite,
        int spriteWidth,
        int spriteHeight,
        int startX,
        int startY,
        MotionMode mode,
        int stepX,
        int stepY,
        int frames,
        bool trail)
    {
        if (frames < 2 || spriteWidth <= 0 || spriteHeight <= 0) return 0;
        if (stepX == 0 && stepY == 0) return 0;

        int maxX = MonoCanvas.Width - spriteWidth;
        int maxY = MonoCanvas.Height - spriteHeight;

        // фон — поточний кадр без об'єкта, інакше об'єкт розмножиться по всьому руху
        byte[] background = (byte[])document.Active.Clone();
        PixelOps.RemoveBitmap(background, sprite, startX, startY);

        int x = startX, y = startY, dx = stepX, dy = stepY;
        byte[] previous = document.Active;
        int added = 0;

        for (int i = 1; i < frames && document.CanAdd; i++)
        {
            if (mode == MotionMode.Linear)
            {
                x = Math.Clamp(x + dx, 0, Math.Max(0, maxX));
                y = Math.Clamp(y + dy, 0, Math.Max(0, maxY));
            }
            else
            {
                (x, dx) = Reflect(x, dx, spriteWidth, MonoCanvas.Width);
                (y, dy) = Reflect(y, dy, spriteHeight, MonoCanvas.Height);
            }

            byte[] frame = trail ? (byte[])previous.Clone() : (byte[])background.Clone();
            PixelOps.OrBitmap(frame, sprite, x, y);

            document.Append(frame);
            previous = frame;
            added++;
        }

        return added;
    }

    /// <summary>Один крок відскоку: позиція лишається в межах, напрямок перевертається на краю.</summary>
    private static (int Position, int Direction) Reflect(int position, int direction, int size, int limit)
    {
        int max = limit - size;
        if (max <= 0) return (0, -direction);

        int next = position + direction;
        int guard = 0;

        while ((next < 0 || next > max) && guard++ < 8)
        {
            if (next < 0)
            {
                next = -next;
                direction = -direction;
            }
            else if (next > max)
            {
                next = 2 * max - next;
                direction = -direction;
            }
        }

        return (Math.Clamp(next, 0, max), direction);
    }
}
