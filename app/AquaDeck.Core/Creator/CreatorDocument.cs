using AquaDeck.Core.Aqa;
using AquaDeck.Core.Drawing;

namespace AquaDeck.Core.Creator;

/// <summary>
/// Документ креатора: кадри 128x64 у форматі плати, активний кадр і тривалість кадру.
/// Уся логіка кадрів (додати, копіювати, видалити, переставити) — тут, щоб її можна було
/// перевірити без вікна й WPF.
/// </summary>
public sealed class CreatorDocument
{
    public const int MaxFrames = 150;

    private readonly List<byte[]> _frames = new() { new byte[MonoCanvas.ByteSize] };

    /// <summary>Тривалість кадру, мс. Одна на всю анімацію — так у AQD1.</summary>
    public int FrameMs { get; set; } = 33;

    public string Title { get; set; } = string.Empty;

    public IReadOnlyList<byte[]> Frames => _frames;

    public int Count => _frames.Count;

    public int ActiveIndex { get; private set; }

    public byte[] Active => _frames[ActiveIndex];

    public bool CanAdd => _frames.Count < MaxFrames;

    public bool CanDelete => _frames.Count > 1;

    public void Select(int index) =>
        ActiveIndex = Math.Clamp(index, 0, _frames.Count - 1);

    /// <summary>Новий кадр — після активного; активним стає він.</summary>
    public int Add()
    {
        if (!CanAdd) return ActiveIndex;
        _frames.Insert(ActiveIndex + 1, new byte[MonoCanvas.ByteSize]);
        ActiveIndex++;
        return ActiveIndex;
    }

    /// <summary>Копія активного кадру поруч (найчастіша дія: доопрацювати попередній).</summary>
    public int Copy()
    {
        if (!CanAdd) return ActiveIndex;
        _frames.Insert(ActiveIndex + 1, (byte[])Active.Clone());
        ActiveIndex++;
        return ActiveIndex;
    }

    /// <summary>Видаляє активний кадр; останній видалити не можна.</summary>
    public int Delete()
    {
        if (!CanDelete) return ActiveIndex;
        _frames.RemoveAt(ActiveIndex);
        ActiveIndex = Math.Clamp(ActiveIndex, 0, _frames.Count - 1);
        return ActiveIndex;
    }

    public void Move(int from, int to)
    {
        if (from == to) return;
        if ((uint)from >= _frames.Count || (uint)to >= _frames.Count) return;

        byte[] frame = _frames[from];
        _frames.RemoveAt(from);
        _frames.Insert(to, frame);
        ActiveIndex = to;
    }

    /// <summary>Додає кадр із готовим вмістом у кінець (генератор руху).</summary>
    public int Append(byte[] frame)
    {
        if (!CanAdd) return ActiveIndex;
        if (frame.Length != MonoCanvas.ByteSize)
            throw new ArgumentException("кадр має бути 1024 байти", nameof(frame));

        _frames.Insert(ActiveIndex + 1, frame);
        ActiveIndex++;
        return ActiveIndex;
    }

    public void ClearActive() => Array.Clear(Active);

    /// <summary>Блоб для плати й для файлу каталогу.</summary>
    public byte[] ToBlob() =>
        AnimationBlob.Encode(_frames, MonoCanvas.Width, MonoCanvas.Height, FrameMs);

    /// <summary>Документ із блоба (відкрити збережене).</summary>
    public static CreatorDocument FromBlob(byte[] blob, string title = "")
    {
        DecodedAnimation decoded = AnimationBlob.Decode(blob);
        var document = new CreatorDocument { FrameMs = decoded.DurationMs, Title = title };
        document._frames.Clear();
        document._frames.AddRange(decoded.Frames.Select(frame => (byte[])frame.Clone()));
        document.Select(0);
        return document;
    }

    /// <summary>Повний знімок для undo: кадри, активний індекс і тривалість.</summary>
    public Snapshot Capture() => new(
        _frames.Select(frame => (byte[])frame.Clone()).ToList(), ActiveIndex, FrameMs);

    public void Restore(Snapshot snapshot)
    {
        _frames.Clear();
        _frames.AddRange(snapshot.Frames.Select(frame => (byte[])frame.Clone()));
        ActiveIndex = Math.Clamp(snapshot.ActiveIndex, 0, _frames.Count - 1);
        FrameMs = snapshot.FrameMs;
    }

    public readonly record struct Snapshot(
        IReadOnlyList<byte[]> Frames, int ActiveIndex, int FrameMs);
}
