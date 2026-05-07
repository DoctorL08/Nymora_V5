using System.Collections.Generic;

/// <summary>
/// Phase 5.4 — Table statique mappant un identifiant d'achievement à son bonus Nymos.
/// Consultée par <see cref="AchievementRewardListener"/> au déblocage d'un achievement.
/// Les ids correspondent à ceux définis dans <c>AchievementCatalog</c>.
/// </summary>
public static class AchievementRewards
{
    /// <summary>
    /// Table id achievement → bonus Nymos accordé lors du déblocage.
    /// Ids correspondent à ceux définis dans AchievementCatalog.
    /// </summary>
    static readonly Dictionary<string, int> s_rewards = new Dictionary<string, int>
    {
        { "first_blood",     25  },
        { "fighter_10",      50  },
        { "veteran_50",      200 },
        { "polyvalence",     100 },
        { "promotion_or",    75  },
        { "maitre_diamant",  250 },
    };

    /// <summary>Retourne le bonus Nymos pour un achievement donné, ou 0 si l'id n'a pas de récompense définie.</summary>
    public static int GetReward(string achievementId)
    {
        if (string.IsNullOrEmpty(achievementId)) return 0;
        return s_rewards.TryGetValue(achievementId, out int reward) ? reward : 0;
    }
}
