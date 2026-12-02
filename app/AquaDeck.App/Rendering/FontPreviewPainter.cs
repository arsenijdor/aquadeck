using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AquaDeck.Core.Drawing;
using AquaDeck.Core.Scenes;

namespace AquaDeck.App.Rendering;

/// <summary>
/// Малює символи рибки справжнім шрифтом (як Helvetica 8pt на платі) і віддає
/// готові однобітні маски в ядро — щоб прев'ю в каталозі збігалося з екранчиком.
/// Кожен символ рендериться один раз і кешується.
/// </summary>
public static class FontPreviewPainter
{
    private const string FontFamilyName = "Arial";
    private const double FontSize = 10.0;   // ~рядок 11 px, як helvR08
    private const int Cell = 24;

    private static readonly Dictionary<char, (int Width, int Height, bool[] Bits)> Cache = new();

    public static void Install()
    {
        AquariumSim.CharPainter = (MonoCanvas canvas, char ch, int x, int y) =>
        {
            if (!Cache.TryGetValue(ch, out (int Width, int Height, bool[] Bits) glyph))
            {
                glyph = Render(ch);
                Cache[ch] = glyph;
            }

            for (int j = 0; j < glyph.Height; j++)
            {
                for (int i = 0; i < glyph.Width; i++)
                {
                    if (glyph.Bits[j * glyph.Width + i]) canvas.Set(x + i, y + j);
                }
            }
        };
    }

    private static (int Width, int Height, bool[] Bits) Render(char ch)
    {
        var text = new FormattedText(
            ch.ToString(),
            System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(FontFamilyName),
            FontSize,
            Brushes.White,
            1.0);

        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawText(text, new Point(0, 0));
        }

        var bitmap = new RenderTargetBitmap(Cell, Cell, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var pixels = new byte[Cell * Cell * 4];
        bitmap.CopyPixels(pixels, Cell * 4, 0);

        // обрізаємо за контуром, щоб символ ставав на ту саму базову лінію, що й на платі
        int minX = Cell, minY = Cell, maxX = -1, maxY = -1;
        for (int y = 0; y < Cell; y++)
        {
            for (int x = 0; x < Cell; x++)
            {
                if (pixels[(y * Cell + x) * 4] > 110)
                {
                    if (x < minX) minX = x;
                    if (y < minY) minY = y;
                    if (x > maxX) maxX = x;
                    if (y > maxY) maxY = y;
                }
            }
        }

        if (maxX < 0) return (0, 0, Array.Empty<bool>());

        int width = maxX - minX + 1;
        int height = maxY - minY + 1;
        var bits = new bool[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                bits[y * width + x] = pixels[((y + minY) * Cell + (x + minX)) * 4] > 110;
            }
        }

        return (width, height, bits);
    }
}
