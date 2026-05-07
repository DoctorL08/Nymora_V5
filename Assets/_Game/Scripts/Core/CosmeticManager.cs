using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Singleton MonoBehaviour persistant (DontDestroyOnLoad) — gère le loadout cosmétique du joueur.
///
/// Persistance : loadout sérialisé en JSON dans PlayerAccountData.cosmeticLoadoutJson via AccountManager.
/// Fallback : PlayerPrefs (clé nymora_cosmetics_local) si aucun compte connecté.
/// Auto-bootstrap : créé automatiquement au démarrage via RuntimeInitializeOnLoadMethod.
///
/// Catalogue source : CosmeticCatalog (statique). Si rien n'est équipé pour un type donné,
/// GetEquippedId/GetEquippedData retombent sur CosmeticCatalog.GetDefaultForType.
/// </summary>
[DisallowMultipleComponent]
public class CosmeticManager : MonoBehaviour
{
    // ── Singleton ─────────────────────────────────────────────────────────
    public static CosmeticManager Instance { get; private set; }

    // ── État interne ──────────────────────────────────────────────────────
    readonly Dictionary<CosmeticType, string> _equipped = new Dictionary<CosmeticType, string>();

    // ── Classes internes de sérialisation ─────────────────────────────────
    [Serializable]
    class LoadoutEntry
    {
        public CosmeticType type;
        public string id;
    }

    [Serializable]
    class LoadoutCollection
    {
        public List<LoadoutEntry> entries = new List<LoadoutEntry>();
    }

    // ── Event ─────────────────────────────────────────────────────────────
    /// <summary>
    /// Déclenché après tout changement de cosmétique équipé (Equip ou UnequipType).
    /// Le second paramètre est le nouvel id équipé (jamais null : id du défaut si désactivation).
    /// </summary>
    public static event Action<CosmeticType, string> OnCosmeticChanged;

    // ── API publique — lecture ────────────────────────────────────────────

    /// <summary>
    /// Retourne l'id du cosmétique équipé pour ce type, ou l'id du défaut si aucun n'est équipé.
    /// </summary>
    public string GetEquippedId(CosmeticType type)
    {
        if (_equipped.TryGetValue(type, out string id) && !string.IsNullOrEmpty(id))
            return id;
        return CosmeticCatalog.GetDefaultForType(type).Id;
    }

    /// <summary>
    /// Résout le CosmeticData équipé pour ce type via CosmeticCatalog, fallback défaut si introuvable.
    /// </summary>
    public CosmeticData GetEquippedData(CosmeticType type)
    {
        string id = GetEquippedId(type);
        var data = CosmeticCatalog.GetById(id);
        if (data != null) return data;
        return CosmeticCatalog.GetDefaultForType(type);
    }

    // ── API publique — écriture ───────────────────────────────────────────

    /// <summary>
    /// Équipe un cosmétique par son id. Le type est déduit du catalogue.
    /// Retourne false si l'id est null/empty ou introuvable dans le catalogue.
    /// </summary>
    public bool Equip(string cosmeticId)
    {
        if (string.IsNullOrEmpty(cosmeticId))
        {
            Debug.LogWarning("[CosmeticManager] Equip : cosmeticId null ou vide.");
            return false;
        }

        var data = CosmeticCatalog.GetById(cosmeticId);
        if (data == null)
        {
            Debug.LogWarning($"[CosmeticManager] Equip : cosmétique introuvable dans le catalogue (id={cosmeticId}).");
            return false;
        }

        _equipped[data.Type] = cosmeticId;
        SaveNow();
        Debug.Log($"[CosmeticManager] Equip : {data.Type} = {cosmeticId} ({data.DisplayName}).");
        OnCosmeticChanged?.Invoke(data.Type, cosmeticId);
        return true;
    }

    /// <summary>
    /// Retire le cosmétique équipé pour ce type — retombe sur le défaut.
    /// Persiste et déclenche OnCosmeticChanged avec l'id du défaut.
    /// </summary>
    public void UnequipType(CosmeticType type)
    {
        _equipped.Remove(type);
        SaveNow();
        string defaultId = CosmeticCatalog.GetDefaultForType(type).Id;
        OnCosmeticChanged?.Invoke(type, defaultId);
    }

    // ── Persistance ────────────────────────────────────────────────────────

    /// <summary>Clé PlayerPrefs utilisée comme fallback quand aucun compte n'est connecté.</summary>
    const string LocalCosmeticsPrefsKey = "nymora_cosmetics_local";

    /// <summary>Force la sauvegarde immédiate du loadout courant.</summary>
    public void SaveNow()
    {
        var collection = new LoadoutCollection();
        foreach (var kvp in _equipped)
            collection.entries.Add(new LoadoutEntry { type = kvp.Key, id = kvp.Value });

        string json = JsonUtility.ToJson(collection);

        if (AccountManager.Instance != null && AccountManager.Instance.CurrentAccount != null)
        {
            AccountManager.Instance.CurrentAccount.cosmeticLoadoutJson = json;
            AccountManager.Instance.SaveCurrentAccount();
        }
        else
        {
            PlayerPrefs.SetString(LocalCosmeticsPrefsKey, json);
            PlayerPrefs.Save();
            Debug.Log($"[CosmeticManager] SaveNow : {collection.entries.Count} cosmétique(s) sauvegardé(s) en local (fallback PlayerPrefs).");
        }
    }

    /// <summary>
    /// Recharge le loadout. Source : PlayerAccountData.cosmeticLoadoutJson si compte connecté,
    /// sinon fallback PlayerPrefs local. À appeler à chaque connexion/changement de compte.
    /// </summary>
    public void ReloadFromAccount()
    {
        _equipped.Clear();

        string json = null;
        if (AccountManager.Instance != null && AccountManager.Instance.CurrentAccount != null)
        {
            json = AccountManager.Instance.CurrentAccount.cosmeticLoadoutJson;
        }
        else if (PlayerPrefs.HasKey(LocalCosmeticsPrefsKey))
        {
            json = PlayerPrefs.GetString(LocalCosmeticsPrefsKey);
        }

        if (string.IsNullOrEmpty(json))
            return;

        try
        {
            var collection = JsonUtility.FromJson<LoadoutCollection>(json);
            if (collection?.entries != null)
            {
                foreach (var entry in collection.entries)
                {
                    if (!string.IsNullOrEmpty(entry.id))
                        _equipped[entry.type] = entry.id;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[CosmeticManager] ReloadFromAccount : erreur de désérialisation — {ex.Message}");
        }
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
    /// Crée automatiquement le singleton CosmeticManager si absent après le chargement de la première scène.
    /// Garantit que CosmeticManager est toujours disponible sans placement manuel dans une scène.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance == null)
        {
            var go = new GameObject("CosmeticManager");
            go.AddComponent<CosmeticManager>();
        }
    }
}
