using UnityEngine;

/// <summary>
/// Phase 5.1 — Calculateur de récompense XP pour la fin d'un combat Ranked.
///
/// Classe statique pure (aucun état, aucune dépendance Unity hors <see cref="Mathf"/>).
/// Les constantes exposées permettent l'équilibrage par le game design sans modifier
/// la logique. La méthode <see cref="Calculate"/> est l'unique point d'entrée.
/// </summary>
public static class XPRewardCalculator
{
    public const int VictoryXP = 50;
    public const int DefeatXP  = 15;
    public const int ForfeitXP = 5;
    public const int DurationBonusPerStep = 10;
    public const int DurationStepInTurns  = 5;
    public const int MaxDurationBonus     = 30;

    /// <summary>
    /// Calcule l'XP gagnée par un joueur en fin de combat Ranked.
    ///
    /// Règle de priorité : si <paramref name="isForfeit"/> est vrai, retourne immédiatement
    /// <see cref="ForfeitXP"/> (le forfait écrase tout). Sinon, base = <see cref="VictoryXP"/>
    /// ou <see cref="DefeatXP"/> selon <paramref name="isVictory"/>, plus un bonus de durée
    /// de <see cref="DurationBonusPerStep"/> XP par tranche complète de
    /// <see cref="DurationStepInTurns"/> tours, plafonné à <see cref="MaxDurationBonus"/>.
    /// </summary>
    /// <param name="isVictory">True si le joueur a gagné le combat.</param>
    /// <param name="isForfeit">True si l'XP s'applique au joueur qui a abandonné.</param>
    /// <param name="turnCount">Nombre de tours joués pendant le combat (utilisé pour le bonus durée).</param>
    /// <returns>XP totale à attribuer, valeur >= 0.</returns>
    public static int Calculate(bool isVictory, bool isForfeit, int turnCount)
    {
        if (isForfeit) return ForfeitXP;

        int baseXP = isVictory ? VictoryXP : DefeatXP;

        int steps = Mathf.Max(0, turnCount / DurationStepInTurns);
        int bonus = Mathf.Min(steps * DurationBonusPerStep, MaxDurationBonus);

        return baseXP + bonus;
    }
}
