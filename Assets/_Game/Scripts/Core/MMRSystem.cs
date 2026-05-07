using UnityEngine;

/// <summary>
/// Calcul Elo classique pour le matchmaking compétitif Nymora (Phase 5.2).
/// Statique pure, sans état, sans dépendance Unity au-delà de Mathf.
/// </summary>
public static class MMRSystem
{
    public const int DefaultKFactor = 32;
    public const int RatingScale = 400;

    /// <summary>
    /// Retourne le delta MMR à appliquer au joueur selon la formule Elo standard.
    /// expected = 1 / (1 + 10^((opponentMMR - playerMMR) / 400)).
    /// score = isVictory ? 1 : 0. gain = round(kFactor * (score - expected)).
    /// </summary>
    public static int CalculateGain(int playerMMR, int opponentMMR, bool isVictory, int kFactor = DefaultKFactor)
    {
        float expected = 1f / (1f + Mathf.Pow(10f, (opponentMMR - playerMMR) / (float)RatingScale));
        float score = isVictory ? 1f : 0f;
        return Mathf.RoundToInt(kFactor * (score - expected));
    }
}
