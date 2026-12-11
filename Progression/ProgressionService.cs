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

            if (progress.Experience == 0 && progress.Level > 0)
            {
                progress.Experience = XpCurve.GetExperienceForLevel(progress.Level);
                ProgressionStorage.Save(filePath, progress);
            }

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

        var experience = XpCurve.GetExperienceForLevel(level);
        SetExperience(playerId, experience);
    }

    public static PlayerProgress GrantExperience(string playerId, double amount)
    {
        if (double.IsNaN(amount) || double.IsInfinity(amount) || amount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Przyznawana ilość XP musi być dodatnia i skończona");
        }

        var progress = GetOrCreate(playerId);
        var newExperience = progress.Experience + amount;

        SetExperience(playerId, newExperience);

        return progress;
    }

    public static PlayerProgress GrantNormalMobExperience(string playerId, int mobLevel, double mobMaxHealth)
    {
        var progress = GetOrCreate(playerId);
        var amount = XpRewardCalculator.CalculateNormalMobExperience(mobLevel, mobMaxHealth, progress.Level);

        if (amount <= 0)
        {
            return progress;
        }
        return GrantExperience(playerId, amount);
    }    

    public static void ResetLevel(string playerId)
    {
        SetLevel(playerId, 0);
    }

    public static void SetExperience(string playerId, double experience)
    {
        if (experience < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(experience), "Doświadczenie nie może być ujemne.");
        }

        var progress = GetOrCreate(playerId);
        var updatedProgress = new PlayerProgress
        {
            Experience = experience,
            Level = XpCurve.GetLevel(experience)
        };

        ProgressionStorage.Save(GetSavePath(playerId), updatedProgress);
        progress.Experience = updatedProgress.Experience;
        progress.Level = updatedProgress.Level;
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