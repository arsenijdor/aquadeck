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
        int frames = Math.Min(animation.Frames.Count, 150);
        int duration = animation.DurationsMs.Count > 0
            ? (int)Math.Round(animation.DurationsMs.Average())
            : 33;
        if (duration < 10) duration = 33;

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        writer.Write(new[] { (byte)'A', (byte)'Q', (byte)'D', (byte)'1' });
        writer.Write((ushort)frames);
        writer.Write((ushort)animation.Width);
        writer.Write((ushort)animation.Height);
        writer.Write((ushort)duration);

        for (int i = 0; i < frames; i++)
        {
            byte[] packed = RleEncode(animation.Frames[i]);
            writer.Write((ushort)packed.Length);
            writer.Write(packed);
        }

        writer.Flush();
        return stream.ToArray();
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
