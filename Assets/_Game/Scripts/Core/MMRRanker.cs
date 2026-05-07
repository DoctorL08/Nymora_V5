using UnityEngine;

/// <summary>
/// Enumération des rangs compétitifs Nymora, ordonnés du plus bas au plus haut.
/// Les seuils MMR associés sont définis dans <see cref="MMRRanker"/>.
/// </summary>
public enum MMRRank
{
    Bronze,
    Argent,
    Or,
    Platine,
    Diamant,
    Transcendant
}

/// <summary>
/// Utilitaire statique pur exposant les conversions MMR ↔ rang pour la Phase 5.2.
/// Centralise les seuils compressés alpha et la palette d'affichage des rangs.
/// </summary>
public static class MMRRanker
{
    public const int BronzeMin = 0;
    public const int ArgentMin = 900;
    public const int OrMin = 1000;
    public const int PlatineMin = 1100;
    public const int DiamantMin = 1200;
    public const int TranscendantMin = 1300;

    /// <summary>
    /// Retourne le rang correspondant à la valeur MMR fournie.
    /// </summary>
    public static MMRRank GetRankFromMMR(int mmr)
    {
        if (mmr >= TranscendantMin) return MMRRank.Transcendant;
        if (mmr >= DiamantMin) return MMRRank.Diamant;
        if (mmr >= PlatineMin) return MMRRank.Platine;
        if (mmr >= OrMin) return MMRRank.Or;
        if (mmr >= ArgentMin) return MMRRank.Argent;
        return MMRRank.Bronze;
    }

    /// <summary>
    /// Retourne le seuil MMR minimum (inclus) du rang demandé.
    /// </summary>
    public static int GetRankMinMMR(MMRRank rank)
    {
        switch (rank)
        {
            case MMRRank.Bronze: return BronzeMin;
            case MMRRank.Argent: return ArgentMin;
            case MMRRank.Or: return OrMin;
            case MMRRank.Platine: return PlatineMin;
            case MMRRank.Diamant: return DiamantMin;
            case MMRRank.Transcendant: return TranscendantMin;
            default: return BronzeMin;
        }
    }

    /// <summary>
    /// Retourne le seuil MMR maximum inclus du rang demandé, ou -1 pour Transcendant qui n'a pas de plafond.
    /// </summary>
    public static int GetRankMaxMMR(MMRRank rank)
    {
        int next = GetNextRankMinMMR(rank);
        if (next < 0) return -1;
        return next - 1;
    }

    /// <summary>
    /// Retourne le seuil MMR minimum du rang immédiatement supérieur, ou -1 si Transcendant.
    /// </summary>
    public static int GetNextRankMinMMR(MMRRank rank)
    {
        switch (rank)
        {
            case MMRRank.Bronze: return ArgentMin;
            case MMRRank.Argent: return OrMin;
            case MMRRank.Or: return PlatineMin;
            case MMRRank.Platine: return DiamantMin;
            case MMRRank.Diamant: return TranscendantMin;
            case MMRRank.Transcendant: return -1;
            default: return -1;
        }
    }

    /// <summary>
    /// Retourne le nom d'affichage francisé du rang.
    /// </summary>
    public static string GetRankDisplayName(MMRRank rank)
    {
        switch (rank)
        {
            case MMRRank.Bronze: return "Bronze";
            case MMRRank.Argent: return "Argent";
            case MMRRank.Or: return "Or";
            case MMRRank.Platine: return "Platine";
            case MMRRank.Diamant: return "Diamant";
            case MMRRank.Transcendant: return "Transcendant";
            default: return "Bronze";
        }
    }

    /// <summary>
    /// Retourne la progression MMR à l'intérieur du rang courant, soit mmr moins le seuil bas du rang.
    /// </summary>
    public static int GetMMRInCurrentRank(int mmr)
    {
        int progress = mmr - GetRankMinMMR(GetRankFromMMR(mmr));
        return progress < 0 ? 0 : progress;
    }

    /// <summary>
    /// Retourne la quantité de MMR restante avant le rang suivant, ou 0 si Transcendant.
    /// </summary>
    public static int GetMMRToNextRank(int mmr)
    {
        int next = GetNextRankMinMMR(GetRankFromMMR(mmr));
        if (next < 0) return 0;
        int delta = next - mmr;
        return delta < 0 ? 0 : delta;
    }

    /// <summary>
    /// Retourne la couleur d'affichage UI associée au rang (palette Phase 5.2).
    /// </summary>
    public static Color GetRankColor(MMRRank rank)
    {
        switch (rank)
        {
            case MMRRank.Bronze: return new Color(0.62f, 0.40f, 0.22f, 1f);
            case MMRRank.Argent: return new Color(0.78f, 0.78f, 0.82f, 1f);
            case MMRRank.Or: return new Color(0.92f, 0.74f, 0.30f, 1f);
            case MMRRank.Platine: return new Color(0.62f, 0.86f, 0.86f, 1f);
            case MMRRank.Diamant: return new Color(0.50f, 0.78f, 1.00f, 1f);
            case MMRRank.Transcendant: return new Color(0.86f, 0.50f, 0.96f, 1f);
            default: return Color.white;
        }
    }
}
