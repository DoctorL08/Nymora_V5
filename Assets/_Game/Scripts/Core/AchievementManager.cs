using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Singleton MonoBehaviour persistant (DontDestroyOnLoad) — gère les achievements joueur.
///
/// Persistance : deux collections sérialisées en JSON dans PlayerAccountData via AccountManager
/// (winsPerClassJson + unlockedAchievementIdsJson), avec fallback PlayerPrefs si aucun compte connecté.
/// Auto-bootstrap : créé automatiquement au démarrage via RuntimeInitializeOnLoadMethod.
///
/// Stats sources (ex. victoires par classe) sont stockées séparément des IDs débloqués.
/// Un achievement débloqué le reste à vie même si la stat source régresse.
/// </summary>
[DisallowMultipleComponent]
public class AchievementManager : MonoBehaviour
{
    // ── Singleton ─────────────────────────────────────────────────────────
    public static AchievementManager Instance { get; private set; }

    // ── État interne ──────────────────────────────────────────────────────
    readonly Dictionary<NymoraClassId, int> _winsPerClass = new Dictionary<NymoraClassId, int>();
    readonly HashSet<string> _unlockedIds = new HashSet<string>();

    // ── Classes internes de sérialisation ────────────────────────────────
    [Serializable]
    class WinsPerClassEntry
    {
        public NymoraClassId classId;
        public int wins;
    }

    [Serializable]
    class WinsPerClassCollection
    {
        public List<WinsPerClassEntry> entries = new List<WinsPerClassEntry>();
    }

    [Serializable]
    class UnlockedIdsCollection
    {
        public List<string> ids = new List<string>();
    }

    // ── Events ────────────────────────────────────────────────────────────
    /// <summary>Déclenché une seule fois par achievement, au moment du déblocage (achievementId).</summary>
    public static event Action<string> OnAchievementUnlocked;

    // ── API publique — lecture ─────────────────────────────────────────────

    /// <summary>True si l'achievement a déjà été débloqué (et donc persisté).</summary>
    public bool IsUnlocked(string achievementId)
    {
        return _unlockedIds.Contains(achievementId);
    }

    /// <summary>
    /// Progression courante d'un achievement (clamp 0..MaxProgress), déléguée à AchievementCatalog.
    /// Retourne 0 si l'id est inconnu ou si aucun compte n'est connecté.
    /// </summary>
    public int GetProgress(string achievementId)
    {
        var achievement = AchievementCatalog.GetById(achievementId);
        if (achievement == null) return 0;

        var account = AccountManager.Instance?.CurrentAccount;
        if (account == null) return 0;

        return Mathf.Clamp(achievement.GetProgress(account), 0, achievement.MaxProgress);
    }

    /// <summary>Nombre de victoires enregistrées pour une classe (0 si jamais joué).</summary>
    public int GetWinsForClass(NymoraClassId classId)
    {
        return _winsPerClass.TryGetValue(classId, out int wins) ? wins : 0;
    }

    /// <summary>Nombre total d'achievements actuellement débloqués.</summary>
    public int GetUnlockedCount()
    {
        return _unlockedIds.Count;
    }

    /// <summary>Nombre total d'achievements existants dans le catalogue.</summary>
    public int GetTotalCount()
    {
        return AchievementCatalog.All.Count;
    }

    // ── API publique — écriture ────────────────────────────────────────────

    /// <summary>
    /// Incrémente le compteur de victoires d'une classe, persiste, puis ré-évalue les achievements.
    /// </summary>
    public void IncrementWinForClass(NymoraClassId classId)
    {
        _winsPerClass[classId] = GetWinsForClass(classId) + 1;
        SaveNow();
        EvaluateAll();
    }

    /// <summary>
    /// Re-vérifie tous les achievements du catalogue. Pour chaque achievement non encore débloqué
    /// dont la progression atteint MaxProgress : ajoute à _unlockedIds, log, déclenche OnAchievementUnlocked.
    /// Persiste uniquement si au moins un nouveau déblocage est survenu pendant la passe.
    /// </summary>
    public void EvaluateAll()
    {
        var account = AccountManager.Instance?.CurrentAccount;
        if (account == null) return;

        bool anyNewUnlock = false;
        var all = AchievementCatalog.All;
        for (int i = 0; i < all.Count; i++)
        {
            var achievement = all[i];
            if (_unlockedIds.Contains(achievement.Id)) continue;

            int progress = achievement.GetProgress(account);
            if (progress >= achievement.MaxProgress)
            {
                _unlockedIds.Add(achievement.Id);
                anyNewUnlock = true;
                Debug.Log($"[AchievementManager] Unlocked: {achievement.Id} ({achievement.DisplayName})");
                OnAchievementUnlocked?.Invoke(achievement.Id);
            }
        }

        if (anyNewUnlock)
        {
            SaveNow();
        }
    }

    // ── Persistance ────────────────────────────────────────────────────────

