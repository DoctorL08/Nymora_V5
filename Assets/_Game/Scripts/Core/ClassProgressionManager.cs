using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Singleton MonoBehaviour persistant (DontDestroyOnLoad) — gère la progression XP par classe.
///
/// Persistance : collection sérialisée en JSON dans PlayerAccountData.classProgressionJson via AccountManager.
/// Auto-bootstrap : créé automatiquement au démarrage via RuntimeInitializeOnLoadMethod.
///
/// Calculs de niveau : délégués à ClassProgression (table de XP cumulés, plafond MaxLevel).
/// Le manager ne stocke que le totalXP par classe ; le niveau est dérivé à la demande.
/// </summary>
[DisallowMultipleComponent]
public class ClassProgressionManager : MonoBehaviour
{
    // ── Singleton ─────────────────────────────────────────────────────────
    public static ClassProgressionManager Instance { get; private set; }

    // ── État interne ──────────────────────────────────────────────────────
    readonly Dictionary<NymoraClassId, int> _xpByClass = new Dictionary<NymoraClassId, int>();

    // ── Classes internes de sérialisation ────────────────────────────────
    [Serializable]
    class ClassXPEntry
    {
        public NymoraClassId classId;
        public int totalXP;
    }

    [Serializable]
    class ClassProgressionCollection
    {
        public List<ClassXPEntry> entries = new List<ClassXPEntry>();
    }

    // ── Events ────────────────────────────────────────────────────────────
    /// <summary>Déclenché à chaque gain de XP (classId, montant ajouté).</summary>
    public static event Action<NymoraClassId, int> OnXPGained;

    /// <summary>Déclenché pour CHAQUE niveau franchi lors d'un gain de XP (classId, nouveau niveau).</summary>
    public static event Action<NymoraClassId, int> OnLevelUp;

    /// <summary>Déclenché après toute modification persistée (XP ajouté, rechargement).</summary>
    public static event Action OnProgressionChanged;

    // ── API publique — lecture ─────────────────────────────────────────────

    /// <summary>Total XP cumulé pour une classe (0 si jamais joué).</summary>
    public int GetTotalXP(NymoraClassId classId)
    {
        return _xpByClass.TryGetValue(classId, out int xp) ? xp : 0;
    }

    /// <summary>Niveau courant pour une classe (1..MaxLevel), dérivé du totalXP via ClassProgression.</summary>
    public int GetLevel(NymoraClassId classId)
    {
        return ClassProgression.GetLevelFromTotalXP(GetTotalXP(classId));
    }

    /// <summary>XP accumulé dans le niveau courant (progression vers le niveau suivant).</summary>
    public int GetXPInCurrentLevel(NymoraClassId classId)
    {
        return ClassProgression.GetXPInCurrentLevel(GetTotalXP(classId));
    }

    /// <summary>XP requis pour atteindre le niveau suivant (0 si MaxLevel atteint).</summary>
    public int GetXPToNextLevel(NymoraClassId classId)
    {
        return ClassProgression.GetXPToNextLevel(GetTotalXP(classId));
    }

    // ── API publique — écriture ────────────────────────────────────────────

    /// <summary>
    /// Ajoute du XP à une classe et persiste immédiatement.
    /// Déclenche OnXPGained une fois, puis OnLevelUp pour chaque niveau franchi, puis OnProgressionChanged.
    /// Les valeurs négatives ou nulles sont ignorées silencieusement.
    /// </summary>
    public void AddXP(NymoraClassId classId, int amount)
    {
        if (amount <= 0) return;

        int totalBefore = GetTotalXP(classId);
        int levelBefore = ClassProgression.GetLevelFromTotalXP(totalBefore);

        int totalAfter = totalBefore + amount;
        _xpByClass[classId] = totalAfter;

        int levelAfter = ClassProgression.GetLevelFromTotalXP(totalAfter);

        SaveNow();

        OnXPGained?.Invoke(classId, amount);

        if (levelAfter > levelBefore)
        {
            for (int lvl = levelBefore + 1; lvl <= levelAfter; lvl++)
            {
                Debug.Log($"[ClassProgressionManager] Level up — classe {classId} atteint le niveau {lvl}.");
                OnLevelUp?.Invoke(classId, lvl);
            }
        }

        OnProgressionChanged?.Invoke();
    }

