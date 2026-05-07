using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Singleton MonoBehaviour persistant (DontDestroyOnLoad) — gère la sauvegarde des decks par classe.
///
/// Persistance : collection sérialisée en JSON dans PlayerAccountData.savedDecksJson via AccountManager.
/// Auto-bootstrap : créé automatiquement au démarrage via RuntimeInitializeOnLoadMethod.
///
/// Identifiant de sort : Object.name du ScriptableObject SpellData (nom du fichier .asset).
/// SpellData n'expose pas de champ spellId — le nom d'asset est unique dans le projet et
/// accessible au runtime via Object.name / Resources.Load par nom.
/// </summary>
[DisallowMultipleComponent]
public class DeckSaveManager : MonoBehaviour
{
    // ── Singleton ─────────────────────────────────────────────────────────
    public static DeckSaveManager Instance { get; private set; }

    // ── Constantes ────────────────────────────────────────────────────────
    public const int MaxDecksPerClass = 5;

    // ── État interne ──────────────────────────────────────────────────────
    readonly List<DeckSaveData> _decks = new List<DeckSaveData>();

    // ── Classe interne de sérialisation ──────────────────────────────────
    [Serializable]
    class DeckCollection
    {
        public List<DeckSaveData> decks = new List<DeckSaveData>();
    }

    // ── Event ─────────────────────────────────────────────────────────────
    /// <summary>Déclenché après toute modification persistée (création, mise à jour, suppression, deck actif).</summary>
    public static event Action OnDecksChanged;

    // ── API publique — lecture ─────────────────────────────────────────────

    /// <summary>Tous les decks sauvegardés (toutes classes).</summary>
    public IReadOnlyList<DeckSaveData> AllDecks => _decks;

    /// <summary>Decks d'une classe donnée (filtré strict).</summary>
    public List<DeckSaveData> GetDecksForClass(NymoraClassId classId)
    {
        var result = new List<DeckSaveData>();
        foreach (var d in _decks)
            if (d.classId == classId) result.Add(d);
        return result;
    }

    /// <summary>Nombre de decks pour une classe (0..MaxDecksPerClass).</summary>
    public int GetDeckCountForClass(NymoraClassId classId)
    {
        int count = 0;
        foreach (var d in _decks)
            if (d.classId == classId) count++;
        return count;
    }

    /// <summary>Récupère un deck par id, ou null si introuvable.</summary>
    public DeckSaveData GetDeck(string deckId)
    {
        foreach (var d in _decks)
            if (d.deckId == deckId) return d;
        return null;
    }

    /// <summary>
    /// Deck actif pour une classe (le dernier utilisé, i.e. le plus haut lastUsedAt).
    /// Retourne null si aucun deck n'existe pour cette classe.
    /// </summary>
    public DeckSaveData GetActiveDeckForClass(NymoraClassId classId)
    {
        DeckSaveData best = null;
        foreach (var d in _decks)
        {
            if (d.classId != classId) continue;
            if (best == null || d.lastUsedAt > best.lastUsedAt) best = d;
        }
        return best;
    }

    // ── API publique — écriture ────────────────────────────────────────────

    /// <summary>
    /// Crée un nouveau deck pour la classe donnée.
    /// Retourne le deckId généré, ou null si la limite de MaxDecksPerClass est atteinte.
    /// </summary>
    public string CreateDeck(string deckName, NymoraClassId classId, List<SpellData> spells)
    {
        if (GetDeckCountForClass(classId) >= MaxDecksPerClass)
        {
            Debug.LogWarning($"[DeckSaveManager] Limite de {MaxDecksPerClass} decks atteinte pour la classe {classId}. Supprimez un deck avant d'en créer un nouveau.");
            return null;
        }

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var deck = new DeckSaveData
        {
            deckId     = Guid.NewGuid().ToString("N"),
            deckName   = deckName,
            classId    = classId,
            spellIds   = SpellsToIds(spells),
            createdAt  = now,
            lastUsedAt = now
        };

        _decks.Add(deck);
        SaveNow();
        return deck.deckId;
    }

    /// <summary>
    /// Met à jour le nom et les sorts d'un deck existant.
    /// Retourne true si le deck a été trouvé et mis à jour, false sinon.
    /// </summary>
    public bool UpdateDeck(string deckId, string newName, List<SpellData> newSpells)
    {
        var deck = GetDeck(deckId);
        if (deck == null)
        {
            Debug.LogWarning($"[DeckSaveManager] UpdateDeck : deck introuvable (id={deckId}).");
            return false;
        }

        deck.deckName = newName;
        deck.spellIds = SpellsToIds(newSpells);
        SaveNow();
        return true;
    }

    /// <summary>
    /// Supprime un deck par son id.
    /// Retourne true si le deck a été trouvé et supprimé, false sinon.
    /// </summary>
    public bool DeleteDeck(string deckId)
    {
        for (int i = 0; i < _decks.Count; i++)
        {
            if (_decks[i].deckId == deckId)
            {
                _decks.RemoveAt(i);
                SaveNow();
                return true;
            }
        }
        Debug.LogWarning($"[DeckSaveManager] DeleteDeck : deck introuvable (id={deckId}).");
        return false;
    }

    /// <summary>
    /// Définit le deck actif pour sa classe (met à jour lastUsedAt et persiste).
    /// Retourne true si le deck a été trouvé, false sinon.
    /// </summary>
    public bool SetActiveDeck(string deckId)
    {
        var deck = GetDeck(deckId);
        if (deck == null)
        {
            Debug.LogWarning($"[DeckSaveManager] SetActiveDeck : deck introuvable (id={deckId}).");
            return false;
        }

        deck.lastUsedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        SaveNow();
        return true;
    }

