using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Phase 5.7 — Panneau de chat unifié à 5 onglets (Global / Privé / Combat / Clan / Système).
///
/// Construit son UI 100% en code (pas de prefab), pattern identique à CombatChatUI legacy.
/// Deux modes :
///   - Floating : utilise DraggableWindow (drag + resize + collapse + opacité), Hub.
///   - Fixed    : panneau ancré bas-gauche, taille fixe, sans drag, en combat.
///
/// S'abonne à ChatSystem.OnMessageReceived pour rafraîchir la vue active et badges unread.
/// Pseudo cliquable via TMP &lt;link&gt; → placeholder console (5.8 ouvrira le menu joueur).
/// </summary>
[DisallowMultipleComponent]
public class ChatUI : MonoBehaviour
{
    public enum Mode { Floating, Fixed }

    public Mode mode = Mode.Floating;
    public Vector2 floatingDefaultSize = new Vector2(360f, 260f);
    public Vector2 fixedSize = new Vector2(310f, 200f);
    public Vector2 floatingDefaultPos = new Vector2(12f, 12f);
    public Vector2 fixedPos = new Vector2(12f, 160f);
    public bool showTimestamps = false;
    public int maxCommandHistory = 30;

    // ── Palette ───────────────────────────────────────────────────────────
    static readonly Color BgPanel    = new Color(0.05f, 0.05f, 0.08f, 0.85f);
    static readonly Color BgHeader   = new Color(0.10f, 0.10f, 0.14f, 0.98f);
    static readonly Color BgInputRow = new Color(0.08f, 0.08f, 0.12f, 1.00f);
    static readonly Color BgField    = new Color(0.14f, 0.14f, 0.18f, 1.00f);
    static readonly Color AccentGold = new Color(0.788f, 0.659f, 0.298f, 1f);
    static readonly Color TabIdle    = new Color(0.18f, 0.18f, 0.22f, 1f);
    static readonly Color LogColor   = new Color(0.78f, 0.78f, 0.78f, 1f);
    static readonly Color SystemColor = new Color(0.95f, 0.78f, 0.32f, 1f);
    static readonly Color ChatSelf   = new Color(0.90f, 0.85f, 0.50f, 1f);
    static readonly Color ChatOther  = Color.white;
    static readonly Color Placeholder = new Color(0.42f, 0.42f, 0.45f, 1f);

    // ── Constantes layout ─────────────────────────────────────────────────
    const float HEADER_H = 24f;
    const float TAB_BAR_H = 22f;
    const float SUB_TAB_H = 18f;
    const float INPUT_H = 28f;
    const float RESIZE_GRIP = 14f;
    const float PAD = 4f;
    const float BTN_W = 56f;

    // ── Refs runtime ──────────────────────────────────────────────────────
    GameObject _root;
    RectTransform _rootRt;
    Image _bgImage;
    DraggableWindow _window;
    RectTransform _contentArea;
    RectTransform _tabBar;
    RectTransform _subTabBar;
    GameObject _subTabBarRowGo;
    RectTransform _scrollContent;
    ScrollRect _scroll;
    TMP_InputField _input;
    TMP_Text _placeholderTmp;
    GameObject _opacityPopup;
    Slider _opacitySlider;

    readonly Dictionary<ChatChannelType, Button> _tabButtons = new Dictionary<ChatChannelType, Button>();
    readonly Dictionary<ChatChannelType, TMP_Text> _tabLabels = new Dictionary<ChatChannelType, TMP_Text>();
    readonly Dictionary<string, Button> _subTabButtons = new Dictionary<string, Button>();
    readonly Dictionary<string, TMP_Text> _subTabLabels = new Dictionary<string, TMP_Text>();

    readonly List<GameObject> _displayedMessages = new List<GameObject>();
    readonly List<string> _commandHistory = new List<string>();
    int _commandHistoryIndex = -1;

    ChatChannelType _activeTab = ChatChannelType.Global;
    string _activePartner = null;

    // ── Lifecycle ────────────────────────────────────────────────────────

    /// <summary>
    /// Définit le mode AVANT que le GameObject soit actif (Awake construit l'UI selon mode).
    /// Pattern bootstrap recommandé : `go.SetActive(false); AddComponent; mode=...; go.SetActive(true);`
    /// </summary>
    public void Initialize(Mode m)
    {
        mode = m;
        // Rien à faire de plus : Awake construit l'UI quand le GO devient actif.
        // Cas dégénéré : si BuildUI a déjà tourné (GO actif au moment du AddComponent),
        // on ne reconstruit pas — le bootstrap doit utiliser SetActive(false) avant AddComponent.
    }

    void Awake()
    {
        if (_root == null) BuildUI();
    }

    void OnEnable()
    {
        ChatSystem.OnMessageReceived         += HandleMessageReceived;
        ChatSystem.OnUnreadCountIncremented  += HandleUnreadIncremented;
        ChatSystem.OnChannelMarkedRead       += HandleChannelMarkedRead;
        ChatSystem.OnPrivateChannelOpened    += HandlePrivateChannelOpened;
    }

    void OnDisable()
    {
        ChatSystem.OnMessageReceived         -= HandleMessageReceived;
        ChatSystem.OnUnreadCountIncremented  -= HandleUnreadIncremented;
        ChatSystem.OnChannelMarkedRead       -= HandleChannelMarkedRead;
        ChatSystem.OnPrivateChannelOpened    -= HandlePrivateChannelOpened;
    }

    void OnDestroy()
    {
        if (_root != null) Destroy(_root);
    }

