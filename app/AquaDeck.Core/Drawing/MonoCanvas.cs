namespace AquaDeck.Core.Drawing;

/// <summary>
/// Монохромне полотно 128x64, байти лежать так само, як їх чекає плата (XBM):
/// біт 0 у байті — крайній лівий піксель, рядок = 16 байт, рядки згори вниз.
/// </summary>
public sealed class MonoCanvas
{
    public const int Width = 128;
    public const int Height = 64;
    public const int Stride = Width / 8;
    public const int ByteSize = Stride * Height;

    private readonly byte[] _pixels;

    public MonoCanvas() => _pixels = new byte[ByteSize];

    /// <summary>
    /// Полотно поверх готового кадру (без копіювання) — креатор малює прямо в кадр
    /// і не платить за 1 КБ на кожен мазок.
    /// </summary>
    public MonoCanvas(byte[] pixels)
    {
        if (pixels.Length != ByteSize)
            throw new ArgumentException($"очікується {ByteSize} байт, отримано {pixels.Length}", nameof(pixels));
        _pixels = pixels;
    }

    public static MonoCanvas Wrap(byte[] pixels) => new(pixels);


    public void Clear() => Array.Clear(_pixels);

    public void Set(int x, int y)
    {
        if ((uint)x >= Width || (uint)y >= Height) return;
        _pixels[y * Stride + (x >> 3)] |= (byte)(1 << (x & 7));
    }

    public void Unset(int x, int y)
    {
        if ((uint)x >= Width || (uint)y >= Height) return;
        _pixels[y * Stride + (x >> 3)] &= (byte)~(1 << (x & 7));
    }

    public bool Get(int x, int y) =>
        (uint)x < Width && (uint)y < Height &&
        (_pixels[y * Stride + (x >> 3)] & (1 << (x & 7))) != 0;

    public void FillRect(int x, int y, int w, int h)
    {
        for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++)
                Set(x + i, y + j);
    }

    public void FrameRect(int x, int y, int w, int h)
    {
        for (int i = 0; i < w; i++) { Set(x + i, y); Set(x + i, y + h - 1); }
        for (int j = 0; j < h; j++) { Set(x, y + j); Set(x + w - 1, y + j); }
    }

    public void Line(int x0, int y0, int x1, int y1)
    {
        int dx = Math.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
        int dy = -Math.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
        int err = dx + dy;
        while (true)
        {
            Set(x0, y0);
            if (x0 == x1 && y0 == y1) break;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
        }
    }

    /// <summary>Кільце радіуса r (діаметр 2r+1) — як drawCircle в U8g2.</summary>
    public void Circle(int cx, int cy, int r)
    {
        int x = r, y = 0, err = 1 - r;
        while (x >= y)
        {
            Set(cx + x, cy + y); Set(cx + y, cy + x);
            Set(cx - y, cy + x); Set(cx - x, cy + y);
            Set(cx - x, cy - y); Set(cx - y, cy - x);
            Set(cx + y, cy - x); Set(cx + x, cy - y);
            y++;
            if (err < 0) err += 2 * y + 1;
            else { x--; err += 2 * (y - x) + 1; }
        }
    }

    /// <summary>Малює символ із рядків виду "..#..".</summary>
    public void Glyph(IReadOnlyList<string> rows, int x, int y)
    {
        for (int j = 0; j < rows.Count; j++)
        {
            string row = rows[j];
            for (int i = 0; i < row.Length; i++)
                if (row[i] == '#') Set(x + i, y + j);
        }
    }

    public byte[] ToBytes() => (byte[])_pixels.Clone();

    /// <summary>
    /// Буфер без копіювання — для гарячих шляхів (прев'ю сцени перемальовується 30 разів на секунду,
    /// копіювати 1 КБ на кадр немає сенсу). Змінювати вміст ззовні можна.
    /// </summary>
    public byte[] Buffer => _pixels;
}
