using System;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Phase 5.8 — Système de défi joueur-vs-joueur (challenge direct).
///
/// Protocole Photon RaiseEvent (codes 210/211) :
///   • CHALLENGE_REQUEST  : sender → target — { challengerName, matchRoomName }
///   • CHALLENGE_RESPONSE : target → sender — { responderName, accepted, matchRoomName }
///
/// Sur réception d'un défi : popup "X t'a défié — Accepter / Refuser" (ChallengePopup
/// inline ci-dessous) + notification Système dans le chat.
/// Sur acceptation : V0 placeholder — on émet un message Système et logge un TODO V1
/// pour le launch effectif du match (création/jonction de la matchRoom + LoadLevel).
///
/// Auto-bootstrap via RuntimeInitializeOnLoadMethod, pattern identique à ChatSystem.
/// </summary>
[DisallowMultipleComponent]
public class ChallengeSystem : MonoBehaviour, IOnEventCallback
{
    public static ChallengeSystem Instance { get; private set; }

    // Codes Photon RaiseEvent (0..199 autorisés ; >= 200 réservés système Photon).
    const byte EVT_CHALLENGE_REQUEST  = 110;
    const byte EVT_CHALLENGE_RESPONSE = 111;

    // ── Lifecycle ────────────────────────────────────────────────────────

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    void OnEnable()  => PhotonNetwork.AddCallbackTarget(this);
    void OnDisable() => PhotonNetwork.RemoveCallbackTarget(this);

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (Instance == null)
        {
            var go = new GameObject("ChallengeSystem");
            go.AddComponent<ChallengeSystem>();
        }
    }

    // ── API publique ─────────────────────────────────────────────────────

    /// <summary>Envoie un défi au joueur cible (résolu côté UI via ActorNumber Photon).</summary>
    public void SendChallenge(int targetActorNumber, string targetUsername)
    {
        if (!PhotonNetwork.InRoom)
        {
            ChatSystem.Instance?.EmitSystem("Réseau indisponible — défi non envoyé.");
            return;
        }

        // V0 : on génère un nom de room candidat, mais le launch réel est laissé V1.
        string roomName = $"challenge_{Guid.NewGuid():N}".Substring(0, 20);
        string challengerName = LocalUsername();

        var payload = new object[] { challengerName, roomName };
        var opts = new RaiseEventOptions { TargetActors = new[] { targetActorNumber } };
        PhotonNetwork.RaiseEvent(EVT_CHALLENGE_REQUEST, payload, opts, SendOptions.SendReliable);

        ChatSystem.Instance?.EmitSystem($"Défi envoyé à {targetUsername} — en attente de réponse…");
    }

    /// <summary>Réponse à un défi reçu (appelé par ChallengePopup).</summary>
    internal void RespondToChallenge(int challengerActorNumber, string challengerName, string roomName, bool accepted)
    {
        if (!PhotonNetwork.InRoom)
        {
            ChatSystem.Instance?.EmitSystem("Réseau indisponible — réponse au défi non envoyée.");
            return;
        }

        var payload = new object[] { LocalUsername(), accepted, roomName };
        var opts = new RaiseEventOptions { TargetActors = new[] { challengerActorNumber } };
        PhotonNetwork.RaiseEvent(EVT_CHALLENGE_RESPONSE, payload, opts, SendOptions.SendReliable);

        if (accepted)
        {
            ChatSystem.Instance?.EmitSystem($"Défi de {challengerName} accepté — match à venir.");
            LaunchChallengeMatch_PlaceholderV0(roomName, isHost: false);
        }
        else
        {
            ChatSystem.Instance?.EmitSystem($"Défi de {challengerName} refusé.");
        }
    }

    // ── Implémentation IOnEventCallback ──────────────────────────────────

    public void OnEvent(EventData photonEvent)
    {
        switch (photonEvent.Code)
        {
            case EVT_CHALLENGE_REQUEST:
                if (photonEvent.CustomData is object[] req && req.Length >= 2)
                {
                    string challengerName = req[0] as string;
                    string roomName = req[1] as string;
                    int challengerActor = photonEvent.Sender;
                    HandleChallengeRequest(challengerActor, challengerName, roomName);
                }
                break;

            case EVT_CHALLENGE_RESPONSE:
                if (photonEvent.CustomData is object[] resp && resp.Length >= 3)
                {
                    string responderName = resp[0] as string;
                    bool accepted = (bool)resp[1];
                    string roomName = resp[2] as string;
                    HandleChallengeResponse(responderName, accepted, roomName);
                }
                break;
        }
    }

    void HandleChallengeRequest(int challengerActor, string challengerName, string roomName)
    {
        if (string.IsNullOrEmpty(challengerName)) challengerName = "Joueur";
        ChatSystem.NotifyChallengeReceived(challengerName);
        ChallengePopup.Show(challengerActor, challengerName, roomName);
    }

    void HandleChallengeResponse(string responderName, bool accepted, string roomName)
    {
        if (accepted)
        {
            ChatSystem.Instance?.EmitSystem($"{responderName} a accepté votre défi — match à venir.");
            LaunchChallengeMatch_PlaceholderV0(roomName, isHost: true);
        }
        else
        {
            ChatSystem.Instance?.EmitSystem($"{responderName} a refusé votre défi.");
        }
    }

    /// <summary>
    /// V0 placeholder : log un TODO clair. V1 devra :
    ///   1. host : LeaveRoom(HUB_GLOBAL) → CreateRoom(roomName, maxPlayers=2)
    ///   2. guest : LeaveRoom(HUB_GLOBAL) → JoinRoom(roomName)
    ///   3. AutomaticallySyncScene = true ; host call PhotonNetwork.LoadLevel("Ranked1v1")
    /// (similaire à HubMatchmaker.JoinOrCreateMatchRoom, mais avec roomName fixé au lieu de random)
    /// </summary>
    void LaunchChallengeMatch_PlaceholderV0(string roomName, bool isHost)
    {
        Debug.Log($"[ChallengeSystem] (V0 placeholder) Launch défi — host={isHost}, room=\"{roomName}\". " +
                  "À brancher en V1 sur HubMatchmaker / PhotonNetwork.LoadLevel(Ranked1v1).");
        ChatSystem.Instance?.EmitSystem("⚙ Match de défi prêt — launch effectif à venir (Phase 5.8 V1).");
    }

    static string LocalUsername() => ChatSystem.LocalUsername();
}

