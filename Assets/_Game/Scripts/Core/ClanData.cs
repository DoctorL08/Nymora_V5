using System;
using System.Collections.Generic;

/// <summary>
/// Représentation sérialisable d'un clan Nymora (Phase 5.5 — V0 mock local).
///
/// Sérialisé en JSON via JsonUtility et stocké dans PlayerAccountData.clanJson.
/// Ce n'est PAS un ScriptableObject : c'est une simple classe [Serializable] consommée
/// par ClanManager pour la persistance compte.
/// </summary>
[Serializable]
public class ClanData
{
    /// <summary>GUID stable du clan, généré à la création et jamais modifié.</summary>
    public string id;

    /// <summary>Nom du clan, libre — 3 à 24 caractères après trim.</summary>
    public string name;

    /// <summary>Tag du clan affiché entre crochets dans le HubPlayerLabel — 2 à 5 caractères.</summary>
    public string tag;

    /// <summary>XP cumulé du clan (somme des XP gagnés en Ranked par les membres).</summary>
    public int totalXP;

    /// <summary>
    /// Pseudos des membres du clan.
    /// V0 mock : contient uniquement le displayName du joueur ayant créé le clan.
    /// </summary>
    public List<string> memberDisplayNames = new List<string>();

    /// <summary>Date de création du clan — Unix timestamp UTC en secondes.</summary>
    public long createdAt;

    /// <summary>Niveau actuel du clan, dérivé à la demande depuis totalXP via ClanProgression.</summary>
    public int Level => ClanProgression.GetLevelFromTotalXP(totalXP);
}
