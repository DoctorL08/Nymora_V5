using System;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Phase 5.8 — Menu joueur contextuel (popup) ouvert au clic sur un pseudo de chat
/// ou sur l'avatar d'un joueur dans le Hub.
///
/// Affiche :
///   • Pseudo + classe préférée (résolue via CustomProperties Photon "classId" si en room)
///   • Boutons : Message privé (ouvre le canal Privé du ChatUI), Lancer un défi (ChallengeSystem)
///
/// Pattern : singleton lazy + popup unique recyclé. Open(username) ferme le précédent.
/// </summary>
[DisallowMultipleComponent]
public class PlayerContextMenu : MonoBehaviour
{
    public static PlayerContextMenu Instance { get; private set; }

    // ── Palette ──────────────────────────────────────────────────────────
    static readonly Color BgPanel    = new Color(0.08f, 0.08f, 0.12f, 0.96f);
    static readonly Color BgRow      = new Color(0.13f, 0.13f, 0.18f, 1f);
    static readonly Color AccentGold = new Color(0.788f, 0.659f, 0.298f, 1f);
    static readonly Color AccentGoldH = new Color(0.88f, 0.75f, 0.38f, 1f);
    static readonly Color BtnDanger  = new Color(0.65f, 0.30f, 0.25f, 1f);
    static readonly Color TextWhite  = Color.white;
    static readonly Color TextDim    = new Color(0.65f, 0.65f, 0.70f, 1f);

    GameObject _root;
    RectTransform _rootRt;
    TextMeshProUGUI _titleTmp;
    TextMeshProUGUI _classTmp;
    TextMeshProUGUI _statsTmp;
    string _currentUsername;

    // ── API publique ─────────────────────────────────────────────────────

    /// <summary>Ouvre le menu joueur pour le pseudo donné. Crée le singleton si besoin.</summary>
    public static void Open(string username)
    {
        if (string.IsNullOrEmpty(username)) return;
        EnsureInstance();
        Instance.OpenInternal(username);
    }

    public static void Close()
    {
        if (Instance == null) return;
        Instance.CloseInternal();
    }

    static void EnsureInstance()
    {
        if (Instance != null) return;
        var canvas = FindObjectOfType<Canvas>();
        if (canvas == null)
        {
            Debug.LogWarning("[PlayerContextMenu] Aucun Canvas — menu non instanciable.");
            return;
        }
        var go = new GameObject("PlayerContextMenu");
        go.transform.SetParent(canvas.transform, false);
        Instance = go.AddComponent<PlayerContextMenu>();
    }

    // ── Lifecycle ────────────────────────────────────────────────────────

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        BuildUI();
        if (_root != null) _root.SetActive(false);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ── Construction ─────────────────────────────────────────────────────

