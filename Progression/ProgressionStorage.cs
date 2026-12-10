using System.Text.Json;
using System.IO;

namespace PathOfVrising.Progression;

public static class ProgressionStorage
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true
    };

    public static string Serialize(PlayerProgress progress)
    {
        return JsonSerializer.Serialize(progress, Options);
    }

    public static PlayerProgress Deserialize(string json)
    {
        var progress = JsonSerializer.Deserialize<PlayerProgress>(json, Options);

        if (progress is null)
        {
            throw new System.IO.InvalidDataException("Zapis nie zawiera danych postaci.");
        }

        if (progress.Level < 0)
        {
            throw new System.IO.InvalidDataException("Zapis zawiera ujemny poziom.");
        }
        return progress;
    }

    public static void Save(string filePath, PlayerProgress progress)
    {
        if (progress.Level < 0)
        {
            throw new System.ArgumentOutOfRangeException(nameof(progress), "Nie można zapisać ujemnego poziomu.");
        }
        var fullPath = Path.GetFullPath(filePath);
        var directory = Path.GetDirectoryName(fullPath);

        Directory.CreateDirectory(directory!);

        var json = Serialize(progress);
        var temporaryPath = fullPath + ".tmp";

        File.WriteAllText(temporaryPath, json);
        File.Move(temporaryPath, fullPath, overwrite: true);
    }

    public static PlayerProgress Load(string filePath)
    {
        if (!File.Exists(filePath))
        {
            return new PlayerProgress();
        }

        var json = File.ReadAllText(filePath);
        return Deserialize(json);
    }
}