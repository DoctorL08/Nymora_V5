using UnityEngine;

/// <summary>
/// Classe statique pure — courbe d'XP du leveling Phase 5.1 de Nymora.
///
/// Définit la progression d'XP par niveau (1..50) selon une courbe géométrique
/// de base 1.15 et expose les helpers de conversion totalXP ↔ niveau.
///
/// Formule : XP requise pour passer le niveau N → N+1 = round(BaseXPPerLevel * XPCurveBase^(N-1)).
/// GetTotalXPForLevel(1) = 0 (début du jeu, aucun XP cumulé requis).
/// </summary>
public static class ClassProgression
{
    public const int MinLevel = 1;
    public const int MaxLevel = 50;
    public const int BaseXPPerLevel = 100;
    public const float XPCurveBase = 1.15f;

    /// <summary>
    /// XP à ajouter pour passer currentLevel → currentLevel+1.
    /// Retourne 0 si currentLevel >= MaxLevel. Clamp currentLevel à MinLevel s'il est inférieur.
    /// </summary>
    public static int GetXPRequiredForLevelUp(int currentLevel)
    {
        if (currentLevel < MinLevel) currentLevel = MinLevel;
        if (currentLevel >= MaxLevel) return 0;
        return Mathf.RoundToInt(BaseXPPerLevel * Mathf.Pow(XPCurveBase, currentLevel - 1));
    }

    /// <summary>
    /// XP cumulé requis pour atteindre le DÉBUT de targetLevel.
    /// GetTotalXPForLevel(1) = 0, GetTotalXPForLevel(2) = 100.
    /// targetLevel est clampé entre MinLevel et MaxLevel.
    /// </summary>
    public static int GetTotalXPForLevel(int targetLevel)
    {
        if (targetLevel < MinLevel) targetLevel = MinLevel;
        if (targetLevel > MaxLevel) targetLevel = MaxLevel;

        int total = 0;
        for (int k = MinLevel; k < targetLevel; k++)
        {
            total += GetXPRequiredForLevelUp(k);
        }
        return total;
    }

    /// <summary>
    /// Niveau atteint avec un XP cumulé donné, clampé entre MinLevel et MaxLevel.
    /// </summary>
    public static int GetLevelFromTotalXP(int totalXP)
    {
        if (totalXP <= 0) return MinLevel;

        int level = MinLevel;
        int accumulated = 0;
        while (level < MaxLevel)
        {
            int needed = GetXPRequiredForLevelUp(level);
            if (accumulated + needed > totalXP) break;
            accumulated += needed;
            level++;
        }
        return level;
    }

    /// <summary>
    /// XP gagné dans le niveau actuel (depuis le début de ce niveau).
    /// Retourne 0 si le niveau max est atteint.
    /// </summary>
    public static int GetXPInCurrentLevel(int totalXP)
    {
        int currentLevel = GetLevelFromTotalXP(totalXP);
        if (currentLevel >= MaxLevel) return 0;
        return totalXP - GetTotalXPForLevel(currentLevel);
    }

    /// <summary>
    /// XP restant pour atteindre le niveau suivant.
    /// Retourne 0 si le niveau max est atteint.
    /// </summary>
    public static int GetXPToNextLevel(int totalXP)
    {
        int currentLevel = GetLevelFromTotalXP(totalXP);
        if (currentLevel >= MaxLevel) return 0;
        return GetXPRequiredForLevelUp(currentLevel) - GetXPInCurrentLevel(totalXP);
    }
}
