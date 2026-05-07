using System;
using UnityEngine;

/// <summary>
/// Singleton MonoBehaviour persistant (DontDestroyOnLoad) — gère l'accès en lecture/écriture
/// au solde de Nymos du compte courant et expose un event pour les changements de solde.
///
/// Le solde vit dans <see cref="PlayerAccountData.nymos"/> ; ce manager n'a pas de stockage propre.
/// Auto-bootstrap : créé automatiquement au démarrage via RuntimeInitializeOnLoadMethod.
/// </summary>
[DisallowMultipleComponent]
public class NymoManager : MonoBehaviour
{
    public static NymoManager Instance { get; private set; }

    /// <summary>Déclenché après une modification effective du solde de Nymos. Args : (newBalance, deltaApplied).</summary>
    public static event Action<int, int> OnNymosChanged;

    /// <summary>
    /// Retourne le solde de Nymos du compte courant, ou 0 si aucun compte n'est connecté.
    /// </summary>
    public int GetNymos()
    {
        return AccountManager.Instance?.CurrentAccount?.nymos ?? 0;
    }

    /// <summary>
    /// Crédite le solde de Nymos du compte courant, persiste, et déclenche l'event.
    /// Sans effet si amount &lt;= 0 ou si aucun compte n'est connecté.
    /// </summary>
    public void AddNymos(int amount)
    {
        if (amount <= 0) return;

        var account = AccountManager.Instance?.CurrentAccount;
        if (account == null)
        {
            Debug.LogWarning("[NymoManager] AddNymos : aucun compte connecté, opération ignorée.");
            return;
        }

        int nymosBefore = account.nymos;
        int nymosAfter = nymosBefore + amount;

        account.nymos = nymosAfter;
        AccountManager.Instance.SaveCurrentAccount();

        OnNymosChanged?.Invoke(nymosAfter, amount);
    }

    /// <summary>
    /// Tente de débiter le solde de Nymos du compte courant. Retourne true si le débit a eu lieu,
    /// false en cas d'input invalide, d'absence de compte, ou de solde insuffisant (aucun event déclenché).
    /// </summary>
    public bool TrySpendNymos(int amount)
    {
        if (amount <= 0) return false;

        var account = AccountManager.Instance?.CurrentAccount;
        if (account == null)
        {
            Debug.LogWarning("[NymoManager] TrySpendNymos : aucun compte connecté, opération ignorée.");
            return false;
        }

        if (account.nymos < amount) return false;

        account.nymos -= amount;
        AccountManager.Instance.SaveCurrentAccount();

        OnNymosChanged?.Invoke(account.nymos, -amount);
        return true;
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
    /// Crée automatiquement le singleton NymoManager si absent après le chargement de la première scène.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance == null)
        {
            var go = new GameObject("NymoManager");
            go.AddComponent<NymoManager>();
        }
    }
}
