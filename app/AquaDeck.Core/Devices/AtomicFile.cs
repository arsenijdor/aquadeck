namespace AquaDeck.Core.Devices;

/// <summary>
/// Запис файлу «через тимчасовий»: якщо застосунок упаде посеред запису, старий
/// device.json (з ключем прив'язки) лишиться цілим, а не перетвориться на обрізаний json.
/// </summary>
internal static class AtomicFile
{
    public static void WriteAllText(string path, string text)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        string temporary = path + ".tmp";
        File.WriteAllText(temporary, text);

        try
        {
            if (File.Exists(path))
            {
                File.Replace(temporary, path, destinationBackupFileName: null);
            }
            else
            {
                File.Move(temporary, path);
            }
        }
        catch (IOException)
        {
            // Replace вимагає NTFS і прав; у крайньому разі просто перезаписуємо
            File.Move(temporary, path, overwrite: true);
        }
    }
}
