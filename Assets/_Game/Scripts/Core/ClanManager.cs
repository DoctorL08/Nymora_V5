using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Singleton MonoBehaviour persistant (DontDestroyOnLoad) — gère le clan du compte courant
/// (Phase 5.5 — V0 mock local : 1 clan par compte, pas de partage entre machines).
///
/// Persistance : ClanData sérialisé en JSON dans PlayerAccountData.clanJson via AccountManager.
/// Auto-bootstrap : créé automatiquement au démarrage via RuntimeInitializeOnLoadMethod.
///
/// Calculs de niveau : délégués à ClanProgression. Le manager ne stocke que totalXP ;
/// le niveau est dérivé à la demande via ClanData.Level.
/// </summary>
[DisallowMultipleComponent]
public class ClanManager : MonoBehaviour
{
    // ── Singleton ─────────────────────────────────────────────────────────
    public static ClanManager Instance { get; private set; }

    // ── Constantes — validation des inputs CreateClan ─────────────────────
    public const int NameMinLength = 3;
    public const int NameMaxLength = 24;
    public const int TagMinLength  = 2;
    public const int TagMaxLength  = 5;

    // ── État interne ──────────────────────────────────────────────────────
    ClanData _currentClan;

    // ── Events ────────────────────────────────────────────────────────────

    /// <summary>Déclenché à toute mutation du clan (création, ajout XP, leave→null).</summary>
    public static event Action<ClanData> OnClanChanged;

    /// <summary>Déclenché pour CHAQUE niveau franchi par le clan lors d'un gain de XP (newLevel).</summary>
    public static event Action<int> OnClanLevelUp;

    // ── API publique — lecture ─────────────────────────────────────────────

    /// <summary>Retourne le clan du compte courant ou null si le joueur n'est pas membre d'un clan.</summary>
    public ClanData GetClan()
    {
        return _currentClan;
    }

    // ── API publique — écriture ────────────────────────────────────────────

    /// <summary>
    /// Crée un clan pour le compte courant. Valide les inputs (longueurs name 3-24, tag 2-5).
    /// Refuse si déjà membre d'un clan ou si aucun compte n'est connecté.
    /// Retourne true si succès, false sinon (warning loggué dans les cas d'échec).
    /// </summary>
    public bool CreateClan(string name, string tag)
    {
        if (_currentClan != null)
        {
            Debug.LogWarning("[ClanManager] CreateClan : le compte est déjà membre d'un clan.");
            return false;
        }

        if (AccountManager.Instance == null || AccountManager.Instance.CurrentAccount == null)
        {
            Debug.LogWarning("[ClanManager] CreateClan : aucun compte connecté.");
            return false;
        }

        string trimmedName = name == null ? "" : name.Trim();
        string trimmedTag  = tag  == null ? "" : tag.Trim();

        if (trimmedName.Length < NameMinLength || trimmedName.Length > NameMaxLength)
        {
            Debug.LogWarning($"[ClanManager] CreateClan : nom invalide (longueur {trimmedName.Length}, attendu {NameMinLength}-{NameMaxLength}).");
            return false;
        }

        if (trimmedTag.Length < TagMinLength || trimmedTag.Length > TagMaxLength)
        {
            Debug.LogWarning($"[ClanManager] CreateClan : tag invalide (longueur {trimmedTag.Length}, attendu {TagMinLength}-{TagMaxLength}).");
            return false;
        }

        if (!IsTagAlphanumericUnicode(trimmedTag))
        {
            Debug.LogWarning($"[ClanManager] CreateClan : tag invalide (caractères non alphanumériques) — \"{trimmedTag}\".");
            return false;
        }

        var account = AccountManager.Instance.CurrentAccount;

        _currentClan = new ClanData
        {
            id        = Guid.NewGuid().ToString("N"),
            name      = trimmedName,
            tag       = trimmedTag,
            totalXP   = 0,
            createdAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            memberDisplayNames = new List<string> { account.displayName }
        };

        SaveNow();
        Debug.Log($"[ClanManager] Clan créé — \"{_currentClan.name}\" [{_currentClan.tag}] par {account.displayName}.");
        OnClanChanged?.Invoke(_currentClan);
        return true;
    }

