using AquaDeck.Core.Models;

namespace AquaDeck.Core.Aqa;

/// <summary>
/// Блоб анімації для плати: заголовок AQD1 + кадри в RLE.
/// Формат: magic(4) frames(u16) width(u16) height(u16) duration(u16),
/// далі на кожен кадр: довжина(u16) + RLE-дані.
/// RLE: байт 0x00..0x7F — скопіювати N+1 байт, 0x80..0xFF — повторити N-0x7F разів.
/// </summary>
public static class AnimationBlob
{
    private const int MaxFrameBytes = 1024 * 2;

    public static byte[] Encode(AnimationInfo animation)
    {
        int duration = animation.DurationsMs.Count > 0
            ? (int)Math.Round(animation.DurationsMs.Average())
            : 33;
        return Encode(animation.Frames, animation.Width, animation.Height, duration);
    }

    /// <summary>Блоб із сирих кадрів — шлях креатора: у нього немає AnimationInfo.</summary>
    public static byte[] Encode(
        IReadOnlyList<byte[]> frames, int width, int height, int durationMs)
    {
        int count = Math.Min(frames.Count, 150);
        if (durationMs < 10) durationMs = 33;

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        writer.Write(new[] { (byte)'A', (byte)'Q', (byte)'D', (byte)'1' });
        writer.Write((ushort)count);
        writer.Write((ushort)width);
        writer.Write((ushort)height);
        writer.Write((ushort)durationMs);

        for (int i = 0; i < count; i++)
        {
            byte[] packed = RleEncode(frames[i]);
            writer.Write((ushort)packed.Length);
            writer.Write(packed);
        }

        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>
    /// Розбір блоба назад у кадри — щоб показати в каталозі те, що зберіг креатор.
    /// Хибний заголовок або обірваний файл — FormatException, а не тихе сміття.
    /// </summary>
    public static DecodedAnimation Decode(byte[] blob)
    {
        if (blob.Length < 12 || blob[0] != 'A' || blob[1] != 'Q' || blob[2] != 'D' || blob[3] != '1')
            throw new FormatException("not an AQD1 blob");

        int frames = BitConverter.ToUInt16(blob, 4);
        int width = BitConverter.ToUInt16(blob, 6);
        int height = BitConverter.ToUInt16(blob, 8);
        int duration = BitConverter.ToUInt16(blob, 10);
        if (frames is 0 or > 150 || width != 128 || height != 64)
            throw new FormatException($"bad header {frames}x{width}x{height}");

        var result = new List<byte[]>(frames);
        int offset = 12;

        for (int i = 0; i < frames; i++)
        {
            if (offset + 2 > blob.Length) throw new FormatException("truncated frame table");
            int length = BitConverter.ToUInt16(blob, offset);
            offset += 2;
            if (length == 0 || offset + length > blob.Length) throw new FormatException("truncated frame");
            result.Add(RleDecode(blob.AsSpan(offset, length), 1024));
            offset += length;
        }

        return new DecodedAnimation(width, height, duration, result);
    }

    public static byte[] RleDecode(ReadOnlySpan<byte> data, int expectedSize)
    {
        var output = new byte[expectedSize];
        int written = 0, i = 0;

        while (i < data.Length && written < expectedSize)
        {
            byte control = data[i++];
            if (control < 0x80)
            {
                int count = control + 1;
                for (int k = 0; k < count && i < data.Length && written < expectedSize; k++)
                    output[written++] = data[i++];
            }
            else
            {
                int count = control - 0x7F;
                if (i >= data.Length) break;
                byte value = data[i++];
                for (int k = 0; k < count && written < expectedSize; k++)
                    output[written++] = value;
            }
        }

        return output;
    }

    public static byte[] RleEncode(byte[] data)
    {
        using var output = new MemoryStream();
        int i = 0;

        while (i < data.Length)
        {
            int run = 1;
            while (i + run < data.Length && data[i + run] == data[i] && run < 128) run++;

            if (run >= 3)
            {
                output.WriteByte((byte)(0x7F + run));
                output.WriteByte(data[i]);
                i += run;
                continue;
            }

            var literal = new List<byte>(128);
            int k = i;
            while (k < data.Length && literal.Count < 128)
            {
                int next = 1;
                while (k + next < data.Length && data[k + next] == data[k] && next < 128) next++;
                if (next >= 3) break;
                literal.Add(data[k]);
                k++;
            }

            if (literal.Count == 0)
            {
                // захист від зациклення: довгий прогін уже оброблено вище
                literal.Add(data[i]);
                k = i + 1;
            }

            output.WriteByte((byte)(literal.Count - 1));
            foreach (byte b in literal) output.WriteByte(b);
            i = k;
        }

        return output.ToArray();
    }

    public static bool IsValidFrame(byte[] packed) => packed.Length > 0 && packed.Length <= MaxFrameBytes;
}
