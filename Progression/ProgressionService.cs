using System;
using System.Collections.Generic;

namespace PathOfVrising.Progression;

public static class ProgressionService
{
    private static readonly Dictionary<string, PlayerProgress> Players = new();

    private static string _saveDirectory = string.Empty;

    public static void Initialize(string saveDirectory)
    {
        if (string.IsNullOrWhiteSpace(saveDirectory))
        {
            throw new ArgumentException("Katalog zapisu nie może być pusty.", nameof(saveDirectory));
        }

        var fullPath = System.IO.Path.GetFullPath(saveDirectory);
        System.IO.Directory.CreateDirectory(fullPath);

        Players.Clear();
        _saveDirectory = fullPath;
    }

    public static void Shutdown()
    {
        Players.Clear();
        _saveDirectory = string.Empty;
    }

    public static PlayerProgress GetOrCreate(string playerId)
    {
        var filePath = GetSavePath(playerId);

        if (!Players.TryGetValue(playerId, out var progress))
        {
            progress = ProgressionStorage.Load(filePath);
            Players.Add(playerId, progress);
        }
        return progress;
    }

    public static void SetLevel(string playerId, int level)
    {
        if (level < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(level), "Poziom nie moze być ujemny");
        }

        var progress = GetOrCreate(playerId);
        var updatedProgress = new PlayerProgress
        {
            Level = level
        };

        ProgressionStorage.Save(GetSavePath(playerId), updatedProgress);
        progress.Level = updatedProgress.Level;
    }

    public static void ResetLevel(string playerId)
    {
        SetLevel(playerId, 0);
    }

    private static string GetSavePath(string playerId)
    {
        if (string.IsNullOrWhiteSpace(_saveDirectory))
        {
            throw new InvalidOperationException("Serwis progresji nie został zainicjowany.");
        }

        if(!ulong.TryParse(playerId, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _))
        {
            throw new ArgumentException("Identyfikator gracza musi być liczbą.", nameof(playerId));
        }
        return System.IO.Path.Combine(_saveDirectory, playerId + ".json");
    }
}