    /// <summary>
    /// Détruit le clan local du compte courant.
    /// Retourne true si succès, false si le compte n'avait pas de clan (warning loggué).
    /// </summary>
    public bool LeaveClan()
    {
        if (_currentClan == null)
        {
            Debug.LogWarning("[ClanManager] LeaveClan : aucun clan à quitter.");
            return false;
        }

        string previousName = _currentClan.name;
        _currentClan = null;
        SaveNow();
        Debug.Log($"[ClanManager] Clan quitté — \"{previousName}\".");
        OnClanChanged?.Invoke(null);
        return true;
    }

    /// <summary>
    /// Ajoute du XP au clan courant et persiste immédiatement.
    /// Ignore silencieusement si amount ≤ 0 ou si aucun clan n'existe.
    /// Déclenche OnClanChanged, puis OnClanLevelUp pour chaque niveau franchi.
    /// </summary>
    public void AddXPToClan(int amount)
    {
        if (amount <= 0) return;
        if (_currentClan == null) return;

        int levelBefore = _currentClan.Level;
        _currentClan.totalXP += amount;
        int levelAfter = _currentClan.Level;

        SaveNow();

        OnClanChanged?.Invoke(_currentClan);

        if (levelAfter > levelBefore)
        {
            for (int lvl = levelBefore + 1; lvl <= levelAfter; lvl++)
            {
                Debug.Log($"[ClanManager] Level up — clan \"{_currentClan.name}\" atteint le niveau {lvl}.");
                OnClanLevelUp?.Invoke(lvl);
            }
        }
    }

    // ── Persistance ────────────────────────────────────────────────────────

    /// <summary>Clé PlayerPrefs utilisée comme fallback quand aucun compte n'est connecté.</summary>
    const string LocalClanPrefsKey = "nymora_clan_local";

    /// <summary>Force la sauvegarde immédiate du clan courant (ou de l'absence de clan).</summary>
    public void SaveNow()
    {
        string json = _currentClan == null ? "" : JsonUtility.ToJson(_currentClan);

        if (AccountManager.Instance != null && AccountManager.Instance.CurrentAccount != null)
        {
            AccountManager.Instance.CurrentAccount.clanJson = json;
            AccountManager.Instance.SaveCurrentAccount();
        }
        else
        {
            PlayerPrefs.SetString(LocalClanPrefsKey, json);
            PlayerPrefs.Save();
            Debug.Log("[ClanManager] SaveNow : clan sauvegardé en local (fallback PlayerPrefs).");
        }
    }

    /// <summary>
    /// Recharge le clan courant. Source : PlayerAccountData.clanJson si compte connecté,
    /// sinon fallback PlayerPrefs local. À appeler à chaque connexion/changement de compte.
    /// Déclenche OnClanChanged en fin de chargement.
    /// </summary>
    public void ReloadFromAccount()
    {
        _currentClan = null;

        string json = null;
        if (AccountManager.Instance != null && AccountManager.Instance.CurrentAccount != null)
        {
            json = AccountManager.Instance.CurrentAccount.clanJson;
        }
        else if (PlayerPrefs.HasKey(LocalClanPrefsKey))
        {
            json = PlayerPrefs.GetString(LocalClanPrefsKey);
        }

        if (string.IsNullOrEmpty(json))
        {
            OnClanChanged?.Invoke(null);
            return;
        }

        try
        {
            var loaded = JsonUtility.FromJson<ClanData>(json);
            if (loaded != null && !string.IsNullOrEmpty(loaded.id))
            {
                _currentClan = loaded;
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[ClanManager] ReloadFromAccount : erreur de désérialisation — {ex.Message}");
            _currentClan = null;
        }

        OnClanChanged?.Invoke(_currentClan);
    }

    // ── Helper interne ────────────────────────────────────────────────────

    /// <summary>
    /// Vérifie qu'un tag ne contient que des caractères alphanumériques (lettres Unicode + chiffres).
    /// </summary>
    static bool IsTagAlphanumericUnicode(string tag)
    {
        if (string.IsNullOrEmpty(tag)) return false;
        for (int i = 0; i < tag.Length; i++)
        {
            if (!char.IsLetterOrDigit(tag, i)) return false;
        }
        return true;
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
    /// Crée automatiquement le singleton ClanManager si absent après le chargement de la première scène.
    /// Garantit que ClanManager est toujours disponible sans placement manuel dans une scène.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance == null)
        {
            var go = new GameObject("ClanManager");
            go.AddComponent<ClanManager>();
        }
    }
}