// ─────────────────────────────────────────────────────────────────────────────
// Phase 5.8 — Popup affichée au receveur d'un défi.
// ─────────────────────────────────────────────────────────────────────────────

internal class ChallengePopup : MonoBehaviour
{
    static ChallengePopup _instance;

    int _challengerActor;
    string _challengerName;
    string _roomName;

    static readonly Color BgPanel    = new Color(0.08f, 0.08f, 0.12f, 0.96f);
    static readonly Color AccentGold = new Color(0.788f, 0.659f, 0.298f, 1f);
    static readonly Color BtnRed     = new Color(0.65f, 0.30f, 0.25f, 1f);

    public static void Show(int challengerActor, string challengerName, string roomName)
    {
        if (_instance == null)
        {
            var canvas = FindObjectOfType<Canvas>();
            if (canvas == null)
            {
                Debug.LogWarning("[ChallengePopup] Aucun Canvas — popup non instanciable.");
                return;
            }
            var go = new GameObject("ChallengePopup");
            go.transform.SetParent(canvas.transform, false);
            _instance = go.AddComponent<ChallengePopup>();
            _instance.BuildUI();
        }
        _instance._challengerActor = challengerActor;
        _instance._challengerName = challengerName;
        _instance._roomName = roomName;
        _instance.RefreshAndShow();
    }

    GameObject _root;
    TextMeshProUGUI _titleTmp;

    void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }

    void BuildUI()
    {
        _root = new GameObject("Panel", typeof(RectTransform));
        _root.transform.SetParent(transform, false);
        var rt = (RectTransform)_root.transform;
        rt.sizeDelta = new Vector2(320f, 140f);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, 80f);  // au-dessus du centre
        _root.AddComponent<Image>().color = BgPanel;

        var titleGo = UIChild(_root, "Title");
        var tRt = (RectTransform)titleGo.transform;
        tRt.anchorMin = new Vector2(0f, 1f); tRt.anchorMax = new Vector2(1f, 1f);
        tRt.pivot = new Vector2(0.5f, 1f);
        tRt.sizeDelta = new Vector2(-16f, 60f);
        tRt.anchoredPosition = new Vector2(0f, -8f);
        _titleTmp = titleGo.AddComponent<TextMeshProUGUI>();
        _titleTmp.fontSize = 12f;
        _titleTmp.color = Color.white;
        _titleTmp.alignment = TextAlignmentOptions.Center;
        _titleTmp.enableWordWrapping = true;
        _titleTmp.raycastTarget = false;
        OracleUIImportantFont.Apply(_titleTmp);

        BuildBtn("AcceptBtn", "Accepter", new Vector2(-78f, 12f), AccentGold, OnAccept);
        BuildBtn("DeclineBtn", "Refuser", new Vector2(78f, 12f), BtnRed, OnDecline);
    }

    void BuildBtn(string name, string label, Vector2 pos, Color color, System.Action onClick)
    {
        var go = UIChild(_root, name);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = new Vector2(0.5f, 0f); rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = new Vector2(120f, 32f);
        rt.anchoredPosition = pos;
        var img = go.AddComponent<Image>();
        img.color = color;
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(() => onClick?.Invoke());

        var lblGo = UIChild(go, "L");
        var lRt = (RectTransform)lblGo.transform;
        lRt.anchorMin = Vector2.zero; lRt.anchorMax = Vector2.one;
        lRt.offsetMin = lRt.offsetMax = Vector2.zero;
        var lbl = lblGo.AddComponent<TextMeshProUGUI>();
        lbl.text = label;
        lbl.fontSize = 11f;
        lbl.color = new Color(0.10f, 0.07f, 0.03f, 1f);
        lbl.alignment = TextAlignmentOptions.Center;
        lbl.fontStyle = FontStyles.Bold;
        lbl.raycastTarget = false;
        OracleUIImportantFont.Apply(lbl);
    }

    void RefreshAndShow()
    {
        if (_titleTmp != null)
            _titleTmp.text = $"<b>{_challengerName}</b> t'a défié en duel.\n\nAccepter le combat ?";
        if (_root != null)
        {
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
        }
    }

    void OnAccept()
    {
        ChallengeSystem.Instance?.RespondToChallenge(_challengerActor, _challengerName, _roomName, accepted: true);
        Close();
    }

    void OnDecline()
    {
        ChallengeSystem.Instance?.RespondToChallenge(_challengerActor, _challengerName, _roomName, accepted: false);
        Close();
    }

    void Close()
    {
        if (_root != null) _root.SetActive(false);
    }

    static GameObject UIChild(GameObject parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent.transform, false);
        return go;
    }
}
