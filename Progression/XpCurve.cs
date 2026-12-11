using System;

namespace PathOfVrising.Progression;

public static class XpCurve
{
    public static int GetLevel(double experience)
    {
        if (experience < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(experience));
        }
        return (int)(0.1 * Math.Sqrt(experience));
    }

    public static double GetExperienceForLevel(int level)
    {
        if (level < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(level));
        }
        var scaledLevel = level / 0.1;
        return scaledLevel * scaledLevel;
    }
}