    void BuildUI()
    {
        _root = new GameObject("Popup", typeof(RectTransform));
        _root.transform.SetParent(transform, false);
        _rootRt = (RectTransform)_root.transform;
        _rootRt.sizeDelta = new Vector2(280f, 220f);
        _rootRt.anchorMin = _rootRt.anchorMax = new Vector2(0.5f, 0.5f);
        _rootRt.pivot = new Vector2(0.5f, 0.5f);
        _rootRt.anchoredPosition = Vector2.zero;

        _root.AddComponent<Image>().color = BgPanel;

        // Header
        var headerGo = UIChild(_root, "Header");
        var hRt = RT(headerGo);
        hRt.anchorMin = new Vector2(0f, 1f);
        hRt.anchorMax = new Vector2(1f, 1f);
        hRt.pivot = new Vector2(0.5f, 1f);
        hRt.sizeDelta = new Vector2(0f, 36f);
        hRt.anchoredPosition = Vector2.zero;
        headerGo.AddComponent<Image>().color = new Color(0.05f, 0.05f, 0.08f, 1f);

        var titleGo = UIChild(headerGo, "Title");
        var tRt = RT(titleGo);
        tRt.anchorMin = Vector2.zero; tRt.anchorMax = Vector2.one;
        tRt.offsetMin = new Vector2(12f, 0f);
        tRt.offsetMax = new Vector2(-32f, 0f);
        _titleTmp = titleGo.AddComponent<TextMeshProUGUI>();
        _titleTmp.fontSize = 14f;
        _titleTmp.color = AccentGold;
        _titleTmp.alignment = TextAlignmentOptions.Left;
        _titleTmp.fontStyle = FontStyles.Bold;
        _titleTmp.raycastTarget = false;
        OracleUIImportantFont.Apply(_titleTmp);

        // Bouton fermer (✕)
        var closeGo = UIChild(headerGo, "Close");
        var cRt = RT(closeGo);
        cRt.anchorMin = new Vector2(1f, 0f); cRt.anchorMax = new Vector2(1f, 1f);
        cRt.pivot = new Vector2(1f, 0.5f);
        cRt.sizeDelta = new Vector2(28f, -6f);
        cRt.anchoredPosition = new Vector2(-4f, 0f);
        var cImg = closeGo.AddComponent<Image>();
        cImg.color = BgRow;
        var cBtn = closeGo.AddComponent<Button>();
        cBtn.targetGraphic = cImg;
        cBtn.onClick.AddListener(CloseInternal);
        var cLblGo = UIChild(closeGo, "L");
        Stretch(RT(cLblGo));
        var cLbl = cLblGo.AddComponent<TextMeshProUGUI>();
        cLbl.text = "✕"; cLbl.fontSize = 12f; cLbl.color = TextWhite;
        cLbl.alignment = TextAlignmentOptions.Center; cLbl.raycastTarget = false;

        // Section infos
        var infoGo = UIChild(_root, "Info");
        var iRt = RT(infoGo);
        iRt.anchorMin = new Vector2(0f, 1f);
        iRt.anchorMax = new Vector2(1f, 1f);
        iRt.pivot = new Vector2(0.5f, 1f);
        iRt.sizeDelta = new Vector2(0f, 96f);
        iRt.anchoredPosition = new Vector2(0f, -36f);

        var classGo = UIChild(infoGo, "Class");
        var clRt = RT(classGo);
        clRt.anchorMin = new Vector2(0f, 1f); clRt.anchorMax = new Vector2(1f, 1f);
        clRt.pivot = new Vector2(0.5f, 1f);
        clRt.sizeDelta = new Vector2(0f, 24f);
        clRt.anchoredPosition = new Vector2(0f, -8f);
        _classTmp = classGo.AddComponent<TextMeshProUGUI>();
        _classTmp.fontSize = 11f;
        _classTmp.color = TextWhite;
        _classTmp.alignment = TextAlignmentOptions.Center;
        _classTmp.raycastTarget = false;
        OracleUIImportantFont.Apply(_classTmp);

        var statsGo = UIChild(infoGo, "Stats");
        var sRt = RT(statsGo);
        sRt.anchorMin = new Vector2(0f, 1f); sRt.anchorMax = new Vector2(1f, 1f);
        sRt.pivot = new Vector2(0.5f, 1f);
        sRt.sizeDelta = new Vector2(0f, 56f);
        sRt.anchoredPosition = new Vector2(0f, -36f);
        _statsTmp = statsGo.AddComponent<TextMeshProUGUI>();
        _statsTmp.fontSize = 10f;
        _statsTmp.color = TextDim;
        _statsTmp.alignment = TextAlignmentOptions.Center;
        _statsTmp.raycastTarget = false;
        OracleUIImportantFont.Apply(_statsTmp);

        // Boutons d'action
        BuildActionButton("MPBtn",       "Message privé",  new Vector2(0f, -148f), AccentGold, OnMPClicked);
        BuildActionButton("ChallengeBtn","Lancer un défi", new Vector2(0f, -184f), AccentGold, OnChallengeClicked);
    }

    void BuildActionButton(string name, string label, Vector2 anchoredPos, Color baseColor, Action onClick)
    {
        var go = UIChild(_root, name);
        var rt = RT(go);
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(-24f, 30f);
        rt.anchoredPosition = anchoredPos;

        var img = go.AddComponent<Image>();
        img.color = baseColor;
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        var cs = btn.colors;
        cs.highlightedColor = AccentGoldH;
        cs.pressedColor = new Color(baseColor.r * 0.7f, baseColor.g * 0.7f, baseColor.b * 0.7f, 1f);
        btn.colors = cs;
        btn.onClick.AddListener(() => onClick?.Invoke());

        var lblGo = UIChild(go, "L");
        Stretch(RT(lblGo));
        var lbl = lblGo.AddComponent<TextMeshProUGUI>();
        lbl.text = label;
        lbl.fontSize = 11f;
        lbl.color = new Color(0.10f, 0.07f, 0.03f, 1f);
        lbl.alignment = TextAlignmentOptions.Center;
        lbl.fontStyle = FontStyles.Bold;
        lbl.raycastTarget = false;
        OracleUIImportantFont.Apply(lbl);
    }

    // ── Open / Close ─────────────────────────────────────────────────────

