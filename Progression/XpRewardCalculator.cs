using System;

namespace PathOfVrising.Progression;

public static class XpRewardCalculator
{
    private const double UnitLevelMultiplier = 7.5;
    private const double LevelScalingMultiplier = 0.05;

    public static double CalculateNormalMobExperience(int mobLevel, double mobMaxHealth, int playerLevel)
    {
        if (mobLevel < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(mobLevel));
        }
        if (playerLevel < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(playerLevel));
        }
        if(double.IsNaN(mobMaxHealth) || double.IsInfinity(mobMaxHealth) || mobMaxHealth < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(mobMaxHealth));
        }

        var healthBonus = Math.Floor(mobMaxHealth / 2.5);
        var reward = mobLevel * UnitLevelMultiplier + healthBonus;

        var levelDifference = playerLevel - mobLevel;
        if (levelDifference > 0)
        {
            reward *= Math.Exp(-LevelScalingMultiplier * levelDifference);
        }

        return reward;

    }
}