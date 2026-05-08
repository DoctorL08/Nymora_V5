using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Hashtable = ExitGames.Client.Photon.Hashtable;

/// <summary>
/// Phase 5.9 — Leaderboard Hub (modal plein-écran).
///
/// Liste les joueurs présents dans la room Photon courante (HUB_GLOBAL)
/// en lisant leurs CustomProperties. Pas de backend distant.
///
/// Onglets :
///   Global MMR | Soulrender | Ghostra | Necram | Nightseer | Colossar | Clans
///
/// Pattern : singleton lazy + BuildUI 100% en code, identique à PlayerContextMenu.
/// Se subscribe aux callbacks IInRoomCallbacks pour le refresh live.
/// </summary>
[DisallowMultipleComponent]
public class LeaderboardUI : MonoBehaviour, IInRoomCallbacks
{
    // ── Singleton ────────────────────────────────────────────────────────
    public static LeaderboardUI Instance { get; private set; }

    // ── Palette ──────────────────────────────────────────────────────────
    static readonly Color BgPanel         = new Color(0.08f, 0.08f, 0.12f, 0.96f);
    static readonly Color BgRow           = new Color(0.13f, 0.13f, 0.18f, 1f);
    static readonly Color BgRowHighlight  = new Color(0.20f, 0.18f, 0.10f, 1f);
    static readonly Color AccentGold      = new Color(0.788f, 0.659f, 0.298f, 1f);
    static readonly Color AccentGoldH     = new Color(0.88f, 0.75f, 0.38f, 1f);
    static readonly Color TabActiveText   = new Color(0.10f, 0.07f, 0.03f, 1f);
    static readonly Color TextWhite       = Color.white;
    static readonly Color TextDim         = new Color(0.65f, 0.65f, 0.70f, 1f);

    // ── Onglets ──────────────────────────────────────────────────────────
    enum Tab { Global, Soulrender, Ghostra, Necram, Nightseer, Colossar, Clans }

    // ── Refs UI internes ─────────────────────────────────────────────────
    GameObject        _root;           // overlay full-screen
    GameObject        _panel;          // panneau central 880x640
    GameObject        _rowContainer;   // parent des lignes dans le ScrollRect
    TextMeshProUGUI   _footerTmp;
    Button[]          _tabButtons;
    Image[]           _tabImages;
    TextMeshProUGUI[] _tabLabels;

    Tab _currentTab = Tab.Global;

    static readonly string[] TabNames = { "Global MMR", "Soulrender", "Ghostra", "Necram", "Nightseer", "Colossar", "Clans" };

    // ── API publique ─────────────────────────────────────────────────────

    /// <summary>Affiche le leaderboard (lazy-instancie si nécessaire).</summary>
    public static void Show()
    {
        EnsureInstance();
        if (Instance == null) return;
        Instance._root.SetActive(true);
        Instance._root.transform.SetAsLastSibling();
        Instance.Refresh();
    }

    /// <summary>Ferme le modal.</summary>
    public static void Hide()
    {
        if (Instance == null) return;
        Instance._root.SetActive(false);
    }

