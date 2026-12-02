namespace AquaDeck.Core.Flashing;

/// <summary>Порівняння версій виду "2.0.0": потрібно, щоб не прошивати плату, якщо прошивка вже свіжа.</summary>
public static class FirmwareVersion
{
    public static int Compare(string left, string right)
    {
        int[] a = Parse(left);
        int[] b = Parse(right);
        int length = Math.Max(a.Length, b.Length);

        for (int i = 0; i < length; i++)
        {
            int x = i < a.Length ? a[i] : 0;
            int y = i < b.Length ? b[i] : 0;
            if (x != y) return x.CompareTo(y);
        }

        return 0;
    }

    public static bool IsAtLeast(string current, string required) => Compare(current, required) >= 0;

    private static int[] Parse(string version) =>
        version.Split('.', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => int.TryParse(part, out int value) ? value : 0)
            .ToArray();
}