    void Update()
    {
        if (_input != null && _input.isFocused)
        {
            if (Input.GetKeyDown(KeyCode.UpArrow))   NavigateHistory(-1);
            if (Input.GetKeyDown(KeyCode.DownArrow)) NavigateHistory(+1);
        }
    }

    // ── Construction UI ──────────────────────────────────────────────────

    void BuildUI()
    {
        Canvas canvas = FindObjectOfType<Canvas>();
        if (canvas == null)
        {
            Debug.LogWarning("[ChatUI] Aucun Canvas — UI non construite.");
            return;
        }

        _root = new GameObject("ChatPanel", typeof(RectTransform));
        _root.transform.SetParent(canvas.transform, false);
        _rootRt = (RectTransform)_root.transform;
        _rootRt.anchorMin = _rootRt.anchorMax = Vector2.zero;
        _rootRt.pivot = Vector2.zero;

        bool isFloating = mode == Mode.Floating;
        _rootRt.sizeDelta = isFloating ? floatingDefaultSize : fixedSize;
        _rootRt.anchoredPosition = isFloating ? floatingDefaultPos : fixedPos;

        _bgImage = _root.AddComponent<Image>();
        _bgImage.color = BgPanel;

        BuildHeader();
        BuildTabBar();
        BuildSubTabBar();
        BuildScrollArea();
        BuildInputRow();

        if (isFloating)
        {
            BuildResizeGrip();
            _window = _root.AddComponent<DraggableWindow>();
            _window.windowKey = "ChatHub";
            _window.draggable = true;
            _window.resizable = true;
            _window.collapsible = true;
            _window.minSize = new Vector2(280f, 160f);
            _window.maxSize = new Vector2(560f, 460f);
            _window.headerArea = _headerRt;
            _window.resizeGripArea = _gripRt;
            _window.contentArea = _contentArea;
            _window.backgroundImage = _bgImage;
            _window.AttachDragHandlers();
            _window.RestoreFromPrefs();
            _window.OnCollapsedChanged += OnCollapsedChanged;
        }

        SelectTab(ChatChannelType.Global);
    }

    RectTransform _headerRt;
    RectTransform _gripRt;

    void BuildHeader()
    {
        var go = UIChild(_root, "Header");
        _headerRt = RT(go);
        _headerRt.anchorMin = new Vector2(0f, 1f);
        _headerRt.anchorMax = new Vector2(1f, 1f);
        _headerRt.pivot = new Vector2(0.5f, 1f);
        _headerRt.sizeDelta = new Vector2(0f, HEADER_H);
        _headerRt.anchoredPosition = Vector2.zero;
        go.AddComponent<Image>().color = BgHeader;

        // Titre
        var titleGo = UIChild(go, "Title");
        var tRt = RT(titleGo);
        tRt.anchorMin = new Vector2(0f, 0f);
        tRt.anchorMax = new Vector2(1f, 1f);
        tRt.offsetMin = new Vector2(8f, 0f);
        tRt.offsetMax = new Vector2(-90f, 0f);
        var titleTmp = titleGo.AddComponent<TextMeshProUGUI>();
        titleTmp.text = mode == Mode.Floating ? "Chat — glisser" : "Chat";
        titleTmp.fontSize = 10f;
        titleTmp.color = AccentGold;
        titleTmp.alignment = TextAlignmentOptions.Left;
        titleTmp.raycastTarget = false;
        OracleUIImportantFont.Apply(titleTmp);

        // Boutons header (timestamp / opacité / collapse) — uniquement Floating
        if (mode == Mode.Floating)
        {
            BuildHeaderButton(go, "TimestampBtn", "◷", new Vector2(-66f, -2f), ToggleTimestamps);
            BuildHeaderButton(go, "OpacityBtn", "⚙", new Vector2(-44f, -2f), ToggleOpacityPopup);
            BuildHeaderButton(go, "CollapseBtn", "▾", new Vector2(-22f, -2f), () => _window?.ToggleCollapsed());
        }
    }

