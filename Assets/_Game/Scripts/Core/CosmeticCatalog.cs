using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Catalogue statique des cosmétiques Nymora (Phase 5.6 — V0).
/// Tous les cosmétiques sont débloqués (pas de gating). 15 entrées : 6 titres + 5 auras + 4 damage texts.
/// </summary>
public static class CosmeticCatalog
{
    private static readonly List<CosmeticData> s_all = new List<CosmeticData>
    {
        // Titres (6)
        new CosmeticData("title_initie",           CosmeticType.Title, "Initié",           "Titre par défaut", "Initié",           Color.white),
        new CosmeticData("title_combattant",       CosmeticType.Title, "Combattant",       "",                 "Combattant",       Color.white),
        new CosmeticData("title_veteran",          CosmeticType.Title, "Vétéran",          "",                 "Vétéran",          Color.white),
        new CosmeticData("title_maitre_tacticien", CosmeticType.Title, "Maître Tacticien", "",                 "Maître Tacticien", Color.white),
        new CosmeticData("title_legende",          CosmeticType.Title, "Légende",          "",                 "Légende",          Color.white),
        new CosmeticData("title_inexorable",       CosmeticType.Title, "L'Inexorable",     "",                 "L'Inexorable",     Color.white),

        // Auras (5)
        new CosmeticData("aura_dore",      CosmeticType.AuraColor, "Doré",      "Couleur par défaut", "", new Color(0.92f, 0.74f, 0.30f, 1f)),
        new CosmeticData("aura_cramoisi",  CosmeticType.AuraColor, "Cramoisi",  "",                   "", new Color(0.85f, 0.20f, 0.20f, 1f)),
        new CosmeticData("aura_emeraude",  CosmeticType.AuraColor, "Émeraude",  "",                   "", new Color(0.20f, 0.75f, 0.40f, 1f)),
        new CosmeticData("aura_saphir",    CosmeticType.AuraColor, "Saphir",    "",                   "", new Color(0.30f, 0.50f, 0.95f, 1f)),
        new CosmeticData("aura_amethyste", CosmeticType.AuraColor, "Améthyste", "",                   "", new Color(0.70f, 0.30f, 0.85f, 1f)),

        // DamageText (4)
        new CosmeticData("dmg_blanc",   CosmeticType.DamageTextColor, "Blanc",   "Couleur par défaut", "", Color.white),
        new CosmeticData("dmg_or",      CosmeticType.DamageTextColor, "Or",      "",                   "", new Color(0.92f, 0.74f, 0.30f, 1f)),
        new CosmeticData("dmg_cyan",    CosmeticType.DamageTextColor, "Cyan",    "",                   "", new Color(0.30f, 0.85f, 0.95f, 1f)),
        new CosmeticData("dmg_magenta", CosmeticType.DamageTextColor, "Magenta", "",                   "", new Color(0.95f, 0.30f, 0.70f, 1f)),
    };

    /// <summary>Liste complète (lecture seule) de tous les cosmétiques V0.</summary>
    public static IReadOnlyList<CosmeticData> All => s_all;

    /// <summary>Récupère un cosmétique par son id stable. Retourne null si introuvable ou si id null/empty.</summary>
    public static CosmeticData GetById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (var c in s_all)
            if (c.Id == id) return c;
        return null;
    }

    /// <summary>Sous-liste filtrée par catégorie.</summary>
    public static IReadOnlyList<CosmeticData> GetByType(CosmeticType type)
    {
        var result = new List<CosmeticData>();
        foreach (var c in s_all)
            if (c.Type == type) result.Add(c);
        return result;
    }

    /// <summary>
    /// Cosmétique par défaut pour un type (utilisé si rien n'est équipé).
    /// Title → title_initie, AuraColor → aura_dore, DamageTextColor → dmg_blanc.
    /// </summary>
    public static CosmeticData GetDefaultForType(CosmeticType type)
    {
        switch (type)
        {
            case CosmeticType.Title:           return GetById("title_initie");
            case CosmeticType.AuraColor:       return GetById("aura_dore");
            case CosmeticType.DamageTextColor: return GetById("dmg_blanc");
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, "Type cosmétique inconnu.");
        }
    }
}
