using UnityEngine;

/// <summary>
/// Décrit un cosmétique unique (immuable) — entrée du CosmeticCatalog.
/// Un seul des champs payload (TextValue / ColorValue) est pertinent selon Type.
/// </summary>
public class CosmeticData
{
    /// <summary>Identifiant stable et unique (ex : "title_initie", "aura_doree").</summary>
    public readonly string Id;

    /// <summary>Catégorie du cosmétique.</summary>
    public readonly CosmeticType Type;

    /// <summary>Nom affiché dans l'UI (ex : "Initié", "Doré", "Cyan").</summary>
    public readonly string DisplayName;

    /// <summary>Description courte (peut être vide en V0).</summary>
    public readonly string Description;

    /// <summary>Texte affiché — pertinent uniquement pour Type == Title.</summary>
    public readonly string TextValue;

    /// <summary>Couleur — pertinente pour Type == AuraColor ou DamageTextColor.</summary>
    public readonly Color ColorValue;

    public CosmeticData(string id, CosmeticType type, string displayName, string description, string textValue, Color colorValue)
    {
        Id = id;
        Type = type;
        DisplayName = displayName;
        Description = description;
        TextValue = textValue;
        ColorValue = colorValue;
    }
}
