/// <summary>
/// Usine de profils de difficulté IA. Retourne un <see cref="AIDifficultyProfile"/> prêt à l'emploi
/// pour chaque niveau de difficulté.
/// </summary>
public static class AIDifficultyProfiles
{
    public static AIDifficultyProfile Get(AIDifficulty difficulty)
    {
        switch (difficulty)
        {
            case AIDifficulty.Easy:
                return new AIDifficultyProfile
                {
                    difficulty            = AIDifficulty.Easy,
                    thinkDelaySeconds     = 0.3f,
                    actionDelaySeconds    = 0.2f,
                    aggressiveness        = 0.3f,
                    healThreshold         = 0.2f,
                    passiveAware          = false,
                    optimizesPositioning  = false,
                    lookAheadTurns        = 0
                };

            case AIDifficulty.Normal:
                return new AIDifficultyProfile
                {
                    difficulty            = AIDifficulty.Normal,
                    thinkDelaySeconds     = 0.6f,
                    actionDelaySeconds    = 0.4f,
                    aggressiveness        = 0.6f,
                    healThreshold         = 0.4f,
                    passiveAware          = false,
                    optimizesPositioning  = true,
                    lookAheadTurns        = 1
                };

            case AIDifficulty.Hard:
                return new AIDifficultyProfile
                {
                    difficulty            = AIDifficulty.Hard,
                    thinkDelaySeconds     = 1.0f,
                    actionDelaySeconds    = 0.6f,
                    aggressiveness        = 0.8f,
                    healThreshold         = 0.6f,
                    passiveAware          = true,
                    optimizesPositioning  = true,
                    lookAheadTurns        = 2
                };

            default:
                return Get(AIDifficulty.Normal);
        }
    }
}