    // ── Lifecycle ────────────────────────────────────────────────────────

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        BuildUI();
        if (_root != null) _root.SetActive(false);
    }

    void OnEnable()
    {
        PhotonNetwork.AddCallbackTarget(this);
    }

    void OnDisable()
    {
        PhotonNetwork.RemoveCallbackTarget(this);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ── EnsureInstance ───────────────────────────────────────────────────

    static void EnsureInstance()
    {
        if (Instance != null) return;
        var canvas = FindObjectOfType<Canvas>();
        if (canvas == null)
        {
            Debug.LogWarning("[LeaderboardUI] Aucun Canvas — leaderboard non instanciable.");
            return;
        }
        var go = new GameObject("LeaderboardUI");
        go.transform.SetParent(canvas.transform, false);
        Instance = go.AddComponent<LeaderboardUI>();
    }

    // ── Construction UI ──────────────────────────────────────────────────

    void BuildUI()
    {
        // ── Overlay full-screen ──────────────────────────────────────────
        _root = new GameObject("LeaderboardOverlay", typeof(RectTransform));
        _root.transform.SetParent(transform, false);
        var rootRt = RT(_root);
        Stretch(rootRt);

        var overlayImg = _root.AddComponent<Image>();
        overlayImg.color = new Color(0f, 0f, 0f, 0.7f);
        overlayImg.raycastTarget = true;

        // Click outside → Hide
        var overlayBtn = _root.AddComponent<Button>();
        var overlayCs = overlayBtn.colors;
        overlayCs.normalColor = Color.white;
        overlayCs.highlightedColor = Color.white;
        overlayCs.pressedColor = Color.white;
        overlayCs.selectedColor = Color.white;
        overlayCs.fadeDuration = 0f;
        overlayBtn.colors = overlayCs;
        overlayBtn.targetGraphic = overlayImg;
        overlayBtn.onClick.AddListener(Hide);

        // ── Panel central 880×640 ────────────────────────────────────────
        _panel = UIChild(_root, "LeaderboardPanel");
        var panelRt = RT(_panel);
        panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
        panelRt.pivot = new Vector2(0.5f, 0.5f);
        panelRt.sizeDelta = new Vector2(880f, 640f);
        panelRt.anchoredPosition = Vector2.zero;

        var panelImg = _panel.AddComponent<Image>();
        panelImg.color = BgPanel;
        panelImg.raycastTarget = true; // Absorbe les clics sur le panel (empêche l'overlay de se fermer)

        // ── Header (56px) ────────────────────────────────────────────────
        var headerGo = UIChild(_panel, "Header");
        var headerRt = RT(headerGo);
        headerRt.anchorMin = new Vector2(0f, 1f);
        headerRt.anchorMax = new Vector2(1f, 1f);
        headerRt.pivot = new Vector2(0.5f, 1f);
        headerRt.sizeDelta = new Vector2(0f, 56f);
        headerRt.anchoredPosition = Vector2.zero;
        headerGo.AddComponent<Image>().color = new Color(0.05f, 0.05f, 0.08f, 1f);

        // Titre
        var titleGo = UIChild(headerGo, "Title");
        var titleRt = RT(titleGo);
        titleRt.anchorMin = Vector2.zero;
        titleRt.anchorMax = Vector2.one;
        titleRt.offsetMin = new Vector2(20f, 0f);
        titleRt.offsetMax = new Vector2(-56f, 0f);
        var titleTmp = titleGo.AddComponent<TextMeshProUGUI>();
        titleTmp.text = "CLASSEMENT";
        titleTmp.fontSize = 18f;
        titleTmp.color = AccentGold;
        titleTmp.fontStyle = FontStyles.Bold;
        titleTmp.alignment = TextAlignmentOptions.Left;
        titleTmp.raycastTarget = false;
        OracleUIImportantFont.Apply(titleTmp);

        // Bouton ✕
        var closeGo = UIChild(headerGo, "CloseBtn");
        var closeRt = RT(closeGo);
        closeRt.anchorMin = new Vector2(1f, 0f);
        closeRt.anchorMax = new Vector2(1f, 1f);
        closeRt.pivot = new Vector2(1f, 0.5f);
        closeRt.sizeDelta = new Vector2(32f, -10f);
        closeRt.anchoredPosition = new Vector2(-12f, 0f);
        var closeImg = closeGo.AddComponent<Image>();
        closeImg.color = BgRow;
        var closeBtn = closeGo.AddComponent<Button>();
        closeBtn.targetGraphic = closeImg;
        closeBtn.onClick.AddListener(Hide);
        var closeLblGo = UIChild(closeGo, "L");
        Stretch(RT(closeLblGo));
        var closeLbl = closeLblGo.AddComponent<TextMeshProUGUI>();
        closeLbl.text = "✕";
        closeLbl.fontSize = 14f;
        closeLbl.color = TextWhite;
        closeLbl.alignment = TextAlignmentOptions.Center;
        closeLbl.raycastTarget = false;

        // ── Barre d'onglets (44px) ────────────────────────────────────────
        var tabBarGo = UIChild(_panel, "TabBar");
        var tabBarRt = RT(tabBarGo);
        tabBarRt.anchorMin = new Vector2(0f, 1f);
        tabBarRt.anchorMax = new Vector2(1f, 1f);
        tabBarRt.pivot = new Vector2(0.5f, 1f);
        tabBarRt.sizeDelta = new Vector2(0f, 44f);
        tabBarRt.anchoredPosition = new Vector2(0f, -56f);
        tabBarGo.AddComponent<Image>().color = new Color(0.06f, 0.06f, 0.09f, 1f);

        var tabHlg = tabBarGo.AddComponent<HorizontalLayoutGroup>();
        tabHlg.childForceExpandWidth = true;
        tabHlg.childForceExpandHeight = true;
        tabHlg.spacing = 2f;
        tabHlg.padding = new RectOffset(4, 4, 4, 4);

        int tabCount = TabNames.Length;
        _tabButtons = new Button[tabCount];
        _tabImages  = new Image[tabCount];
        _tabLabels  = new TextMeshProUGUI[tabCount];

        for (int i = 0; i < tabCount; i++)
        {
            int tabIndex = i; // capture pour closure
            var tabGo = UIChild(tabBarGo, "Tab_" + TabNames[i]);
            var tabImg = tabGo.AddComponent<Image>();
            tabImg.color = BgRow;
            var tabBtn = tabGo.AddComponent<Button>();
            tabBtn.targetGraphic = tabImg;
            tabBtn.onClick.AddListener(() => OnTabClicked((Tab)tabIndex));

            var tabLblGo = UIChild(tabGo, "L");
            Stretch(RT(tabLblGo));
            var tabLbl = tabLblGo.AddComponent<TextMeshProUGUI>();
            tabLbl.text = TabNames[i];
            tabLbl.fontSize = 11f;
            tabLbl.color = TextDim;
            tabLbl.alignment = TextAlignmentOptions.Center;
            tabLbl.fontStyle = FontStyles.Bold;
            tabLbl.raycastTarget = false;
            OracleUIImportantFont.Apply(tabLbl);

            _tabButtons[i] = tabBtn;
            _tabImages[i]  = tabImg;
            _tabLabels[i]  = tabLbl;
        }

        // ── Footer (28px) ─────────────────────────────────────────────────
        var footerGo = UIChild(_panel, "Footer");
        var footerRt = RT(footerGo);
        footerRt.anchorMin = new Vector2(0f, 0f);
        footerRt.anchorMax = new Vector2(1f, 0f);
        footerRt.pivot = new Vector2(0.5f, 0f);
        footerRt.sizeDelta = new Vector2(0f, 28f);
        footerRt.anchoredPosition = Vector2.zero;
        footerGo.AddComponent<Image>().color = new Color(0.05f, 0.05f, 0.08f, 1f);

        var footerLblGo = UIChild(footerGo, "FooterLbl");
        Stretch(RT(footerLblGo));
        _footerTmp = footerLblGo.AddComponent<TextMeshProUGUI>();
        _footerTmp.fontSize = 11f;
        _footerTmp.color = TextDim;
        _footerTmp.alignment = TextAlignmentOptions.Center;
        _footerTmp.raycastTarget = false;

        // ── Colonnes header (28px) ─────────────────────────────────────────
        float colHeaderTop = -56f - 44f;
        var colHdrGo = UIChild(_panel, "ColHeader");
        var colHdrRt = RT(colHdrGo);
        colHdrRt.anchorMin = new Vector2(0f, 1f);
        colHdrRt.anchorMax = new Vector2(1f, 1f);
        colHdrRt.pivot = new Vector2(0.5f, 1f);
        colHdrRt.sizeDelta = new Vector2(0f, 28f);
        colHdrRt.anchoredPosition = new Vector2(0f, colHeaderTop);
        colHdrGo.AddComponent<Image>().color = new Color(0.07f, 0.07f, 0.10f, 1f);

        BuildColHeaderRow(colHdrGo);

        // ── ScrollView body ──────────────────────────────────────────────
        // Top = 56 (header) + 44 (tabs) + 28 (col header) = 128px
        // Bottom = 28 (footer)
        var scrollGo = UIChild(_panel, "ScrollView");
        var scrollRt = RT(scrollGo);
        scrollRt.anchorMin = new Vector2(0f, 0f);
        scrollRt.anchorMax = new Vector2(1f, 1f);
        scrollRt.offsetMin = new Vector2(0f, 28f);   // footer height
        scrollRt.offsetMax = new Vector2(0f, -(56f + 44f + 28f)); // header+tabs+colhdr

        var scrollRect = scrollGo.AddComponent<ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.scrollSensitivity = 30f;

        // Viewport
        var viewportGo = UIChild(scrollGo, "Viewport");
        Stretch(RT(viewportGo));
        viewportGo.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0f); // transparent mask
        var mask = viewportGo.AddComponent<Mask>();
        mask.showMaskGraphic = false;
        scrollRect.viewport = RT(viewportGo);

        // Content
        var contentGo = UIChild(viewportGo, "Content");
        var contentRt = RT(contentGo);
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.sizeDelta = new Vector2(0f, 0f);
        contentRt.anchoredPosition = Vector2.zero;

        var vlg = contentGo.AddComponent<VerticalLayoutGroup>();
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        vlg.spacing = 2f;
        vlg.padding = new RectOffset(4, 4, 4, 4);

        var csf = contentGo.AddComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scrollRect.content = contentRt;
        _rowContainer = contentGo;

        // Applique l'onglet actif initial
        RefreshTabVisuals();
    }

    void BuildColHeaderRow(GameObject parent)
    {
        var hlg = parent.AddComponent<HorizontalLayoutGroup>();
        hlg.childForceExpandHeight = true;
        hlg.spacing = 0f;
        hlg.padding = new RectOffset(8, 8, 0, 0);

        BuildColCell(parent, "#",      50f,  TextAlignmentOptions.Center);
        BuildColCell(parent, "Pseudo", 260f, TextAlignmentOptions.Left);
        BuildColCell(parent, "Rang",   120f, TextAlignmentOptions.Left);
        BuildColCell(parent, "Classe", 140f, TextAlignmentOptions.Left);
        BuildColCell(parent, "MMR",     80f, TextAlignmentOptions.Right);
        BuildColCell(parent, "V/D",     80f, TextAlignmentOptions.Right);
    }

    void BuildColCell(GameObject parent, string text, float preferredWidth, TextAlignmentOptions align)
    {
        var go = UIChild(parent, "Col_" + text);
        var le = go.AddComponent<LayoutElement>();
        le.preferredWidth = preferredWidth;
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = 11f;
        tmp.color = TextDim;
        tmp.alignment = align;
        tmp.fontStyle = FontStyles.Bold;
        tmp.raycastTarget = false;
    }

    // ── Refresh ──────────────────────────────────────────────────────────

    void Refresh()
    {
        ClearRows();

        if (!PhotonNetwork.InRoom)
        {
            SpawnMessageRow("Vous devez être en ligne pour voir le classement.");
            UpdateFooter(0);
            return;
        }

        var players = PhotonNetwork.PlayerList;
        if (players == null || players.Length == 0)
        {
            SpawnMessageRow("Aucun joueur en ligne.");
            UpdateFooter(0);
            return;
        }

        UpdateFooter(players.Length);

        if (_currentTab == Tab.Clans)
        {
            BuildClansTab(players);
        }
        else
        {
            BuildPlayersTab(players);
        }
    }

    // ── Tab joueurs ──────────────────────────────────────────────────────

    void BuildPlayersTab(Player[] players)
    {
        // Filtrage selon l'onglet
        var filtered = new List<Player>();
        foreach (var p in players)
        {
            if (p == null) continue;
            if (_currentTab == Tab.Global)
            {
                filtered.Add(p);
            }
            else
            {
                NymoraClassId tabClass = TabToClassId(_currentTab);
                int classId = GetIntProp(p, "classId", -1);
                if (classId >= 0 && (NymoraClassId)classId == tabClass)
                    filtered.Add(p);
            }
        }

        if (filtered.Count == 0)
        {
            SpawnMessageRow("Aucun joueur dans cet onglet.");
            return;
        }

        // Tri MMR descending
        filtered.Sort((a, b) =>
        {
            int mmrA = GetIntProp(a, "mmr", 1000);
            int mmrB = GetIntProp(b, "mmr", 1000);
            return mmrB.CompareTo(mmrA);
        });

        for (int i = 0; i < filtered.Count; i++)
        {
            SpawnPlayerRow(i + 1, filtered[i]);
        }
    }

    // ── Tab Clans ────────────────────────────────────────────────────────

    void BuildClansTab(Player[] players)
    {
        // Agrégation : clanTag → (level, memberCount)
        var clans = new Dictionary<string, (int level, string name, int members)>();

        foreach (var p in players)
        {
            if (p == null) continue;
            string tag = GetStringProp(p, "clanTag", "");
            if (string.IsNullOrEmpty(tag)) continue;

            string clanName = GetStringProp(p, "clanName", tag);
            int clanLevel   = GetIntProp(p, "clanLevel", 0);

            if (clans.TryGetValue(tag, out var existing))
            {
                clans[tag] = (existing.level, existing.name, existing.members + 1);
            }
            else
            {
                clans[tag] = (clanLevel, clanName, 1);
            }
        }

        if (clans.Count == 0)
        {
            SpawnMessageRow("Aucun clan représenté en ligne.");
            return;
        }

        // Tri : clanLevel desc, puis tag asc
        var sorted = new List<(string tag, int level, string name, int members)>();
        foreach (var kv in clans)
            sorted.Add((kv.Key, kv.Value.level, kv.Value.name, kv.Value.members));

        sorted.Sort((a, b) =>
        {
            int cmp = b.level.CompareTo(a.level);
            if (cmp != 0) return cmp;
            return string.Compare(a.tag, b.tag, System.StringComparison.OrdinalIgnoreCase);
        });

        for (int i = 0; i < sorted.Count; i++)
        {
            var entry = sorted[i];
            SpawnClanRow(i + 1, entry.tag, entry.name, entry.level, entry.members);
        }
    }

    // ── Spawn lignes ─────────────────────────────────────────────────────

    void SpawnPlayerRow(int position, Player player)
    {
        bool isLocal = player.IsLocal;

        var rowGo = UIChild(_rowContainer, "Row_" + player.NickName);
        var rowLe = rowGo.AddComponent<LayoutElement>();
        rowLe.preferredHeight = 36f;
        rowLe.minHeight = 36f;

        var rowImg = rowGo.AddComponent<Image>();
        rowImg.color = isLocal ? BgRowHighlight : BgRow;

        if (isLocal)
        {
            // Bordure AccentGold via Outline (simple, sans dépendance)
            var outline = rowGo.AddComponent<Outline>();
            outline.effectColor = AccentGold;
            outline.effectDistance = new Vector2(1.5f, 1.5f);
        }

        // Click → PlayerContextMenu.Open
        var rowBtn = rowGo.AddComponent<Button>();
        rowBtn.targetGraphic = rowImg;
        var cs = rowBtn.colors;
        cs.highlightedColor = new Color(rowImg.color.r + 0.08f, rowImg.color.g + 0.08f, rowImg.color.b + 0.08f, 1f);
        cs.pressedColor = new Color(rowImg.color.r * 0.8f, rowImg.color.g * 0.8f, rowImg.color.b * 0.8f, 1f);
        rowBtn.colors = cs;
        string nick = player.NickName;
        rowBtn.onClick.AddListener(() => PlayerContextMenu.Open(nick));

        var hlg = rowGo.AddComponent<HorizontalLayoutGroup>();
        hlg.childForceExpandHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.spacing = 0f;
        hlg.padding = new RectOffset(8, 8, 0, 0);

        // Résolution des données
        int mmr       = GetIntProp(player, "mmr", 1000);
        int wins      = GetIntProp(player, "wins", 0);
        int total     = GetIntProp(player, "totalGames", 0);
        int defeats   = Mathf.Max(0, total - wins);
        string clanTag = GetStringProp(player, "clanTag", "");
        string pseudo = string.IsNullOrEmpty(clanTag) ? player.NickName : $"[{clanTag}] {player.NickName}";

        MMRRank rank     = MMRRanker.GetRankFromMMR(mmr);
        string rankName  = MMRRanker.GetRankDisplayName(rank);
        Color rankColor  = MMRRanker.GetRankColor(rank);

        // Classe
        string className = "—";
        int classIdRaw = GetIntProp(player, "classId", -1);
        if (classIdRaw >= 0)
        {
            try
            {
                var cls = HubManager.LoadClassById((NymoraClassId)classIdRaw);
                if (cls != null) className = cls.displayName;
            }
            catch { }
        }

        // Colonnes
        AddRowCell(rowGo, position.ToString(),  50f,  TextAlignmentOptions.Center, TextDim,    10f);
        AddRowCell(rowGo, pseudo,               260f, TextAlignmentOptions.Left,   isLocal ? AccentGold : TextWhite, 11f);
        var rankCell = AddRowCell(rowGo, rankName, 120f, TextAlignmentOptions.Left, rankColor, 11f);
        AddRowCell(rowGo, className,            140f, TextAlignmentOptions.Left,   TextDim,    11f);
        AddRowCell(rowGo, mmr.ToString(),        80f, TextAlignmentOptions.Right,  TextWhite,  11f);
        AddRowCell(rowGo, $"{wins}/{defeats}",   80f, TextAlignmentOptions.Right,  TextDim,    11f);
    }

    void SpawnClanRow(int position, string tag, string clanName, int level, int memberCount)
    {
        var rowGo = UIChild(_rowContainer, "ClanRow_" + tag);
        var rowLe = rowGo.AddComponent<LayoutElement>();
        rowLe.preferredHeight = 36f;
        rowLe.minHeight = 36f;

        var rowImg = rowGo.AddComponent<Image>();
        rowImg.color = BgRow;

        // Click → log placeholder
        var rowBtn = rowGo.AddComponent<Button>();
        rowBtn.targetGraphic = rowImg;
        rowBtn.onClick.AddListener(() =>
        {
            Debug.Log($"[LeaderboardUI] Clan sélectionné : [{tag}] {clanName} — Lvl {level} — {memberCount} membre(s)");
        });

        var hlg = rowGo.AddComponent<HorizontalLayoutGroup>();
        hlg.childForceExpandHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.spacing = 0f;
        hlg.padding = new RectOffset(8, 8, 0, 0);

        string displayName = string.IsNullOrEmpty(clanName) || clanName == tag
            ? $"[{tag}]"
            : $"[{tag}] {clanName}";

        AddRowCell(rowGo, position.ToString(),          50f,  TextAlignmentOptions.Center, TextDim,   10f);
        AddRowCell(rowGo, displayName,                  300f, TextAlignmentOptions.Left,   AccentGold, 12f);
        AddRowCell(rowGo, $"Lvl {level}",               120f, TextAlignmentOptions.Center, TextWhite,  11f);
        AddRowCell(rowGo, $"Membres : {memberCount}",   200f, TextAlignmentOptions.Left,   TextDim,    11f);
    }

    void SpawnMessageRow(string message)
    {
        var rowGo = UIChild(_rowContainer, "MsgRow");
        var rowLe = rowGo.AddComponent<LayoutElement>();
        rowLe.preferredHeight = 60f;
        rowLe.minHeight = 60f;

        var rowRt = RT(rowGo);
        var tmp = rowGo.AddComponent<TextMeshProUGUI>();
        tmp.text = message;
        tmp.fontSize = 13f;
        tmp.color = TextDim;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontStyle = FontStyles.Italic;
        tmp.raycastTarget = false;
    }

    // ── Helpers ligne ────────────────────────────────────────────────────

    TextMeshProUGUI AddRowCell(GameObject row, string text, float width, TextAlignmentOptions align, Color color, float fontSize)
    {
        var cellGo = UIChild(row, "Cell");
        var le = cellGo.AddComponent<LayoutElement>();
        le.preferredWidth = width;

        var tmp = cellGo.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = align;
        tmp.raycastTarget = false;
        return tmp;
    }

    void ClearRows()
    {
        if (_rowContainer == null) return;
        for (int i = _rowContainer.transform.childCount - 1; i >= 0; i--)
            Destroy(_rowContainer.transform.GetChild(i).gameObject);
    }

    void UpdateFooter(int playerCount)
    {
        if (_footerTmp == null) return;
        _footerTmp.text = $"<i>{playerCount} joueur(s) en ligne — actualisation auto</i>";
    }

    // ── Onglets ──────────────────────────────────────────────────────────

    void OnTabClicked(Tab tab)
    {
        _currentTab = tab;
        RefreshTabVisuals();
        Refresh();
    }

    void RefreshTabVisuals()
    {
        for (int i = 0; i < _tabImages.Length; i++)
        {
            bool active = (i == (int)_currentTab);
            if (_tabImages[i] != null)  _tabImages[i].color  = active ? AccentGold : BgRow;
            if (_tabLabels[i] != null)  _tabLabels[i].color  = active ? TabActiveText : TextDim;
        }
    }

    // ── IInRoomCallbacks ─────────────────────────────────────────────────

    public void OnPlayerEnteredRoom(Player newPlayer)
    {
        if (_root != null && _root.activeSelf) Refresh();
    }

    public void OnPlayerLeftRoom(Player otherPlayer)
    {
        if (_root != null && _root.activeSelf) Refresh();
    }

    public void OnPlayerPropertiesUpdate(Player targetPlayer, Hashtable changedProps)
    {
        if (_root != null && _root.activeSelf) Refresh();
    }

    public void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
    {
        // Non requis — pas de données de room à afficher
    }

    public void OnMasterClientSwitched(Player newMasterClient)
    {
        // Non requis
    }

    // ── Helpers statiques ────────────────────────────────────────────────

    static int GetIntProp(Player p, string key, int defaultValue)
    {
        if (p?.CustomProperties == null) return defaultValue;
        if (!p.CustomProperties.TryGetValue(key, out var raw)) return defaultValue;
        try { return System.Convert.ToInt32(raw); }
        catch { return defaultValue; }
    }

    static string GetStringProp(Player p, string key, string defaultValue)
    {
        if (p?.CustomProperties == null) return defaultValue;
        if (!p.CustomProperties.TryGetValue(key, out var raw)) return defaultValue;
        return raw as string ?? defaultValue;
    }

    static NymoraClassId TabToClassId(Tab tab)
    {
        switch (tab)
        {
            case Tab.Soulrender: return NymoraClassId.Soulrender;
            case Tab.Ghostra:    return NymoraClassId.Ghostra;
            case Tab.Necram:     return NymoraClassId.Necram;
            case Tab.Nightseer:  return NymoraClassId.Nightseer;
            case Tab.Colossar:   return NymoraClassId.Colossar;
            default:             return NymoraClassId.Ghostra;
        }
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
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
