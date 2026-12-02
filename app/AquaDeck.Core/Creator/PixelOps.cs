using AquaDeck.Core.Drawing;

namespace AquaDeck.Core.Creator;

/// <summary>Як фарбує інструмент: суцільно або через піксель (дизеринг 50 %).</summary>
public enum BrushPattern
{
    Solid = 0,
    Dither50 = 1,
}

/// <summary>
/// Примітиви малювання по кадру 128x64. Працюють із тим самим XBM-розкладом, що й плата,
/// тому жодних конвертацій між «екраном» і «файлом» немає.
/// </summary>
public static class PixelOps
{
    public static void Stamp(
        byte[] frame, int x, int y, int size, bool erase, BrushPattern pattern = BrushPattern.Solid)
    {
        int half = size / 2;
        int fromX = size % 2 == 0 ? x - half + 1 : x - half;
        int fromY = size % 2 == 0 ? y - half + 1 : y - half;

        var canvas = new FrameWriter(frame);
        for (int j = 0; j < size; j++)
        {
            for (int i = 0; i < size; i++)
            {
                int px = fromX + i, py = fromY + j;
                if (pattern == BrushPattern.Dither50 && ((px + py) & 1) == 1) continue;
                if (erase) canvas.Unset(px, py);
                else canvas.Set(px, py);
            }
        }
    }

    /// <summary>Лінія товщиною size — ставимо штамп у кожній точці алгоритму Брезенхема.</summary>
    public static void Line(
        byte[] frame, int x0, int y0, int x1, int y1, int size, bool erase,
        BrushPattern pattern = BrushPattern.Solid)
    {
        int dx = Math.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
        int dy = -Math.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
        int err = dx + dy;

        while (true)
        {
            Stamp(frame, x0, y0, size, erase, pattern);
            if (x0 == x1 && y0 == y1) break;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
        }
    }

    /// <summary>Порожній прямокутник по двох кутах.</summary>
    public static void Rectangle(
        byte[] frame, int x0, int y0, int x1, int y1, int size, bool erase,
        BrushPattern pattern = BrushPattern.Solid)
    {
        int left = Math.Min(x0, x1), right = Math.Max(x0, x1);
        int top = Math.Min(y0, y1), bottom = Math.Max(y0, y1);

        Line(frame, left, top, right, top, size, erase, pattern);
        Line(frame, right, top, right, bottom, size, erase, pattern);
        Line(frame, right, bottom, left, bottom, size, erase, pattern);
        Line(frame, left, bottom, left, top, size, erase, pattern);
    }

    /// <summary>Порожній еліпс, вписаний у прямокутник.</summary>
    public static void Ellipse(
        byte[] frame, int x0, int y0, int x1, int y1, int size, bool erase,
        BrushPattern pattern = BrushPattern.Solid)
    {
        int left = Math.Min(x0, x1), right = Math.Max(x0, x1);
        int top = Math.Min(y0, y1), bottom = Math.Max(y0, y1);
        int cx = (left + right) / 2, cy = (top + bottom) / 2;
        int rx = Math.Max(1, (right - left) / 2), ry = Math.Max(1, (bottom - top) / 2);

        double step = 1.0 / Math.Max(rx, ry);
        for (double angle = 0; angle < Math.PI * 2; angle += step)
        {
            int px = cx + (int)Math.Round(rx * Math.Cos(angle));
            int py = cy + (int)Math.Round(ry * Math.Sin(angle));
            Stamp(frame, px, py, size, erase, pattern);
        }
    }

    /// <summary>Заливка зв'язаної області (4 сусіди), як «ведро» у Paint.</summary>
    public static void FloodFill(byte[] frame, int x, int y, bool erase)
    {
        if ((uint)x >= MonoCanvas.Width || (uint)y >= MonoCanvas.Height) return;

        var canvas = new FrameWriter(frame);
        if (canvas.Get(x, y) != erase) return;   // уже такий колір — нічого робити

        var queue = new Queue<(int X, int Y)>();
        queue.Enqueue((x, y));
        canvas.Toggle(x, y, erase);   // ставимо одразу, інакше піксель потрапить у чергу двічі

        while (queue.Count > 0)
        {
            (int cx, int cy) = queue.Dequeue();
            foreach ((int nx, int ny) in Neighbours(cx, cy))
            {
                if ((uint)nx >= MonoCanvas.Width || (uint)ny >= MonoCanvas.Height) continue;
                if (canvas.Get(nx, ny) != erase) continue;
                canvas.Toggle(nx, ny, erase);
                queue.Enqueue((nx, ny));
            }
        }
    }

