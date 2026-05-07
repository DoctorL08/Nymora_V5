using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Données descriptives d'un achievement : identifiant stable, libellés affichés,
/// fonction de calcul de progression et seuil maximal de complétion.
/// </summary>
public class AchievementData
{
    /// <summary>
    /// Identifiant stable de l'achievement, utilisé pour la persistance.
    /// </summary>
    public readonly string Id;

    /// <summary>
    /// Nom localisé affiché à l'utilisateur.
    /// </summary>
    public readonly string DisplayName;

    /// <summary>
    /// Description longue affichée à l'utilisateur.
    /// </summary>
    public readonly string Description;

    /// <summary>
    /// Fonction qui calcule la progression actuelle à partir des données du compte.
    /// L'appelant est responsable du clamp dans [0, MaxProgress].
    /// </summary>
    public readonly Func<PlayerAccountData, int> GetProgress;

    /// <summary>
    /// Valeur de progression à atteindre pour considérer l'achievement comme débloqué.
    /// </summary>
    public readonly int MaxProgress;

    public AchievementData(string id, string displayName, string description,
                           Func<PlayerAccountData, int> getProgress, int maxProgress)
    {
        Id = id;
        DisplayName = displayName;
        Description = description;
        GetProgress = getProgress;
        MaxProgress = maxProgress;
    }
}

/// <summary>
/// Catalogue statique des achievements de la V0 de Nymora. Expose la liste complète
/// et un accès par identifiant. Les décisions d'unlock et la persistance sont gérées
/// par AchievementManager.
/// </summary>
public static class AchievementCatalog
{
    private static readonly List<AchievementData> s_all = new List<AchievementData>
    {
        new AchievementData(
            "first_blood",
            "Premier sang",
            "Remporter sa première victoire en Ranked",
            account => Mathf.Min(account.wins, 1),
            1),

        new AchievementData(
            "fighter_10",
            "Combattant",
            "Atteindre 10 victoires en Ranked",
            account => account.wins,
            10),

        new AchievementData(
            "veteran_50",
            "Vétéran",
            "Atteindre 50 victoires en Ranked",
            account => account.wins,
            50),

        new AchievementData(
            "polyvalence",
            "Polyvalence",
            "Remporter au moins une victoire avec Soulrender, Ghostra ET Necram",
            account =>
            {
                if (AchievementManager.Instance == null) return 0;
                int count = 0;
                if (AchievementManager.Instance.GetWinsForClass(NymoraClassId.Soulrender) > 0) count++;
                if (AchievementManager.Instance.GetWinsForClass(NymoraClassId.Ghostra)    > 0) count++;
                if (AchievementManager.Instance.GetWinsForClass(NymoraClassId.Necram)     > 0) count++;
                return count;
            },
            3),

        new AchievementData(
            "promotion_or",
            "Promotion",
            "Atteindre le rang Or (1000+ MMR)",
            account => MMRRanker.GetRankFromMMR(account.mmr) >= MMRRank.Or ? 1 : 0,
            1),

        new AchievementData(
            "maitre_diamant",
            "Maître",
            "Atteindre le rang Diamant (1200+ MMR)",
            account => MMRRanker.GetRankFromMMR(account.mmr) >= MMRRank.Diamant ? 1 : 0,
            1),
    };

    /// <summary>
    /// Liste en lecture seule de tous les achievements de la V0.
    /// </summary>
    public static IReadOnlyList<AchievementData> All => s_all;

    /// <summary>
    /// Retourne l'achievement correspondant à l'identifiant fourni, ou null si introuvable.
    /// </summary>
    public static AchievementData GetById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        for (int i = 0; i < s_all.Count; i++)
        {
            if (s_all[i].Id == id) return s_all[i];
        }
        return null;
    }
}
