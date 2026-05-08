using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

/// <summary>
/// Phase 5.7 — Singleton persistant (DontDestroyOnLoad) gérant le routage des messages
/// de chat entre les 5 canaux (Global, PrivateMessage, Combat, Clan, System) et les
/// abonnés UI (ChatUI). Auto-bootstrap via RuntimeInitializeOnLoadMethod, pattern
/// identique à ClanManager.Bootstrap.
///
/// Réseau : utilise PhotonNetwork.RaiseEvent (codes 199-201) plutôt que des RPC pour
/// éviter la complexité PhotonView cross-scene. Le Système et le Clan (V0 mock local)
/// sont local-only. Les MP V0 cherchent le destinataire dans la room HUB_GLOBAL via
/// RaiseEventOptions.TargetActors.
///
/// Si Photon n'est pas connecté, ChatSystem fonctionne en local (Système + Clan mock)
/// et toute tentative d'envoi réseau émet un message Système d'erreur.
/// </summary>
[DisallowMultipleComponent]
public class ChatSystem : MonoBehaviour, IOnEventCallback
{
    public static ChatSystem Instance { get; private set; }

    public const int MaxHistoryPerChannel = 100;

    // ── Codes Photon RaiseEvent (0..199 autorisés ; >= 200 réservés système Photon)
    const byte EVT_GLOBAL  = 100;
    const byte EVT_PRIVATE = 101;
    const byte EVT_COMBAT  = 102;

    // ── Events publics ────────────────────────────────────────────────────
    public static event Action<ChatMessage> OnMessageReceived;
    public static event Action<string> OnPrivateChannelOpened;
    public static event Action<ChatChannelType, string> OnUnreadCountIncremented;
    public static event Action<ChatChannelType, string> OnChannelMarkedRead;

    // ── État interne ──────────────────────────────────────────────────────
    readonly Dictionary<ChatChannelType, Queue<ChatMessage>> _history =
        new Dictionary<ChatChannelType, Queue<ChatMessage>>();
    readonly Dictionary<string, Queue<ChatMessage>> _privateHistory =
        new Dictionary<string, Queue<ChatMessage>>();
    readonly Dictionary<ChatChannelType, int> _unreadByType =
        new Dictionary<ChatChannelType, int>();
    readonly Dictionary<string, int> _unreadByPartner =
        new Dictionary<string, int>();
    readonly List<string> _openPrivateChannels = new List<string>();