    // ── Persistance ────────────────────────────────────────────────────────

    /// <summary>Clé PlayerPrefs utilisée comme fallback quand aucun compte n'est connecté.</summary>
    const string LocalProgressionPrefsKey = "nymora_progression_local";

    /// <summary>Force la sauvegarde immédiate du dictionnaire XP.</summary>
    public void SaveNow()
    {
        var collection = BuildCollection();
        string json = JsonUtility.ToJson(collection);

        if (AccountManager.Instance != null && AccountManager.Instance.CurrentAccount != null)
        {
            // Cas idéal : compte connecté → persiste dans PlayerAccountData
            AccountManager.Instance.CurrentAccount.classProgressionJson = json;
            AccountManager.Instance.SaveCurrentAccount();
        }
        else
        {
            // Fallback : aucun compte connecté → PlayerPrefs local
            PlayerPrefs.SetString(LocalProgressionPrefsKey, json);
            PlayerPrefs.Save();
            Debug.Log($"[ClassProgressionManager] SaveNow : {_xpByClass.Count} entrée(s) XP sauvegardées en local (fallback PlayerPrefs).");
        }
    }

    /// <summary>
    /// Recharge la progression XP. Source : PlayerAccountData.classProgressionJson si compte connecté,
    /// sinon fallback PlayerPrefs local. À appeler à chaque connexion/changement de compte.
    /// </summary>
    public void ReloadFromAccount()
    {
        _xpByClass.Clear();

        string json = null;
        string source = "(aucune)";
        if (AccountManager.Instance != null && AccountManager.Instance.CurrentAccount != null)
        {
            json = AccountManager.Instance.CurrentAccount.classProgressionJson;
            source = AccountManager.Instance.CurrentAccount.username;
        }
        else if (PlayerPrefs.HasKey(LocalProgressionPrefsKey))
        {
            json = PlayerPrefs.GetString(LocalProgressionPrefsKey);
            source = "PlayerPrefs(local)";
        }

        if (string.IsNullOrEmpty(json))
        {
            Debug.Log($"[ClassProgressionManager] ReloadFromAccount : aucune progression à charger (source={source}).");
            OnProgressionChanged?.Invoke();
            return;
        }

        try
        {
            var collection = JsonUtility.FromJson<ClassProgressionCollection>(json);
            if (collection?.entries != null)
            {
                foreach (var entry in collection.entries)
                {
                    if (entry.totalXP < 0) continue;
                    _xpByClass[entry.classId] = entry.totalXP;
                }
                Debug.Log($"[ClassProgressionManager] {_xpByClass.Count} entrée(s) XP chargée(s) depuis {source}.");
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[ClassProgressionManager] ReloadFromAccount : erreur de désérialisation — {ex.Message}");
        }

        OnProgressionChanged?.Invoke();
    }

    // ── Helper interne ────────────────────────────────────────────────────

    /// <summary>Convertit le dictionnaire interne en collection sérialisable pour JsonUtility.</summary>
    ClassProgressionCollection BuildCollection()
    {
        var collection = new ClassProgressionCollection();
        foreach (var kvp in _xpByClass)
        {
            collection.entries.Add(new ClassXPEntry
            {
                classId = kvp.Key,
                totalXP = kvp.Value
            });
        }
        return collection;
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
    /// Crée automatiquement le singleton ClassProgressionManager si absent après le chargement de la première scène.
    /// Garantit que ClassProgressionManager est toujours disponible sans placement manuel dans une scène.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance == null)
        {
            var go = new GameObject("ClassProgressionManager");
            go.AddComponent<ClassProgressionManager>();
        }
    }
}