    // ── Persistance ────────────────────────────────────────────────────────

    /// <summary>Clé PlayerPrefs utilisée comme fallback quand aucun compte n'est connecté.</summary>
    const string LocalDecksPrefsKey = "nymora_decks_local";

    /// <summary>Force la sauvegarde immédiate et déclenche OnDecksChanged.</summary>
    public void SaveNow()
    {
        var collection = new DeckCollection { decks = _decks };
        string json = JsonUtility.ToJson(collection);

        if (AccountManager.Instance != null && AccountManager.Instance.CurrentAccount != null)
        {
            // Cas idéal : compte connecté → persiste dans PlayerAccountData
            AccountManager.Instance.CurrentAccount.savedDecksJson = json;
            AccountManager.Instance.SaveCurrentAccount();
        }
        else
        {
            // Fallback : aucun compte connecté → PlayerPrefs local
            PlayerPrefs.SetString(LocalDecksPrefsKey, json);
            PlayerPrefs.Save();
            Debug.Log($"[DeckSaveManager] SaveNow : {_decks.Count} deck(s) sauvegardés en local (fallback PlayerPrefs).");
        }

        OnDecksChanged?.Invoke();
    }

    /// <summary>
    /// Recharge la liste de decks. Source : PlayerAccountData.savedDecksJson si compte connecté,
    /// sinon fallback PlayerPrefs local. À appeler à chaque connexion/changement de compte.
    /// </summary>
    public void ReloadFromAccount()
    {
        _decks.Clear();

        string json = null;
        string source = "(aucune)";
        if (AccountManager.Instance != null && AccountManager.Instance.CurrentAccount != null)
        {
            json = AccountManager.Instance.CurrentAccount.savedDecksJson;
            source = AccountManager.Instance.CurrentAccount.username;
        }
        else if (PlayerPrefs.HasKey(LocalDecksPrefsKey))
        {
            json = PlayerPrefs.GetString(LocalDecksPrefsKey);
            source = "PlayerPrefs(local)";
        }

        if (string.IsNullOrEmpty(json))
        {
            Debug.Log($"[DeckSaveManager] ReloadFromAccount : aucun deck à charger (source={source}).");
            OnDecksChanged?.Invoke();
            return;
        }

        try
        {
            var collection = JsonUtility.FromJson<DeckCollection>(json);
            if (collection?.decks != null)
            {
                _decks.AddRange(collection.decks);
                Debug.Log($"[DeckSaveManager] {_decks.Count} deck(s) chargé(s) depuis {source}.");
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[DeckSaveManager] ReloadFromAccount : erreur de désérialisation — {ex.Message}");
        }

        OnDecksChanged?.Invoke();
    }

    // ── Helper : conversion SpellData ↔ string ────────────────────────────

    /// <summary>
    /// Convertit une liste de SpellData en liste d'identifiants (Object.name du ScriptableObject).
    /// Les entrées null sont ignorées silencieusement.
    /// </summary>
    public static List<string> SpellsToIds(List<SpellData> spells)
    {
        var ids = new List<string>();
        if (spells == null) return ids;
        foreach (var s in spells)
            if (s != null) ids.Add(s.name);
        return ids;
    }

    /// <summary>
    /// Résout une liste d'identifiants de sorts en objets SpellData en cherchant dans le ClassRegistry.
    /// Les sorts introuvables dans toutes les classes sont ignorés avec un avertissement.
    /// Utile pour Phase 4.5.2 : reconstruire la liste de sorts d'un deck sauvegardé.
    /// </summary>
    public static List<SpellData> GetSpellsFromIds(List<string> spellIds)
    {
        var result = new List<SpellData>();
        if (spellIds == null || spellIds.Count == 0) return result;

        // Charge le ClassRegistry (même chemin que HubManager.LoadClassById)
        var registry = Resources.Load<NymoraClassRegistry>("NymoraClasses/ClassRegistry");
        if (registry == null || registry.classes == null)
        {
            Debug.LogWarning("[DeckSaveManager] GetSpellsFromIds : ClassRegistry introuvable dans Resources/NymoraClasses/ClassRegistry.");
            return result;
        }

        // Construit un dictionnaire nom → SpellData depuis tous les sorts de toutes les classes
        var lookup = new Dictionary<string, SpellData>(StringComparer.Ordinal);
        foreach (var cls in registry.classes)
        {
            if (cls == null) continue;
            foreach (var spell in cls.GetAllSpells())
                if (spell != null && !lookup.ContainsKey(spell.name))
                    lookup[spell.name] = spell;
        }

        // Résolution dans l'ordre de la liste d'ids
        foreach (var id in spellIds)
        {
            if (lookup.TryGetValue(id, out var found))
                result.Add(found);
            else
                Debug.LogWarning($"[DeckSaveManager] GetSpellsFromIds : sort introuvable — \"{id}\"");
        }

        return result;
    }

    // ── Lifecycle ─────────────────────────────────────────────────────────

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        ReloadFromAccount();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ── Auto-bootstrap ────────────────────────────────────────────────────

    /// <summary>
    /// Crée automatiquement le singleton DeckSaveManager si absent après le chargement de la première scène.
    /// Garantit que DeckSaveManager est toujours disponible sans placement manuel dans une scène.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance == null)
        {
            var go = new GameObject("DeckSaveManager");
            go.AddComponent<DeckSaveManager>();
        }
    }
}
