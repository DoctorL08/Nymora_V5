using System;
using System.Collections.Generic;

/// <summary>
/// Structure sérialisable représentant un deck sauvegardé par un joueur pour une classe donnée.
/// Utilisé par DeckSaveManager — sérialisé via JsonUtility dans PlayerAccountData.savedDecksJson.
/// </summary>
[Serializable]
public class DeckSaveData
{
    /// <summary>Identifiant unique du deck (GUID sans tirets, généré à la création).</summary>
    public string deckId;

    /// <summary>Nom libre choisi par le joueur (ex : "Deck aggro", "Deck survie").</summary>
    public string deckName;

    /// <summary>Classe propriétaire — isolation stricte par classe.</summary>
    public NymoraClassId classId;

    /// <summary>
    /// Identifiants des sorts composant ce deck.
    /// Chaque entrée est le Object.name du ScriptableObject SpellData (nom du fichier .asset sans extension).
    /// SpellData ne possède pas de champ spellId distinct — le nom d'asset Unity est utilisé car il est
    /// unique par projet et correspond à SpellData.name accessible via Object.name au runtime.
    /// </summary>
    public List<string> spellIds = new List<string>();

    /// <summary>Timestamp Unix UTC (secondes) de création du deck.</summary>
    public long createdAt;

    /// <summary>Timestamp Unix UTC (secondes) de la dernière utilisation — sert à déterminer le deck actif.</summary>
    public long lastUsedAt;
}
