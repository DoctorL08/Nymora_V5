using System;
using UnityEngine;

/// <summary>
/// Singleton MonoBehaviour persistant (DontDestroyOnLoad) — gère l'accès en lecture/écriture
/// au MMR du compte courant et expose des events pour les changements de MMR et de rang.
///
/// Le MMR vit dans <see cref="PlayerAccountData.mmr"/> ; ce manager n'a pas de stockage propre.
/// Auto-bootstrap : créé automatiquement au démarrage via RuntimeInitializeOnLoadMethod.
/// </summary>
[DisallowMultipleComponent]
public class MMRManager : MonoBehaviour
{
    public static MMRManager Instance { get; private set; }

    /// <summary>Déclenché après une modification effective du MMR. Args : (newMMR, deltaApplied).</summary>
    public static event Action<int, int> OnMMRChanged;

    /// <summary>Déclenché lorsque le rang dérivé du MMR change suite à un ApplyMMRDelta.</summary>
    public static event Action<MMRRank> OnRankChanged;

    /// <summary>
    /// Retourne le MMR du compte courant, ou 1000 si aucun compte n'est connecté.
    /// </summary>
    public int GetMMR()
    {
        var account = AccountManager.Instance?.CurrentAccount;
        if (account == null) return 1000;
        return account.mmr;
    }

    /// <summary>
    /// Retourne le rang dérivé du MMR courant via <see cref="MMRRanker.GetRankFromMMR"/>.
    /// </summary>
    public MMRRank GetRank()
    {
        return MMRRanker.GetRankFromMMR(GetMMR());
    }

    /// <summary>
    /// Applique un delta au MMR du compte courant, clampe à zéro, persiste, et déclenche les events.
    /// Sans effet si delta vaut 0, si aucun compte n'est connecté, ou si le clamp annule l'opération.
    /// </summary>
    public void ApplyMMRDelta(int delta)
    {
        if (delta == 0) return;

        var account = AccountManager.Instance?.CurrentAccount;
        if (account == null)
        {
            Debug.LogWarning("[MMRManager] ApplyMMRDelta : aucun compte connecté, opération ignorée.");
            return;
        }

        int mmrBefore = account.mmr;
        int mmrAfter = Mathf.Max(0, mmrBefore + delta);
        if (mmrAfter == mmrBefore) return;

        account.mmr = mmrAfter;
        AccountManager.Instance.SaveCurrentAccount();

        MMRRank rankBefore = MMRRanker.GetRankFromMMR(mmrBefore);
        MMRRank rankAfter = MMRRanker.GetRankFromMMR(mmrAfter);

        OnMMRChanged?.Invoke(mmrAfter, mmrAfter - mmrBefore);

        if (rankAfter != rankBefore)
        {
            Debug.Log($"[MMRManager] Rank changed: {rankBefore} → {rankAfter}");
            OnRankChanged?.Invoke(rankAfter);
        }
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>
    /// Crée automatiquement le singleton MMRManager si absent après le chargement de la première scène.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance == null)
        {
            var go = new GameObject("MMRManager");
            go.AddComponent<MMRManager>();
        }
    }
}
