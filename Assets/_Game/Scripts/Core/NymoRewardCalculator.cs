using UnityEngine;

/// <summary>
/// Phase 5.4 — Calculateur de récompense en Nymos pour la fin d'un combat Ranked.
///
/// Classe statique pure (aucun état, aucune dépendance Unity hors <see cref="Mathf"/>).
/// Les constantes exposées permettent l'équilibrage par le game design sans modifier
/// la logique. La méthode <see cref="Calculate"/> est l'unique point d'entrée.
/// </summary>
public static class NymoRewardCalculator
{
    public const int VictoryNymos = 30;
    public const int DefeatNymos  = 10;
    public const int ForfeitNymos = 5;
    public const int DurationBonusPerStep = 5;
    public const int DurationStepInTurns  = 5;
    public const int MaxDurationBonus     = 15;

    /// <summary>
    /// Calcule les Nymos gagnés par un joueur en fin de combat Ranked.
    ///
    /// Règle de priorité : si <paramref name="isForfeit"/> est vrai, retourne immédiatement
    /// <see cref="ForfeitNymos"/> (le forfait écrase tout, y compris la victoire et la durée).
    /// Sinon, base = <see cref="VictoryNymos"/> ou <see cref="DefeatNymos"/> selon
    /// <paramref name="isVictory"/>, plus un bonus de durée de <see cref="DurationBonusPerStep"/>
    /// Nymos par tranche complète de <see cref="DurationStepInTurns"/> tours, plafonné à
    /// <see cref="MaxDurationBonus"/>.
    /// </summary>
    /// <param name="isVictory">True si le joueur a gagné le combat.</param>
    /// <param name="isForfeit">True si la récompense s'applique au joueur qui a abandonné.</param>
    /// <param name="turnCount">Nombre de tours joués pendant le combat (utilisé pour le bonus durée).</param>
    /// <returns>Nymos totaux à attribuer, valeur >= 0.</returns>
    public static int Calculate(bool isVictory, bool isForfeit, int turnCount)
    {
        if (isForfeit) return ForfeitNymos;

        int baseNymos = isVictory ? VictoryNymos : DefeatNymos;

        int steps = Mathf.Max(0, turnCount / DurationStepInTurns);
        int bonus = Mathf.Min(steps * DurationBonusPerStep, MaxDurationBonus);

        return baseNymos + bonus;
    }
}