    /// <summary>Перенос области: білі пікселі копіюються в інший кадр (чорне там не стирається).</summary>
    public static void CopyRegion(
        byte[] source, byte[] target, int x, int y, int width, int height)
    {
        var from = new FrameWriter(source);
        var to = new FrameWriter(target);

        for (int j = 0; j < height; j++)
        {
            for (int i = 0; i < width; i++)
            {
                if (from.Get(x + i, y + j)) to.Set(x + i, y + j);
            }
        }
    }

    /// <summary>Стирає область в кадрі — «вирізали» після перенесення.</summary>
    public static void ClearRegion(byte[] frame, int x, int y, int width, int height)
    {
        var writer = new FrameWriter(frame);
        for (int j = 0; j < height; j++)
        {
            for (int i = 0; i < width; i++) writer.Unset(x + i, y + j);
        }
    }

    /// <summary>Вирізає область у окремий 1-бітний «спрайт» (той самий XBM-розклад, початок у 0,0).</summary>
    public static byte[] ExtractRegion(byte[] frame, int x, int y, int width, int height)
    {
        var sprite = new byte[MonoCanvas.ByteSize];
        var from = new FrameWriter(frame);
        var to = new FrameWriter(sprite);

        for (int j = 0; j < height; j++)
        {
            for (int i = 0; i < width; i++)
            {
                if (from.Get(x + i, y + j)) to.Set(i, j);
            }
        }

        return sprite;
    }

    /// <summary>Накладає спрайт на кадр (біле додається, чорне нічого не робить).</summary>
    public static void OrBitmap(byte[] frame, byte[] sprite, int x, int y)
    {
        var from = new FrameWriter(sprite);
        var to = new FrameWriter(frame);

        for (int j = 0; j < MonoCanvas.Height; j++)
        {
            for (int i = 0; i < MonoCanvas.Width; i++)
            {
                if (from.Get(i, j)) to.Set(x + i, y + j);
            }
        }
    }

    /// <summary>Прибирає спрайт із кадру — щоб отримати «фон без об'єкта».</summary>
    public static void RemoveBitmap(byte[] frame, byte[] sprite, int x, int y)
    {
        var from = new FrameWriter(sprite);
        var to = new FrameWriter(frame);

        for (int j = 0; j < MonoCanvas.Height; j++)
        {
            for (int i = 0; i < MonoCanvas.Width; i++)
            {
                if (from.Get(i, j)) to.Unset(x + i, y + j);
            }
        }
    }

    /// <summary>Скільки білих пікселів у кадрі.</summary>
    public static int CountPixels(byte[] frame)
    {
        int count = 0;
        foreach (byte value in frame) count += System.Numerics.BitOperations.PopCount(value);
        return count;
    }

    private static IEnumerable<(int, int)> Neighbours(int x, int y)
    {
        yield return (x + 1, y);
        yield return (x - 1, y);
        yield return (x, y + 1);
        yield return (x, y - 1);
    }

    /// <summary>Плоский доступ до кадру — щоб не створювати MonoCanvas на кожен піксель.</summary>
    private readonly struct FrameWriter
    {
        private readonly byte[] _frame;

        public FrameWriter(byte[] frame) => _frame = frame;

        public bool Get(int x, int y) =>
            (uint)x < MonoCanvas.Width && (uint)y < MonoCanvas.Height &&
            (_frame[y * MonoCanvas.Stride + (x >> 3)] & (1 << (x & 7))) != 0;

        public void Set(int x, int y)
        {
            if ((uint)x >= MonoCanvas.Width || (uint)y >= MonoCanvas.Height) return;
            _frame[y * MonoCanvas.Stride + (x >> 3)] |= (byte)(1 << (x & 7));
        }

        public void Unset(int x, int y)
        {
            if ((uint)x >= MonoCanvas.Width || (uint)y >= MonoCanvas.Height) return;
            _frame[y * MonoCanvas.Stride + (x >> 3)] &= (byte)~(1 << (x & 7));
        }

        public void Toggle(int x, int y, bool erase)
        {
            if (erase) Unset(x, y);
            else Set(x, y);
        }
    }
}