    void OpenInternal(string username)
    {
        _currentUsername = username;
        if (_titleTmp != null) _titleTmp.text = username;

        // Résolution classe via CustomProperties Photon
        string className = "Classe : —";
        var player = ResolvePlayer(username);
        if (player != null && player.CustomProperties.TryGetValue("classId", out var raw))
        {
            try
            {
                var classId = (NymoraClassId)System.Convert.ToInt32(raw);
                var cls = HubManager.LoadClassById(classId);
                if (cls != null) className = $"Classe : {cls.displayName}";
            }
            catch { }
        }
        if (_classTmp != null) _classTmp.text = className;

        // Stats — MMR, rang et clan lus depuis CustomProperties Photon
        if (_statsTmp != null)
        {
            string mmrLine, levelLine, clanLine;

            if (player != null)
            {
                // MMR + rang
                int mmr = player.CustomProperties.TryGetValue("mmr", out var rawMmr)
                    ? System.Convert.ToInt32(rawMmr) : 1000;
                var rank = MMRRanker.GetRankFromMMR(mmr);
                mmrLine = $"MMR : {mmr} ({MMRRanker.GetRankDisplayName(rank)})";

                // Niveau : disponible uniquement pour le joueur local en V0
                // (la propagation de niveau vers les distants est reportée à V1)
                if (player.IsLocal && ClassProgressionManager.Instance != null
                    && HubManager.Instance?.SelectedClass != null)
                {
                    int level = ClassProgressionManager.Instance
                        .GetLevel(HubManager.Instance.SelectedClass.classId);
                    levelLine = $"Niveau : {level}";
                }
                else
                {
                    levelLine = "Niveau : —";
                }

                // Clan
                string clanTag  = player.CustomProperties.TryGetValue("clanTag",  out var rawTag)  ? rawTag  as string ?? "" : "";
                string clanName = player.CustomProperties.TryGetValue("clanName", out var rawName) ? rawName as string ?? "" : "";
                int clanLevel   = player.CustomProperties.TryGetValue("clanLevel", out var rawLvl)
                    ? System.Convert.ToInt32(rawLvl) : 0;

                clanLine = string.IsNullOrEmpty(clanTag)
                    ? "Clan : Aucun"
                    : $"Clan : [{clanTag}] {clanName} (Lvl {clanLevel})";
            }
            else
            {
                mmrLine   = "MMR : —";
                levelLine = "Niveau : —";
                clanLine  = "Clan : —";
            }

            _statsTmp.text = $"{mmrLine}\n{levelLine}\n{clanLine}";
        }

        if (_root != null)
        {
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
        }
    }

    void CloseInternal()
    {
        if (_root != null) _root.SetActive(false);
        _currentUsername = null;
    }

    // ── Actions ──────────────────────────────────────────────────────────

    void OnMPClicked()
    {
        if (string.IsNullOrEmpty(_currentUsername)) return;

        var hubChat = FindFloatingChatUI();
        if (hubChat != null)
        {
            hubChat.OpenPrivateChannel(_currentUsername);
        }
        else
        {
            // Fallback : émet un message Système pour avertir.
            ChatSystem.Instance?.EmitSystem($"Ouverture du canal privé avec {_currentUsername} (ChatUI Floating non trouvé).");
        }
        CloseInternal();
    }

    void OnChallengeClicked()
    {
        if (string.IsNullOrEmpty(_currentUsername)) return;

        if (ChallengeSystem.Instance == null)
        {
            ChatSystem.Instance?.EmitSystem("ChallengeSystem indisponible — défi non envoyé.");
            CloseInternal();
            return;
        }

        var player = ResolvePlayer(_currentUsername);
        if (player == null)
        {
            ChatSystem.Instance?.EmitSystem($"Joueur \"{_currentUsername}\" introuvable dans la room — défi non envoyé.");
            CloseInternal();
            return;
        }

        ChallengeSystem.Instance.SendChallenge(player.ActorNumber, _currentUsername);
        CloseInternal();
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    static Player ResolvePlayer(string username)
    {
        if (!PhotonNetwork.InRoom) return null;
        // Vérifie d'abord le joueur local
        var local = PhotonNetwork.LocalPlayer;
        if (local != null && string.Equals(local.NickName, username, StringComparison.OrdinalIgnoreCase))
            return local;
        foreach (var p in PhotonNetwork.PlayerListOthers)
        {
            if (p != null && string.Equals(p.NickName, username, StringComparison.OrdinalIgnoreCase))
                return p;
        }
        return null;
    }

    static ChatUI FindFloatingChatUI()
    {
        foreach (var c in FindObjectsOfType<ChatUI>())
        {
            if (c.mode == ChatUI.Mode.Floating) return c;
        }
        return null;
    }

    static GameObject UIChild(GameObject parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent.transform, false);
        return go;
    }
    static RectTransform RT(GameObject go) => (RectTransform)go.transform;
    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
