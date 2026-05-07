using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ScriptableObject qui associe un deck de sorts à une classe + un niveau de difficulté IA.
///
/// SETUP UTILISATEUR (Unity Editor) :
///   Créer 9 .asset dans Assets/_Game/Resources/AIDecks/ via :
///   Menu Assets > Create > Nymora > AI Deck Config
///
///   Nommage STRICT (respecter la casse, underscores) :
///     AIDeck_Soulrender_Easy.asset
///     AIDeck_Soulrender_Normal.asset
///     AIDeck_Soulrender_Hard.asset
///     AIDeck_Ghostra_Easy.asset
///     AIDeck_Ghostra_Normal.asset
///     AIDeck_Ghostra_Hard.asset
///     AIDeck_Necram_Easy.asset
///     AIDeck_Necram_Normal.asset
///     AIDeck_Necram_Hard.asset
///
/// RECOMMANDATIONS par deck :
///
///   SOULRENDER Easy   : 3 attaques basiques + 1 heal + 1 mobilité (feel aléatoire)
///   SOULRENDER Normal : 3 attaques optimisées + 1 heal solide + 1 sort de pull
///   SOULRENDER Hard   : sorts qui empilent vite la Brûlure (synergie palier Enragé)
///
///   GHOSTRA Easy      : sorts spectraux random (pas de focus dorsal)
///   GHOSTRA Normal    : 1 sort téléport + 2 attaques + 1 positionnement + 1 heal
///   GHOSTRA Hard      : focus dorsal (téléport derrière + attaques avec bonus back-multiplié)
///
///   NECRAM Easy       : applique venins random sans stratégie de consommation
///   NECRAM Normal     : applique venins + ConsumeVenin occasionnel sur cible chargée
///   NECRAM Hard       : combo Apply→Consume optimisé pour empiler Toxine (palier Enragé)
/// </summary>
[CreateAssetMenu(menuName = "Nymora/AI Deck Config", fileName = "AIDeck_Class_Difficulty")]
public class AIDeckConfig : ScriptableObject
{
    [Header("Identité du deck")]
    public NymoraClassId classId;
    public AIDifficulty  difficulty;

    [Header("Sorts du deck IA")]
    [Tooltip("Glisser les SpellData du deck. Ordre indicatif uniquement — l'IA les triera par catégorie.")]
    public List<SpellData> spells = new List<SpellData>();
}