    // ── Lifecycle ─────────────────────────────────────────────────────────

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        foreach (ChatChannelType t in Enum.GetValues(typeof(ChatChannelType)))
        {
            if (t == ChatChannelType.PrivateMessage) continue;
            _history[t] = new Queue<ChatMessage>();
            _unreadByType[t] = 0;
        }
    }

    void OnEnable()
    {
        PhotonNetwork.AddCallbackTarget(this);

        if (MMRManager.Instance != null) { /* hooks stat */ }
        MMRManager.OnRankChanged          += HandleRankChanged;
        AchievementManager.OnAchievementUnlocked += HandleAchievementUnlocked;
        ClanManager.OnClanLevelUp         += HandleClanLevelUp;
        ClanManager.OnClanChanged         += HandleClanChanged;
    }

    void OnDisable()
    {
        PhotonNetwork.RemoveCallbackTarget(this);

        MMRManager.OnRankChanged          -= HandleRankChanged;
        AchievementManager.OnAchievementUnlocked -= HandleAchievementUnlocked;
        ClanManager.OnClanLevelUp         -= HandleClanLevelUp;
        ClanManager.OnClanChanged         -= HandleClanChanged;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (Instance == null)
        {
            var go = new GameObject("ChatSystem");
            go.AddComponent<ChatSystem>();
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    public static string LocalUsername()
    {
        if (!string.IsNullOrEmpty(PhotonNetwork.NickName)) return PhotonNetwork.NickName;
        var acc = AccountManager.Instance?.CurrentAccount;
        if (acc != null && !string.IsNullOrEmpty(acc.displayName)) return acc.displayName;
        // Fallback unique par client (évite collision "Joueur" entre 2 ParrelSync non loggués).
        if (PhotonNetwork.IsConnected && PhotonNetwork.LocalPlayer != null)
            return $"Joueur#{PhotonNetwork.LocalPlayer.ActorNumber}";
        return "Joueur";
    }

    static string NormalizeKey(string username) =>
        string.IsNullOrEmpty(username) ? "" : username.Trim().ToLowerInvariant();

    static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    // ── API publique : envoi ─────────────────────────────────────────────

    public void SendGlobal(string text)
    {
        text = text == null ? "" : text.Trim();
        if (text.Length == 0) return;

        var msg = new ChatMessage
        {
            channelType  = ChatChannelType.Global,
            sender       = LocalUsername(),
            recipient    = "",
            text         = text,
            timestampUtc = Now(),
            isLocalOnly  = false
        };

        AppendToHistory(msg);
        OnMessageReceived?.Invoke(msg);

        if (PhotonNetwork.InRoom)
        {
            object[] payload = PackMessage(msg);
            var opts = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
            PhotonNetwork.RaiseEvent(EVT_GLOBAL, payload, opts, SendOptions.SendReliable);
        }
        else
        {
            EmitSystem("Réseau indisponible — message Global envoyé en local uniquement.");
        }
    }

    public void SendPrivateMessage(string targetUsername, string text)
    {
        text = text == null ? "" : text.Trim();
        if (text.Length == 0) return;
        if (string.IsNullOrEmpty(targetUsername))
        {
            EmitSystem("Destinataire vide — message privé non envoyé.");
            return;
        }

        var msg = new ChatMessage
        {
            channelType  = ChatChannelType.PrivateMessage,
            sender       = LocalUsername(),
            recipient    = targetUsername,
            text         = text,
            timestampUtc = Now(),
            isLocalOnly  = false
        };

        AppendToHistory(msg);
        OnMessageReceived?.Invoke(msg);

        // Cibler l'acteur Photon dont le NickName matche.
        if (!PhotonNetwork.InRoom)
        {
            EmitSystem("Réseau indisponible — message privé non transmis.");
            return;
        }

        Player target = null;
        foreach (var p in PhotonNetwork.PlayerListOthers)
        {
            if (p != null && string.Equals(p.NickName, targetUsername, StringComparison.OrdinalIgnoreCase))
            { target = p; break; }
        }

        if (target == null)
        {
            EmitSystem($"Joueur \"{targetUsername}\" introuvable dans le hub — message non transmis.");
            return;
        }

        object[] payload = PackMessage(msg);
        var opts = new RaiseEventOptions { TargetActors = new[] { target.ActorNumber } };
        PhotonNetwork.RaiseEvent(EVT_PRIVATE, payload, opts, SendOptions.SendReliable);
    }

    public void SendCombat(string text)
    {
        text = text == null ? "" : text.Trim();
        if (text.Length == 0) return;

        var msg = new ChatMessage
        {
            channelType  = ChatChannelType.Combat,
            sender       = LocalUsername(),
            recipient    = "",
            text         = text,
            timestampUtc = Now(),
            isLocalOnly  = false
        };

        AppendToHistory(msg);
        OnMessageReceived?.Invoke(msg);

        if (PhotonNetwork.InRoom)
        {
            object[] payload = PackMessage(msg);
            var opts = new RaiseEventOptions { Receivers = ReceiverGroup.Others };
            PhotonNetwork.RaiseEvent(EVT_COMBAT, payload, opts, SendOptions.SendReliable);
        }
    }

    public void SendClan(string text)
    {
        text = text == null ? "" : text.Trim();
        if (text.Length == 0) return;

        // V0 mock : ClanManager est local (pas de membres distants synchronisés).
        // Le message est ajouté localement uniquement.
        var msg = new ChatMessage
        {
            channelType  = ChatChannelType.Clan,
            sender       = LocalUsername(),
            recipient    = "",
            text         = text,
            timestampUtc = Now(),
            isLocalOnly  = true
        };

        AppendToHistory(msg);
        OnMessageReceived?.Invoke(msg);
    }

    public void EmitSystem(string text)
    {
        text = text == null ? "" : text.Trim();
        if (text.Length == 0) return;

        var msg = new ChatMessage
        {
            channelType  = ChatChannelType.System,
            sender       = "Système",
            recipient    = "",
            text         = text,
            timestampUtc = Now(),
            isLocalOnly  = true
        };

        AppendToHistory(msg);
        OnMessageReceived?.Invoke(msg);
    }

    // Helpers statiques pour Phase 5.8 et CombatInitializer (futur)
    public static void NotifyChallengeReceived(string fromUsername) =>
        Instance?.EmitSystem($"Défi reçu de {fromUsername}.");
    public static void NotifyOpponentForfeit(string opponentName) =>
        Instance?.EmitSystem($"{opponentName} a abandonné — victoire par forfait.");

    // ── API publique : lecture ───────────────────────────────────────────

    public IReadOnlyList<ChatMessage> GetHistory(ChatChannelType type, string partnerUsername = null)
    {
        if (type == ChatChannelType.PrivateMessage)
        {
            if (string.IsNullOrEmpty(partnerUsername)) return Array.Empty<ChatMessage>();
            string key = NormalizeKey(partnerUsername);
            if (_privateHistory.TryGetValue(key, out var q)) return new List<ChatMessage>(q);
            return Array.Empty<ChatMessage>();
        }
        if (_history.TryGetValue(type, out var qq)) return new List<ChatMessage>(qq);
        return Array.Empty<ChatMessage>();
    }

    public IReadOnlyList<string> GetOpenPrivateChannels() => _openPrivateChannels;

    public void MarkChannelRead(ChatChannelType type, string partnerUsername = null)
    {
        if (type == ChatChannelType.PrivateMessage)
        {
            if (string.IsNullOrEmpty(partnerUsername)) return;
            string key = NormalizeKey(partnerUsername);
            if (_unreadByPartner.ContainsKey(key)) _unreadByPartner[key] = 0;
            OnChannelMarkedRead?.Invoke(type, partnerUsername);
        }
        else
        {
            if (_unreadByType.ContainsKey(type)) _unreadByType[type] = 0;
            OnChannelMarkedRead?.Invoke(type, null);
        }
    }

    public int GetUnreadCount(ChatChannelType type, string partnerUsername = null)
    {
        if (type == ChatChannelType.PrivateMessage)
        {
            if (string.IsNullOrEmpty(partnerUsername)) return 0;
            string key = NormalizeKey(partnerUsername);
            return _unreadByPartner.TryGetValue(key, out int n) ? n : 0;
        }
        return _unreadByType.TryGetValue(type, out int v) ? v : 0;
    }

    // ── Implémentation IOnEventCallback ──────────────────────────────────

    public void OnEvent(EventData photonEvent)
    {
        switch (photonEvent.Code)
        {
            case EVT_GLOBAL:
            case EVT_PRIVATE:
            case EVT_COMBAT:
                if (photonEvent.CustomData is object[] data)
                {
                    var msg = UnpackMessage(data);
                    if (msg != null) ReceiveRemote(msg);
                }
                break;
        }
    }

    void ReceiveRemote(ChatMessage msg)
    {
        AppendToHistory(msg);
        IncrementUnread(msg);
        OnMessageReceived?.Invoke(msg);
    }

    // ── Sérialisation Photon ─────────────────────────────────────────────

    static object[] PackMessage(ChatMessage m) => new object[]
    {
        (byte)m.channelType,
        m.sender ?? "",
        m.recipient ?? "",
        m.text ?? "",
        m.timestampUtc
    };

    static ChatMessage UnpackMessage(object[] data)
    {
        if (data == null || data.Length < 5) return null;
        try
        {
            return new ChatMessage
            {
                channelType  = (ChatChannelType)(byte)data[0],
                sender       = (string)data[1],
                recipient    = (string)data[2],
                text         = (string)data[3],
                timestampUtc = Convert.ToInt64(data[4]),
                isLocalOnly  = false
            };
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[ChatSystem] UnpackMessage erreur : {ex.Message}");
            return null;
        }
    }

    // ── Stockage interne ─────────────────────────────────────────────────

    void AppendToHistory(ChatMessage msg)
    {
        if (msg.channelType == ChatChannelType.PrivateMessage)
        {
            string self = LocalUsername();
            string partner = string.Equals(msg.sender, self, StringComparison.OrdinalIgnoreCase)
                ? msg.recipient
                : msg.sender;
            string key = NormalizeKey(partner);
            if (!_privateHistory.TryGetValue(key, out var q))
            {
                q = new Queue<ChatMessage>();
                _privateHistory[key] = q;
            }
            q.Enqueue(msg);
            while (q.Count > MaxHistoryPerChannel) q.Dequeue();

            if (!_openPrivateChannels.Contains(partner))
            {
                _openPrivateChannels.Add(partner);
                OnPrivateChannelOpened?.Invoke(partner);
            }
        }
        else
        {
            if (!_history.TryGetValue(msg.channelType, out var q))
            {
                q = new Queue<ChatMessage>();
                _history[msg.channelType] = q;
            }
            q.Enqueue(msg);
            while (q.Count > MaxHistoryPerChannel) q.Dequeue();
        }
    }

    void IncrementUnread(ChatMessage msg)
    {
        if (msg.channelType == ChatChannelType.PrivateMessage)
        {
            string self = LocalUsername();
            string partner = string.Equals(msg.sender, self, StringComparison.OrdinalIgnoreCase)
                ? msg.recipient
                : msg.sender;
            string key = NormalizeKey(partner);
            _unreadByPartner.TryGetValue(key, out int n);
            _unreadByPartner[key] = n + 1;
            OnUnreadCountIncremented?.Invoke(msg.channelType, partner);
        }
        else
        {
            _unreadByType.TryGetValue(msg.channelType, out int n);
            _unreadByType[msg.channelType] = n + 1;
            OnUnreadCountIncremented?.Invoke(msg.channelType, null);
        }
    }

    // ── Hooks Système ────────────────────────────────────────────────────

    void HandleRankChanged(MMRRank rank) =>
        EmitSystem($"Promotion : nouveau rang {rank}.");

    void HandleAchievementUnlocked(string id) =>
        EmitSystem($"Succès débloqué : {id}.");

    void HandleClanLevelUp(int newLevel) =>
        EmitSystem($"Votre clan vient d'atteindre le niveau {newLevel} !");

    ClanData _lastClan;
    void HandleClanChanged(ClanData clan)
    {
        bool wasInClan = _lastClan != null;
        bool isInClan  = clan != null;
        if (!wasInClan && isInClan) EmitSystem($"Vous avez rejoint le clan [{clan.tag}] {clan.name}.");
        else if (wasInClan && !isInClan) EmitSystem("Vous avez quitté votre clan.");
        _lastClan = clan;
    }
}
