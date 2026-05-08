using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Photon.Pun;

/// <summary>
/// Gestionnaire persistant du hub — point central pour les transitions de scène.
/// Survit au changement de scène (DontDestroyOnLoad) pour que CombatInitializer
/// puisse détecter sa présence et afficher le bouton "Retour au Hub".
/// </summary>
public class HubManager : MonoBehaviour
{
    public static HubManager Instance { get; private set; }

    [Header("Scènes")]
    [Tooltip("Nom de la scène de combat pour l'entraînement solo (vs IA).")]
    public string trainingSceneName = "Training";
    [Tooltip("Nom de cette scène hub.")]
    public string hubSceneName = "Hub";

    /// <summary>
    /// Deck personnalisé sélectionné dans le hub.
    /// Si non null et contient 6 sorts, il est appliqué au joueur en combat
    /// (via CombatInitializer.ApplyRandomSpellDecksIfConfigured).
    /// </summary>
    public List<SpellData> SelectedDeck { get; set; }

    /// <summary>Déclenché quand le joueur change de classe dans le deck builder.</summary>
    public static event Action<ClassData> OnClassChanged;

    private ClassData _selectedClass;
    /// <summary>
    /// Classe Nymora sélectionnée dans le hub.
    /// Le passif et le pool de sorts sont déduits de cette classe au lancement du combat.
    /// </summary>
    public ClassData SelectedClass
    {
        get => _selectedClass;
        set
        {
            _selectedClass = value;
            OnClassChanged?.Invoke(value);
            PushSelectedClassToPhoton();
        }
    }

    /// <summary>
    /// Wrapper de compatibilité — appelle PushAccountStatsToPhoton.
    /// Conservé pour ne pas casser les call-sites existants (HubNetworkSpawner, etc.).
    /// </summary>
    public static void PushSelectedClassToPhoton()
    {
        PushAccountStatsToPhoton();
    }

    /// <summary>
    /// Diffuse les stats complètes du compte local via Photon CustomProperties :
    /// classId (si classe sélectionnée), mmr, wins, totalGames, clanTag, clanName, clanLevel.
    /// No-op si le joueur n'est pas dans une room.
    /// </summary>
    public static void PushAccountStatsToPhoton()
    {
        if (!PhotonNetwork.InRoom) return;

        var account = AccountManager.Instance?.CurrentAccount;
        var clan    = ClanManager.Instance?.GetClan();

        var props = new ExitGames.Client.Photon.Hashtable
        {
            { "mmr",        account != null ? account.mmr        : 1000 },
            { "wins",       account != null ? account.wins       : 0    },
            { "totalGames", account != null ? account.totalGames : 0    },
            { "clanTag",    clan != null ? clan.tag   : ""              },
            { "clanName",   clan != null ? clan.name  : ""              },
            { "clanLevel",  clan != null ? clan.Level : 0               }
        };

        // classId seulement si une classe est sélectionnée
        if (Instance?._selectedClass != null)
            props["classId"] = (int)Instance._selectedClass.classId;

        PhotonNetwork.LocalPlayer.SetCustomProperties(props);
    }

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        // Abonnements : re-push les stats dès que MMR ou clan changent
        MMRManager.OnMMRChanged  += OnMMRChangedHandler;
        ClanManager.OnClanChanged += OnClanChangedHandler;

        // Sélectionner Ghostra par défaut si aucune classe n'a encore été choisie.
        // On passe par le setter pour déclencher OnClassChanged et PushAccountStatsToPhoton
        // (PushAccountStatsToPhoton ne fait rien si on n'est pas encore en room, ce qui est
        //  normal ici — HubNetworkSpawner.OnJoinedRoom s'en chargera au bon moment).
        if (_selectedClass == null)
            SelectedClass = LoadClassById(NymoraClassId.Ghostra);
    }

    void OnMMRChangedHandler(int mmr, int delta)   => PushAccountStatsToPhoton();
    void OnClanChangedHandler(ClanData clan)        => PushAccountStatsToPhoton();

    /// <summary>Charge un ClassData depuis le ClassRegistry par son identifiant de classe.</summary>
    public static ClassData LoadClassById(NymoraClassId id)
    {
        var registry = Resources.Load<NymoraClassRegistry>("NymoraClasses/ClassRegistry");
        if (registry?.classes == null) return null;
        foreach (var cls in registry.classes)
            if (cls != null && cls.classId == id) return cls;
        return null;
    }

    void OnDestroy()
    {
        MMRManager.OnMMRChanged   -= OnMMRChangedHandler;
        ClanManager.OnClanChanged -= OnClanChangedHandler;
        if (Instance == this) Instance = null;
    }

    /// <summary>Lance le mode entraînement (combat solo vs IA).</summary>
    public void LaunchTraining()
    {
        Debug.Log($"[HubManager] Lancement entraînement → {trainingSceneName}");
        SceneManager.LoadScene(trainingSceneName);
    }

    /// <summary>Retourne au hub depuis n'importe quelle scène (statique pour usage depuis CombatInitializer).</summary>
    public static void ReturnToHub()
    {
        string hub = Instance != null ? Instance.hubSceneName : "Hub";
        Debug.Log($"[HubManager] Retour au hub → {hub}");
        SceneManager.LoadScene(hub);
    }
}