    /// <summary>Clé PlayerPrefs (fallback) pour les victoires par classe quand aucun compte n'est connecté.</summary>
    const string LocalWinsPrefsKey = "nymora_wins_per_class_local";

    /// <summary>Clé PlayerPrefs (fallback) pour les IDs débloqués quand aucun compte n'est connecté.</summary>
    const string LocalUnlockedPrefsKey = "nymora_unlocked_achievements_local";

    /// <summary>Force la sauvegarde immédiate des deux collections internes.</summary>
    public void SaveNow()
    {
        var winsCollection = BuildWinsCollection();
        var unlockedCollection = BuildUnlockedCollection();

        string winsJson = JsonUtility.ToJson(winsCollection);
        string unlockedJson = JsonUtility.ToJson(unlockedCollection);

        if (AccountManager.Instance != null && AccountManager.Instance.CurrentAccount != null)
        {
            AccountManager.Instance.CurrentAccount.winsPerClassJson = winsJson;
            AccountManager.Instance.CurrentAccount.unlockedAchievementIdsJson = unlockedJson;
            AccountManager.Instance.SaveCurrentAccount();
        }
        else
        {
            PlayerPrefs.SetString(LocalWinsPrefsKey, winsJson);
            PlayerPrefs.SetString(LocalUnlockedPrefsKey, unlockedJson);
            PlayerPrefs.Save();
            Debug.Log($"[AchievementManager] SaveNow : {_winsPerClass.Count} victoire(s) et {_unlockedIds.Count} achievement(s) sauvegardés en local (fallback PlayerPrefs).");
        }
    }

    /// <summary>
    /// Recharge les deux collections. Source : PlayerAccountData si compte connecté,
    /// sinon fallback PlayerPrefs. À appeler à chaque connexion/changement de compte.
    /// </summary>
    public void ReloadFromAccount()
    {
        _winsPerClass.Clear();
        _unlockedIds.Clear();

        string winsJson = null;
        string unlockedJson = null;
        string source = "(aucune)";

        if (AccountManager.Instance != null && AccountManager.Instance.CurrentAccount != null)
        {
            winsJson = AccountManager.Instance.CurrentAccount.winsPerClassJson;
            unlockedJson = AccountManager.Instance.CurrentAccount.unlockedAchievementIdsJson;
            source = AccountManager.Instance.CurrentAccount.username;
        }
        else
        {
            if (PlayerPrefs.HasKey(LocalWinsPrefsKey))
            {
                winsJson = PlayerPrefs.GetString(LocalWinsPrefsKey);
            }
            if (PlayerPrefs.HasKey(LocalUnlockedPrefsKey))
            {
                unlockedJson = PlayerPrefs.GetString(LocalUnlockedPrefsKey);
            }
            if (winsJson != null || unlockedJson != null)
            {
                source = "PlayerPrefs(local)";
            }
        }

        if (!string.IsNullOrEmpty(winsJson))
        {
            try
            {
                var collection = JsonUtility.FromJson<WinsPerClassCollection>(winsJson);
                if (collection?.entries != null)
                {
                    foreach (var entry in collection.entries)
                    {
                        if (entry.wins < 0) continue;
                        _winsPerClass[entry.classId] = entry.wins;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[AchievementManager] ReloadFromAccount : erreur de désérialisation winsPerClass — {ex.Message}");
            }
        }

        if (!string.IsNullOrEmpty(unlockedJson))
        {
            try
            {
                var collection = JsonUtility.FromJson<UnlockedIdsCollection>(unlockedJson);
                if (collection?.ids != null)
                {
                    foreach (var id in collection.ids)
                    {
                        if (string.IsNullOrEmpty(id)) continue;
                        _unlockedIds.Add(id);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[AchievementManager] ReloadFromAccount : erreur de désérialisation unlockedIds — {ex.Message}");
            }
        }

        Debug.Log($"[AchievementManager] {_winsPerClass.Count} victoire(s) et {_unlockedIds.Count} achievement(s) chargé(s) depuis {source}.");
    }

    // ── Helpers internes ──────────────────────────────────────────────────

    WinsPerClassCollection BuildWinsCollection()
    {
        var collection = new WinsPerClassCollection();
        foreach (var kvp in _winsPerClass)
        {
            collection.entries.Add(new WinsPerClassEntry
            {
                classId = kvp.Key,
                wins = kvp.Value
            });
        }
        return collection;
    }

    UnlockedIdsCollection BuildUnlockedCollection()
    {
        var collection = new UnlockedIdsCollection();
        foreach (var id in _unlockedIds)
        {
            collection.ids.Add(id);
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
    /// Crée automatiquement le singleton AchievementManager si absent après le chargement de la première scène.
    /// Garantit que AchievementManager est toujours disponible sans placement manuel dans une scène.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance == null)
        {
            var go = new GameObject("AchievementManager");
            go.AddComponent<AchievementManager>();
        }
    }
}