    void BuildHeaderButton(GameObject parent, string name, string label, Vector2 anchoredPos, Action onClick)
    {
        var go = UIChild(parent, name);
        var rt = RT(go);
        rt.anchorMin = new Vector2(1f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.sizeDelta = new Vector2(20f, 20f);
        rt.anchoredPosition = anchoredPos;
        var img = go.AddComponent<Image>();
        img.color = TabIdle;
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(() => onClick?.Invoke());

        var lblGo = UIChild(go, "L");
        Stretch(RT(lblGo));
        var tmp = lblGo.AddComponent<TextMeshProUGUI>();
        tmp.text = label;
        tmp.fontSize = 11f;
        tmp.color = AccentGold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;
    }

    void BuildTabBar()
    {
        var go = UIChild(_root, "TabBar");
        _tabBar = RT(go);
        _tabBar.anchorMin = new Vector2(0f, 1f);
        _tabBar.anchorMax = new Vector2(1f, 1f);
        _tabBar.pivot = new Vector2(0.5f, 1f);
        _tabBar.sizeDelta = new Vector2(0f, TAB_BAR_H);
        _tabBar.anchoredPosition = new Vector2(0f, -HEADER_H);
        go.AddComponent<Image>().color = BgInputRow;

        BuildTab(ChatChannelType.Global,         "Global",   0);
        BuildTab(ChatChannelType.PrivateMessage, "Privé",    1);
        BuildTab(ChatChannelType.Combat,         "Combat",   2);
        BuildTab(ChatChannelType.Clan,           "Clan",     3);
        BuildTab(ChatChannelType.System,         "Système",  4);
    }

    void BuildTab(ChatChannelType type, string label, int index)
    {
        const int N = 5;
        var go = UIChild(_tabBar.gameObject, $"Tab_{type}");
        var rt = RT(go);
        rt.anchorMin = new Vector2((float)index / N, 0f);
        rt.anchorMax = new Vector2((float)(index + 1) / N, 1f);
        rt.offsetMin = new Vector2(2f, 2f);
        rt.offsetMax = new Vector2(-2f, -2f);

        var img = go.AddComponent<Image>();
        img.color = TabIdle;
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(() => SelectTab(type));
        _tabButtons[type] = btn;

        var lblGo = UIChild(go, "L");
        Stretch(RT(lblGo));
        var tmp = lblGo.AddComponent<TextMeshProUGUI>();
        tmp.text = label;
        tmp.fontSize = 9.5f;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;
        OracleUIImportantFont.Apply(tmp);
        _tabLabels[type] = tmp;
    }

    void BuildSubTabBar()
    {
        _subTabBarRowGo = UIChild(_root, "SubTabBar");
        _subTabBar = RT(_subTabBarRowGo);
        _subTabBar.anchorMin = new Vector2(0f, 1f);
        _subTabBar.anchorMax = new Vector2(1f, 1f);
        _subTabBar.pivot = new Vector2(0.5f, 1f);
        _subTabBar.sizeDelta = new Vector2(0f, SUB_TAB_H);
        _subTabBar.anchoredPosition = new Vector2(0f, -(HEADER_H + TAB_BAR_H));
        _subTabBarRowGo.AddComponent<Image>().color = new Color(0.08f, 0.08f, 0.10f, 1f);
        _subTabBarRowGo.SetActive(false); // visible uniquement quand onglet Privé
    }

    void BuildScrollArea()
    {
        // Contenu principal (scroll + input) : encadré pour pouvoir le masquer en collapsed
        var contentGo = UIChild(_root, "Content");
        _contentArea = RT(contentGo);
        _contentArea.anchorMin = Vector2.zero;
        _contentArea.anchorMax = Vector2.one;
        _contentArea.offsetMin = Vector2.zero;
        _contentArea.offsetMax = new Vector2(0f, -(HEADER_H + TAB_BAR_H));

        var scrollGo = UIChild(contentGo, "Scroll");
        var scrollRt = RT(scrollGo);
        scrollRt.anchorMin = Vector2.zero;
        scrollRt.anchorMax = Vector2.one;
        scrollRt.offsetMin = new Vector2(0f, INPUT_H);
        scrollRt.offsetMax = new Vector2(0f, -SUB_TAB_H);

        _scroll = scrollGo.AddComponent<ScrollRect>();
        _scroll.horizontal = false;
        _scroll.vertical = true;
        _scroll.movementType = ScrollRect.MovementType.Clamped;
        _scroll.scrollSensitivity = 20f;
        _scroll.verticalScrollbar = null;

        var vpGo = UIChild(scrollGo, "Viewport");
        var vpRt = RT(vpGo);
        vpRt.anchorMin = Vector2.zero;
        vpRt.anchorMax = Vector2.one;
        vpRt.offsetMin = vpRt.offsetMax = Vector2.zero;
        vpGo.AddComponent<RectMask2D>();
        _scroll.viewport = vpRt;

        var contentInnerGo = UIChild(vpGo, "ScrollContent");
        _scrollContent = RT(contentInnerGo);
        _scrollContent.anchorMin = new Vector2(0f, 1f);
        _scrollContent.anchorMax = new Vector2(1f, 1f);
        _scrollContent.pivot = new Vector2(0.5f, 1f);
        _scrollContent.sizeDelta = Vector2.zero;
        _scrollContent.anchoredPosition = Vector2.zero;

        var vlg = contentInnerGo.AddComponent<VerticalLayoutGroup>();
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;
        vlg.spacing = 2f;
        vlg.padding = new RectOffset(6, 6, 4, 4);

        contentInnerGo.AddComponent<ContentSizeFitter>().verticalFit =
            ContentSizeFitter.FitMode.PreferredSize;

        _scroll.content = _scrollContent;
    }

    void BuildInputRow()
    {
        var rowGo = UIChild(_contentArea.gameObject, "InputRow");
        var rt = RT(rowGo);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = Vector2.zero;
        rt.sizeDelta = new Vector2(0f, INPUT_H);
        rt.anchoredPosition = Vector2.zero;
        rowGo.AddComponent<Image>().color = BgInputRow;

        var fieldGo = UIChild(rowGo, "Field");
        var fRt = RT(fieldGo);
        fRt.anchorMin = Vector2.zero;
        fRt.anchorMax = Vector2.one;
        fRt.offsetMin = new Vector2(PAD, 3f);
        fRt.offsetMax = new Vector2(-(BTN_W + PAD + 2f), -3f);
        fieldGo.AddComponent<Image>().color = BgField;

        _input = fieldGo.AddComponent<TMP_InputField>();
        _input.lineType = TMP_InputField.LineType.SingleLine;

        var taGo = UIChild(fieldGo, "TextArea");
        var taRt = RT(taGo);
        taRt.anchorMin = Vector2.zero;
        taRt.anchorMax = Vector2.one;
        taRt.offsetMin = new Vector2(5f, 1f);
        taRt.offsetMax = new Vector2(-5f, -1f);
        taGo.AddComponent<RectMask2D>();
        _input.textViewport = taRt;

        var phGo = UIChild(taGo, "Placeholder");
        Stretch(RT(phGo));
        _placeholderTmp = phGo.AddComponent<TextMeshProUGUI>();
        _placeholderTmp.text = "Envoyer un message…";
        _placeholderTmp.fontSize = 10f;
        _placeholderTmp.color = Placeholder;
        _placeholderTmp.fontStyle = FontStyles.Italic;
        _placeholderTmp.raycastTarget = false;

        var txtGo = UIChild(taGo, "Text");
        Stretch(RT(txtGo));
        var txtTmp = txtGo.AddComponent<TextMeshProUGUI>();
        txtTmp.fontSize = 10f;
        txtTmp.color = Color.white;
        txtTmp.raycastTarget = false;

        _input.textComponent = txtTmp;
        _input.placeholder = _placeholderTmp;
        _input.onSubmit.AddListener(OnInputSubmit);

        // Bouton envoyer
        var btnGo = UIChild(rowGo, "Send");
        var bRt = RT(btnGo);
        bRt.anchorMin = new Vector2(1f, 0f);
        bRt.anchorMax = new Vector2(1f, 1f);
        bRt.pivot = new Vector2(1f, 0.5f);
        bRt.sizeDelta = new Vector2(BTN_W, -6f);
        bRt.anchoredPosition = new Vector2(-PAD, 0f);
        var bImg = btnGo.AddComponent<Image>();
        bImg.color = AccentGold;
        var btn = btnGo.AddComponent<Button>();
        btn.targetGraphic = bImg;
        btn.onClick.AddListener(() => OnInputSubmit(_input != null ? _input.text : ""));

        var lblGo = UIChild(btnGo, "L");
        Stretch(RT(lblGo));
        var lblTmp = lblGo.AddComponent<TextMeshProUGUI>();
        lblTmp.text = "Envoyer";
        lblTmp.fontSize = 8.5f;
        lblTmp.color = new Color(0.10f, 0.07f, 0.03f, 1f);
        lblTmp.alignment = TextAlignmentOptions.Center;
        lblTmp.raycastTarget = false;
    }

    void BuildResizeGrip()
    {
        var go = UIChild(_root, "ResizeGrip");
        _gripRt = RT(go);
        _gripRt.anchorMin = _gripRt.anchorMax = new Vector2(1f, 0f);
        _gripRt.pivot = new Vector2(1f, 0f);
        _gripRt.sizeDelta = new Vector2(RESIZE_GRIP, RESIZE_GRIP);
        _gripRt.anchoredPosition = new Vector2(-1f, 1f);
        go.AddComponent<Image>().color = new Color(0.788f, 0.659f, 0.298f, 0.4f);
    }

    // ── Tab management ───────────────────────────────────────────────────

    public void SelectTab(ChatChannelType type)
    {
        _activeTab = type;
        foreach (var kv in _tabButtons)
        {
            var img = kv.Value.targetGraphic as Image;
            if (img != null) img.color = (kv.Key == type) ? AccentGold : TabIdle;
            if (_tabLabels.TryGetValue(kv.Key, out var lbl))
                lbl.color = (kv.Key == type) ? new Color(0.10f, 0.07f, 0.03f, 1f) : Color.white;
        }

        bool isPM = (type == ChatChannelType.PrivateMessage);
        _subTabBarRowGo.SetActive(isPM);
        if (isPM) RebuildSubTabs();

        if (_placeholderTmp != null)
        {
            switch (type)
            {
                case ChatChannelType.Global:         _placeholderTmp.text = "Message Global…"; break;
                case ChatChannelType.PrivateMessage: _placeholderTmp.text = string.IsNullOrEmpty(_activePartner) ? "Sélectionne un destinataire…" : $"À {_activePartner}…"; break;
                case ChatChannelType.Combat:         _placeholderTmp.text = "Message Combat…"; break;
                case ChatChannelType.Clan:           _placeholderTmp.text = "Message Clan (V0 mock local)…"; break;
                case ChatChannelType.System:         _placeholderTmp.text = "Canal système (lecture seule)"; break;
            }
        }
        if (_input != null)
        {
            _input.interactable = (type != ChatChannelType.System);
        }

        if (ChatSystem.Instance != null)
        {
            if (isPM && !string.IsNullOrEmpty(_activePartner))
                ChatSystem.Instance.MarkChannelRead(type, _activePartner);
            else if (!isPM)
                ChatSystem.Instance.MarkChannelRead(type);
        }

        RefreshBadges();
        RefreshMessages();
    }

    void RebuildSubTabs()
    {
        // Nettoyer
        foreach (Transform child in _subTabBar) Destroy(child.gameObject);
        _subTabButtons.Clear();
        _subTabLabels.Clear();

        if (ChatSystem.Instance == null) return;
        var partners = ChatSystem.Instance.GetOpenPrivateChannels();
        if (partners.Count == 0)
        {
            var phGo = UIChild(_subTabBar.gameObject, "Empty");
            Stretch(RT(phGo));
            var tmp = phGo.AddComponent<TextMeshProUGUI>();
            tmp.text = "Cliquez sur un pseudo pour démarrer une conversation";
            tmp.fontSize = 9f;
            tmp.color = Placeholder;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            tmp.fontStyle = FontStyles.Italic;
            return;
        }

        for (int i = 0; i < partners.Count; i++)
        {
            string partner = partners[i];
            var go = UIChild(_subTabBar.gameObject, $"PMTab_{partner}");
            var rt = RT(go);
            float w = 1f / Mathf.Max(1, partners.Count);
            rt.anchorMin = new Vector2(i * w, 0f);
            rt.anchorMax = new Vector2((i + 1) * w, 1f);
            rt.offsetMin = new Vector2(2f, 1f);
            rt.offsetMax = new Vector2(-2f, -1f);
            var img = go.AddComponent<Image>();
            img.color = TabIdle;
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            string captured = partner;
            btn.onClick.AddListener(() => SelectPrivatePartner(captured));
            _subTabButtons[partner] = btn;

            var lblGo = UIChild(go, "L");
            Stretch(RT(lblGo));
            var tmp = lblGo.AddComponent<TextMeshProUGUI>();
            tmp.text = partner;
            tmp.fontSize = 9f;
            tmp.color = Color.white;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
            _subTabLabels[partner] = tmp;
        }

        if (string.IsNullOrEmpty(_activePartner) && partners.Count > 0)
            _activePartner = partners[0];
        HighlightSubTab();
    }

    void HighlightSubTab()
    {
        foreach (var kv in _subTabButtons)
        {
            var img = kv.Value.targetGraphic as Image;
            if (img != null) img.color = (kv.Key == _activePartner) ? AccentGold : TabIdle;
            if (_subTabLabels.TryGetValue(kv.Key, out var lbl))
                lbl.color = (kv.Key == _activePartner) ? new Color(0.10f, 0.07f, 0.03f, 1f) : Color.white;
        }
    }

    void SelectPrivatePartner(string partner)
    {
        _activePartner = partner;
        if (ChatSystem.Instance != null)
            ChatSystem.Instance.MarkChannelRead(ChatChannelType.PrivateMessage, partner);
        if (_placeholderTmp != null) _placeholderTmp.text = $"À {partner}…";
        HighlightSubTab();
        RefreshBadges();
        RefreshMessages();
    }

    public void OpenPrivateChannel(string partnerUsername)
    {
        if (string.IsNullOrEmpty(partnerUsername)) return;
        _activePartner = partnerUsername;
        SelectTab(ChatChannelType.PrivateMessage);
    }

    // ── Refresh ──────────────────────────────────────────────────────────

    void RefreshBadges()
    {
        if (ChatSystem.Instance == null) return;
        foreach (var kv in _tabLabels)
        {
            string baseLabel = kv.Key switch
            {
                ChatChannelType.Global         => "Global",
                ChatChannelType.PrivateMessage => "Privé",
                ChatChannelType.Combat         => "Combat",
                ChatChannelType.Clan           => "Clan",
                ChatChannelType.System         => "Système",
                _ => kv.Key.ToString()
            };
            int unread;
            if (kv.Key == ChatChannelType.PrivateMessage)
            {
                unread = 0;
                foreach (var p in ChatSystem.Instance.GetOpenPrivateChannels())
                    unread += ChatSystem.Instance.GetUnreadCount(ChatChannelType.PrivateMessage, p);
            }
            else
            {
                unread = ChatSystem.Instance.GetUnreadCount(kv.Key);
            }
            kv.Value.text = unread > 0 ? $"{baseLabel} ({unread})" : baseLabel;
        }
    }

    void RefreshMessages()
    {
        foreach (var go in _displayedMessages) Destroy(go);
        _displayedMessages.Clear();

        if (ChatSystem.Instance == null) return;

        IEnumerable<ChatMessage> msgs;
        if (_activeTab == ChatChannelType.Global)
        {
            // Vue agrégée : tous les canaux fusionnés et triés par timestamp.
            msgs = BuildMergedHistory();
        }
        else if (_activeTab == ChatChannelType.PrivateMessage)
        {
            msgs = ChatSystem.Instance.GetHistory(_activeTab, _activePartner);
        }
        else
        {
            msgs = ChatSystem.Instance.GetHistory(_activeTab);
        }

        foreach (var m in msgs) AppendMessage(m, scrollToBottom: false);
        StartCoroutine(ScrollToBottom());
    }

    IEnumerable<ChatMessage> BuildMergedHistory()
    {
        var all = new List<ChatMessage>();
        var sys = ChatSystem.Instance;
        if (sys == null) return all;

        all.AddRange(sys.GetHistory(ChatChannelType.Global));
        all.AddRange(sys.GetHistory(ChatChannelType.Combat));
        all.AddRange(sys.GetHistory(ChatChannelType.Clan));
        all.AddRange(sys.GetHistory(ChatChannelType.System));
        foreach (var partner in sys.GetOpenPrivateChannels())
            all.AddRange(sys.GetHistory(ChatChannelType.PrivateMessage, partner));

        all.Sort((a, b) => a.timestampUtc.CompareTo(b.timestampUtc));
        return all;
    }

    void AppendMessage(ChatMessage m, bool scrollToBottom = true)
    {
        if (_scrollContent == null) return;
        var go = new GameObject("Msg", typeof(RectTransform));
        go.transform.SetParent(_scrollContent, false);
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = FormatMessage(m);
        tmp.fontSize = 11f;
        tmp.color = ColorFor(m);
        tmp.enableWordWrapping = true;
        tmp.raycastTarget = true;
        OracleUIImportantFont.Apply(tmp);

        var le = go.AddComponent<LayoutElement>();
        le.flexibleWidth = 1f;

        var click = go.AddComponent<ChatMessageLinkClickHandler>();
        click.tmp = tmp;

        _displayedMessages.Add(go);
        if (_displayedMessages.Count > ChatSystem.MaxHistoryPerChannel)
        {
            Destroy(_displayedMessages[0]);
            _displayedMessages.RemoveAt(0);
        }
        if (scrollToBottom) StartCoroutine(ScrollToBottom());
    }

    string FormatMessage(ChatMessage m)
    {
        string ts = m.FormatTimestamp(showTimestamps);
        string self = LocalUsername();

        // Vue agrégée Global : préfixer avec un tag de canal pour les messages d'autres canaux.
        string channelTag = "";
        if (_activeTab == ChatChannelType.Global && m.channelType != ChatChannelType.Global)
            channelTag = ChannelTag(m.channelType) + " ";
        ts = channelTag + ts;

        switch (m.channelType)
        {
            case ChatChannelType.System:
                return $"{ts}<i>{m.text}</i>";
            case ChatChannelType.PrivateMessage:
            {
                string isFromSelf = string.Equals(m.sender, self, StringComparison.OrdinalIgnoreCase) ? "→" : "←";
                string other = string.Equals(m.sender, self, StringComparison.OrdinalIgnoreCase) ? m.recipient : m.sender;
                return $"{ts}<link=\"user:{other}\"><b>{isFromSelf} {other}</b></link> : {m.text}";
            }
            default:
            {
                bool fromSelf = string.Equals(m.sender, self, StringComparison.OrdinalIgnoreCase);
                if (fromSelf)
                    return $"{ts}<b>{m.sender}</b> : {m.text}";
                return $"{ts}<link=\"user:{m.sender}\"><b>{m.sender}</b></link> : {m.text}";
            }
        }
    }

    Color ColorFor(ChatMessage m)
    {
        string self = LocalUsername();
        if (m.channelType == ChatChannelType.System) return SystemColor;
        bool fromSelf = string.Equals(m.sender, self, StringComparison.OrdinalIgnoreCase);
        if (fromSelf) return ChatSelf;
        return ChatOther;
    }

    static string LocalUsername() => ChatSystem.LocalUsername();

    static string ChannelTag(ChatChannelType type)
    {
        switch (type)
        {
            case ChatChannelType.PrivateMessage: return "<color=#9B7BD4><b>[MP]</b></color>";
            case ChatChannelType.Combat:         return "<color=#D47B7B><b>[Combat]</b></color>";
            case ChatChannelType.Clan:           return "<color=#7BD49B><b>[Clan]</b></color>";
            case ChatChannelType.System:         return "<color=#F2C752><b>[Sys]</b></color>";
            default: return "";
        }
    }

    IEnumerator ScrollToBottom()
    {
        yield return null;
        Canvas.ForceUpdateCanvases();
        if (_scroll != null) _scroll.verticalNormalizedPosition = 0f;
    }

    // ── Events handlers ──────────────────────────────────────────────────

    void HandleMessageReceived(ChatMessage m)
    {
        bool relevant;
        if (_activeTab == ChatChannelType.Global)
        {
            relevant = true; // vue agrégée
        }
        else if (_activeTab == ChatChannelType.PrivateMessage)
        {
            relevant = m.channelType == ChatChannelType.PrivateMessage &&
                string.Equals(GetMessagePartner(m), _activePartner, StringComparison.OrdinalIgnoreCase);
        }
        else
        {
            relevant = m.channelType == _activeTab;
        }

        if (relevant) AppendMessage(m);
        RefreshBadges();
    }

    string GetMessagePartner(ChatMessage m)
    {
        string self = LocalUsername();
        return string.Equals(m.sender, self, StringComparison.OrdinalIgnoreCase) ? m.recipient : m.sender;
    }

    void HandleUnreadIncremented(ChatChannelType type, string partner) => RefreshBadges();
    void HandleChannelMarkedRead(ChatChannelType type, string partner) => RefreshBadges();
    void HandlePrivateChannelOpened(string partner)
    {
        if (_activeTab == ChatChannelType.PrivateMessage) RebuildSubTabs();
        RefreshBadges();
    }

    // ── Input ────────────────────────────────────────────────────────────

    void OnInputSubmit(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        string trimmed = text.Trim();
        if (_input != null) _input.text = string.Empty;

        _commandHistory.Add(trimmed);
        while (_commandHistory.Count > maxCommandHistory) _commandHistory.RemoveAt(0);
        _commandHistoryIndex = _commandHistory.Count;

        if (ChatSystem.Instance == null) return;
        switch (_activeTab)
        {
            case ChatChannelType.Global:         ChatSystem.Instance.SendGlobal(trimmed); break;
            case ChatChannelType.PrivateMessage:
                if (string.IsNullOrEmpty(_activePartner))
                    Debug.LogWarning("[ChatUI] Aucun destinataire sélectionné — message ignoré.");
                else
                    ChatSystem.Instance.SendPrivateMessage(_activePartner, trimmed);
                break;
            case ChatChannelType.Combat:         ChatSystem.Instance.SendCombat(trimmed); break;
            case ChatChannelType.Clan:           ChatSystem.Instance.SendClan(trimmed); break;
            case ChatChannelType.System:         /* read-only */ break;
        }

        if (_input != null)
        {
            _input.ActivateInputField();
            _input.Select();
        }
    }

    void NavigateHistory(int direction)
    {
        if (_commandHistory.Count == 0 || _input == null) return;
        _commandHistoryIndex = Mathf.Clamp(_commandHistoryIndex + direction, 0, _commandHistory.Count);
        _input.text = (_commandHistoryIndex >= 0 && _commandHistoryIndex < _commandHistory.Count)
            ? _commandHistory[_commandHistoryIndex] : "";
        _input.caretPosition = _input.text.Length;
    }

    // ── Boutons header ───────────────────────────────────────────────────

    void ToggleTimestamps()
    {
        showTimestamps = !showTimestamps;
        RefreshMessages();
    }

    void ToggleOpacityPopup()
    {
        if (_window == null) return;
        if (_opacityPopup == null) BuildOpacityPopup();
        _opacityPopup.SetActive(!_opacityPopup.activeSelf);
        if (_opacityPopup.activeSelf && _opacitySlider != null)
            _opacitySlider.value = _window.GetOpacity();
    }

    void BuildOpacityPopup()
    {
        _opacityPopup = UIChild(_root, "OpacityPopup");
        var rt = RT(_opacityPopup);
        rt.anchorMin = new Vector2(1f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        rt.sizeDelta = new Vector2(160f, 32f);
        rt.anchoredPosition = new Vector2(-44f, -HEADER_H - 2f);
        _opacityPopup.AddComponent<Image>().color = new Color(0.10f, 0.10f, 0.14f, 0.98f);

        var sliderGo = UIChild(_opacityPopup, "Slider");
        var sRt = RT(sliderGo);
        sRt.anchorMin = Vector2.zero;
        sRt.anchorMax = Vector2.one;
        sRt.offsetMin = new Vector2(8f, 6f);
        sRt.offsetMax = new Vector2(-8f, -6f);

        _opacitySlider = sliderGo.AddComponent<Slider>();
        _opacitySlider.minValue = 0.2f;
        _opacitySlider.maxValue = 1f;

        var bgGo = UIChild(sliderGo, "BG");
        Stretch(RT(bgGo));
        bgGo.AddComponent<Image>().color = new Color(0.25f, 0.25f, 0.28f, 1f);

        var fillAreaGo = UIChild(sliderGo, "FillArea");
        var faRt = RT(fillAreaGo);
        faRt.anchorMin = new Vector2(0f, 0.4f);
        faRt.anchorMax = new Vector2(1f, 0.6f);
        faRt.offsetMin = new Vector2(5f, 0f);
        faRt.offsetMax = new Vector2(-5f, 0f);
        var fillGo = UIChild(fillAreaGo, "Fill");
        var fRt = RT(fillGo);
        fRt.anchorMin = Vector2.zero; fRt.anchorMax = Vector2.one;
        fRt.offsetMin = fRt.offsetMax = Vector2.zero;
        var fillImg = fillGo.AddComponent<Image>();
        fillImg.color = AccentGold;
        _opacitySlider.fillRect = (RectTransform)fillGo.transform;

        var handleAreaGo = UIChild(sliderGo, "HandleArea");
        var haRt = RT(handleAreaGo);
        haRt.anchorMin = Vector2.zero; haRt.anchorMax = Vector2.one;
        haRt.offsetMin = new Vector2(5f, 0f);
        haRt.offsetMax = new Vector2(-5f, 0f);
        var handleGo = UIChild(handleAreaGo, "Handle");
        var hRt = RT(handleGo);
        hRt.sizeDelta = new Vector2(8f, 0f);
        hRt.anchorMin = new Vector2(0f, 0f);
        hRt.anchorMax = new Vector2(0f, 1f);
        var handleImg = handleGo.AddComponent<Image>();
        handleImg.color = Color.white;
        _opacitySlider.handleRect = (RectTransform)handleGo.transform;
        _opacitySlider.targetGraphic = handleImg;

        _opacitySlider.onValueChanged.AddListener(v => _window?.SetOpacity(v));
    }

    void OnCollapsedChanged(bool collapsed)
    {
        if (_subTabBarRowGo != null) _subTabBarRowGo.SetActive(!collapsed && _activeTab == ChatChannelType.PrivateMessage);
    }

    // ── Helpers UI statiques ─────────────────────────────────────────────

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

internal sealed class ChatMessageLinkClickHandler : MonoBehaviour, IPointerClickHandler
{
    public TMP_Text tmp;
    public void OnPointerClick(PointerEventData eventData)
    {
        if (tmp == null) return;
        Camera cam = eventData.pressEventCamera;
        int linkIndex = TMP_TextUtilities.FindIntersectingLink(tmp, eventData.position, cam);
        if (linkIndex == -1) return;
        var info = tmp.textInfo.linkInfo[linkIndex];
        string id = info.GetLinkID();
        if (id != null && id.StartsWith("user:"))
        {
            string username = id.Substring(5);
            PlayerContextMenu.Open(username);
        }
    }
}

// ─────────────────────────────────────────────────────────────────────────────
// Phase 5.7 — Composant fenêtre déplaçable / redimensionnable / collapsible
// réutilisable. Inliné ici (et pas dans son propre fichier) parce que ChatUI
// est le seul consommateur en V0 — pattern identique au legacy CombatChatUI
// qui contient ses Mover/Resizer dans le même fichier.
// ─────────────────────────────────────────────────────────────────────────────

[DisallowMultipleComponent]
public class DraggableWindow : MonoBehaviour
{
    public string windowKey = "default";
    public bool draggable = true;
    public bool resizable = true;
    public bool collapsible = true;
    public Vector2 minSize = new Vector2(240f, 140f);
    public Vector2 maxSize = new Vector2(720f, 560f);
    public float defaultOpacity = 0.85f;

    [HideInInspector] public RectTransform headerArea;
    [HideInInspector] public RectTransform resizeGripArea;
    [HideInInspector] public RectTransform contentArea;
    [HideInInspector] public Image backgroundImage;

    public event Action OnLayoutChanged;
    public event Action<bool> OnCollapsedChanged;

    public bool IsCollapsed => _isCollapsed;

    bool _isCollapsed;
    Vector2 _expandedSize;
    float _opacity;

    RectTransform _rt;

    void Awake()
    {
        _rt = (RectTransform)transform;
        _opacity = defaultOpacity;
    }

    public void SetOpacity(float a01)
    {
        _opacity = Mathf.Clamp(a01, 0.2f, 1f);
        if (backgroundImage != null)
        {
            var c = backgroundImage.color;
            c.a = _opacity;
            backgroundImage.color = c;
        }
        SaveToPrefs();
    }

    public float GetOpacity() => _opacity;

    public void ToggleCollapsed()
    {
        if (!collapsible) return;
        _isCollapsed = !_isCollapsed;
        ApplyCollapsed();
        OnCollapsedChanged?.Invoke(_isCollapsed);
        SaveToPrefs();
    }

    void ApplyCollapsed()
    {
        if (_rt == null) return;
        if (_isCollapsed)
        {
            _expandedSize = _rt.sizeDelta;
            float h = headerArea != null ? headerArea.sizeDelta.y : 24f;
            _rt.sizeDelta = new Vector2(_rt.sizeDelta.x, h);
            if (contentArea != null) contentArea.gameObject.SetActive(false);
            if (resizeGripArea != null) resizeGripArea.gameObject.SetActive(false);
        }
        else
        {
            if (_expandedSize.y > 0f) _rt.sizeDelta = _expandedSize;
            if (contentArea != null) contentArea.gameObject.SetActive(true);
            if (resizeGripArea != null) resizeGripArea.gameObject.SetActive(resizable);
        }
    }

    public void AttachDragHandlers()
    {
        if (draggable && headerArea != null)
        {
            var existingMover = headerArea.GetComponent<DraggableWindow_Mover>();
            if (existingMover == null)
                existingMover = headerArea.gameObject.AddComponent<DraggableWindow_Mover>();
            existingMover.window = this;
        }

        if (resizable && resizeGripArea != null)
        {
            var existingResizer = resizeGripArea.GetComponent<DraggableWindow_Resizer>();
            if (existingResizer == null)
                existingResizer = resizeGripArea.gameObject.AddComponent<DraggableWindow_Resizer>();
            existingResizer.window = this;
        }
    }

    public void RestoreFromPrefs()
    {
        if (_rt == null) _rt = (RectTransform)transform;
        string k = windowKey;
        if (PlayerPrefs.HasKey($"Nymora.Window.{k}.W"))
        {
            float w = PlayerPrefs.GetFloat($"Nymora.Window.{k}.W", _rt.sizeDelta.x);
            float h = PlayerPrefs.GetFloat($"Nymora.Window.{k}.H", _rt.sizeDelta.y);
            _rt.sizeDelta = new Vector2(Mathf.Clamp(w, minSize.x, maxSize.x),
                                        Mathf.Clamp(h, minSize.y, maxSize.y));
        }
        if (PlayerPrefs.HasKey($"Nymora.Window.{k}.PosX"))
        {
            float x = PlayerPrefs.GetFloat($"Nymora.Window.{k}.PosX", _rt.anchoredPosition.x);
            float y = PlayerPrefs.GetFloat($"Nymora.Window.{k}.PosY", _rt.anchoredPosition.y);
            _rt.anchoredPosition = new Vector2(x, y);
        }
        _opacity = PlayerPrefs.GetFloat($"Nymora.Window.{k}.Opacity", defaultOpacity);
        SetOpacity(_opacity);

        if (collapsible && PlayerPrefs.GetInt($"Nymora.Window.{k}.Collapsed", 0) == 1)
        {
            _isCollapsed = true;
            ApplyCollapsed();
            OnCollapsedChanged?.Invoke(true);
        }
    }

    public void SaveToPrefs()
    {
        if (_rt == null) return;
        string k = windowKey;
        PlayerPrefs.SetFloat($"Nymora.Window.{k}.PosX", _rt.anchoredPosition.x);
        PlayerPrefs.SetFloat($"Nymora.Window.{k}.PosY", _rt.anchoredPosition.y);
        PlayerPrefs.SetFloat($"Nymora.Window.{k}.W", _isCollapsed && _expandedSize.x > 0f ? _expandedSize.x : _rt.sizeDelta.x);
        PlayerPrefs.SetFloat($"Nymora.Window.{k}.H", _isCollapsed && _expandedSize.y > 0f ? _expandedSize.y : _rt.sizeDelta.y);
        PlayerPrefs.SetFloat($"Nymora.Window.{k}.Opacity", _opacity);
        PlayerPrefs.SetInt($"Nymora.Window.{k}.Collapsed", _isCollapsed ? 1 : 0);
        PlayerPrefs.Save();
    }

    internal void NotifyLayoutChanged()
    {
        OnLayoutChanged?.Invoke();
        SaveToPrefs();
    }

    internal RectTransform GetRect() => _rt != null ? _rt : (RectTransform)transform;
}

internal sealed class DraggableWindow_Mover : MonoBehaviour, IDragHandler, IEndDragHandler
{
    public DraggableWindow window;
    Canvas _canvas;

    void Awake() => _canvas = GetComponentInParent<Canvas>();

    public void OnDrag(PointerEventData e)
    {
        if (window == null || _canvas == null) return;
        if (!window.draggable) return;
        var rt = window.GetRect();
        if (rt == null) return;
        rt.anchoredPosition += e.delta / Mathf.Max(0.0001f, _canvas.scaleFactor);
    }

    public void OnEndDrag(PointerEventData e)
    {
        if (window == null) return;
        window.NotifyLayoutChanged();
    }
}

internal sealed class DraggableWindow_Resizer : MonoBehaviour, IDragHandler, IEndDragHandler
{
    public DraggableWindow window;
    Canvas _canvas;

    void Awake() => _canvas = GetComponentInParent<Canvas>();

    public void OnDrag(PointerEventData e)
    {
        if (window == null || _canvas == null) return;
        if (!window.resizable || window.IsCollapsed) return;
        var rt = window.GetRect();
        if (rt == null) return;
        var d = e.delta / Mathf.Max(0.0001f, _canvas.scaleFactor);
        var s = rt.sizeDelta;
        s.x = Mathf.Clamp(s.x + d.x, window.minSize.x, window.maxSize.x);
        s.y = Mathf.Clamp(s.y - d.y, window.minSize.y, window.maxSize.y);
        rt.sizeDelta = s;
    }

    public void OnEndDrag(PointerEventData e)
    {
        if (window == null) return;
        window.NotifyLayoutChanged();
    }
}
