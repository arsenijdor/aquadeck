using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AquaDeck.Core.Drawing;

namespace AquaDeck.App.Rendering;

/// <summary>
/// Перетворює кадр із формату плати (1 біт, XBM) на картинку для інтерфейсу.
/// Bgra32 вибрано спеціально: жодних палітр і питань «який біт перший».
/// </summary>
public static class FrameBitmap
{
    public const int PixelBytes = MonoCanvas.Width * MonoCanvas.Height * 4;

    public static WriteableBitmap Create() =>
        new(MonoCanvas.Width, MonoCanvas.Height, 96, 96, PixelFormats.Bgra32, null);

    public static void Write(WriteableBitmap bitmap, byte[] frame, byte[] scratch)
    {
        int w = MonoCanvas.Width, h = MonoCanvas.Height, stride = MonoCanvas.Stride;

        for (int y = 0; y < h; y++)
        {
            int rowBit = y * stride;
            int rowPixel = y * w * 4;
            for (int x = 0; x < w; x++)
            {
                bool on = (frame[rowBit + (x >> 3)] & (1 << (x & 7))) != 0;
                byte v = on ? (byte)0xFF : (byte)0x00;
                int i = rowPixel + x * 4;
                scratch[i] = v;
                scratch[i + 1] = v;
                scratch[i + 2] = v;
                scratch[i + 3] = 0xFF;
            }
        }

        bitmap.WritePixels(new Int32Rect(0, 0, w, h), scratch, w * 4, 0);
    }
}
