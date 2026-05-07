using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;

/// <summary>
/// Deckbuilder ergonomique — Phase 4.5.2 + 4.5.3.
/// Panneau procédural plein-écran, sortingOrder 400 (sous ClassCarouselUI à 500).
///
/// API publique :
///   DeckBuilderUI.Show()       — ouvre le deckbuilder
///   DeckBuilderUI.Hide()       — ferme
///   DeckBuilderUI.IsOpen       — état courant
///   DeckBuilderUI.OnDeckSaved  — event déclenché après sauvegarde
///
/// Layout 3 zones :
///   Gauche (30%)  — liste des decks sauvegardés pour la classe
///   Centre (45%)  — édition du deck actif + slots
///   Droite (25%)  — sorts disponibles par catégorie
/// </summary>
public class DeckBuilderUI : MonoBehaviour
{
    // ── Palette Oracle (miroir HubHUD) ──────────────────────────────────────
    static readonly Color BgDark      = new Color(0.05f, 0.05f, 0.08f, 0.96f);
    static readonly Color BgMedium    = new Color(0.10f, 0.10f, 0.14f, 0.98f);
    static readonly Color BgField     = new Color(0.14f, 0.14f, 0.18f, 1.00f);
    static readonly Color AccentGold  = new Color(0.788f, 0.659f, 0.298f, 1f);
    static readonly Color AccentGoldH = new Color(0.88f, 0.75f, 0.38f, 1f);
    static readonly Color AccentGoldP = new Color(0.60f, 0.50f, 0.22f, 1f);
    static readonly Color TextWhite   = Color.white;
    static readonly Color TextGray    = new Color(0.78f, 0.78f, 0.78f, 1f);
    static readonly Color TextDim     = new Color(0.42f, 0.42f, 0.45f, 1f);
    static readonly Color BtnDisabled = new Color(0.22f, 0.22f, 0.26f, 1f);
    static readonly Color TextDisabled= new Color(0.45f, 0.45f, 0.48f, 1f);
    static readonly Color BtnGreen    = new Color(0.22f, 0.58f, 0.26f, 1f);
    static readonly Color BtnGreenH   = new Color(0.28f, 0.70f, 0.32f, 1f);
    static readonly Color BtnRed      = new Color(0.58f, 0.18f, 0.18f, 1f);
    static readonly Color BtnRedH     = new Color(0.70f, 0.22f, 0.22f, 1f);
    static readonly Color CardBg      = new Color(0.12f, 0.12f, 0.17f, 1f);
    static readonly Color CardBgSel   = new Color(0.22f, 0.18f, 0.08f, 1f);
    static readonly Color CardBgDim   = new Color(0.08f, 0.08f, 0.10f, 0.8f);
    static readonly Color Overlay     = new Color(0f, 0f, 0f, 0.70f);
    // Catégories de sorts
    static readonly Color CatAtk  = new Color(0.75f, 0.25f, 0.20f, 1f);
    static readonly Color CatTac  = new Color(0.25f, 0.45f, 0.75f, 1f);
    static readonly Color CatSur  = new Color(0.25f, 0.65f, 0.30f, 1f);

    // ── Constantes ─────────────────────────────────────────────────────────
    const int   MAX_SPELLS   = 6;    // 6 sorts par deck (mix libre Attaque/Tactique/Survie)
    const float ANIM_DUR     = 0.20f;
    const float TOOLTIP_DELAY= 1.0f; // secondes avant affichage tooltip

    // ── API publique statique ───────────────────────────────────────────────
    public static event System.Action OnDeckSaved;

    static DeckBuilderUI _instance;
    public static bool IsOpen => _instance != null;

    /// <summary>Ouvre le deckbuilder. Si aucune classe n'est sélectionnée, ouvre d'abord le carrousel.</summary>
    public static void Show()
    {
        if (_instance != null) return;

        // Si aucune classe sélectionnée → ouvrir le carrousel d'abord
        if (HubManager.Instance == null || HubManager.Instance.SelectedClass == null)
        {
            ClassCarouselUI.Show();
            // S'abonner pour ouvrir le deckbuilder après confirmation de classe
            System.Action handler = null;
            handler = () =>
            {
                ClassCarouselUI.OnClassConfirmed -= handler;
                Show();
            };
            ClassCarouselUI.OnClassConfirmed += handler;
            return;
        }

        EnsureEventSystem();

        var go = new GameObject("DeckBuilderUI");
        _instance = go.AddComponent<DeckBuilderUI>();
    }

    /// <summary>Ferme le deckbuilder sans sauvegarder.</summary>
    public static void Hide()
    {
        if (_instance != null)
            _instance.CloseUI();
    }

    // ── État interne ────────────────────────────────────────────────────────
    Canvas          _canvas;
    CanvasGroup     _canvasGroup;
    RectTransform   _panelRoot;

    // Deck en cours d'édition
    string          _editingDeckId   = null;  // null = brouillon non persisté
    string          _editingDeckName = "";
    List<SpellData> _editingSpells   = new List<SpellData>();

    // Zone gauche — liste des decks sauvegardés
    GameObject      _deckListContainer;
    TextMeshProUGUI _leftHeaderLabel;

    // Zone centrale
    TMP_InputField  _deckNameField;
    TextMeshProUGUI _deckCounterLabel;
    GameObject[]    _slotGos   = new GameObject[MAX_SPELLS];
    Image[]         _slotIcons = new Image[MAX_SPELLS];
    TextMeshProUGUI[] _slotCostLabels = new TextMeshProUGUI[MAX_SPELLS];
    Button          _saveBtn;
    TextMeshProUGUI _saveBtnLabel;
    bool            _isSaving = false;

    // Zone droite — sorts disponibles
    GameObject      _spellListContainer;
    TextMeshProUGUI _rightHeaderLabel;

    // Tooltip
    GameObject      _tooltipPanel;
    TextMeshProUGUI _tooltipLabel;
    Coroutine       _tooltipCoroutine;
    SpellData       _tooltipSpell;

    // Popup confirmation suppression
    GameObject      _confirmPopup;

    // Toast notification
    GameObject      _toastGo;
    Coroutine       _toastCoroutine;

    // ── Lifecycle ───────────────────────────────────────────────────────────

    void Awake()
    {
        BuildCanvas();
        BuildLayout();
        BindEvents();
        LoadInitialState();
        AnimateIn();
    }

    void OnDestroy()
    {
        UnbindEvents();
        DOTween.Kill(transform);
        if (_tooltipCoroutine != null) StopCoroutine(_tooltipCoroutine);
        if (_toastCoroutine   != null) StopCoroutine(_toastCoroutine);
        if (_instance == this) _instance = null;
    }

    // ── Construction Canvas ─────────────────────────────────────────────────

    void BuildCanvas()
    {
        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode    = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder  = 400;

        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode         = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode     = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight  = 0.5f;

        gameObject.AddComponent<GraphicRaycaster>();

        _canvasGroup = gameObject.AddComponent<CanvasGroup>();
        _canvasGroup.alpha = 0f;
    }

    // ── Construction du Layout ──────────────────────────────────────────────

    void BuildLayout()
    {
        // Fond plein écran
        var overlayGo = MakeChild(gameObject, "Overlay");
        Stretch(RT(overlayGo));
        overlayGo.AddComponent<Image>().color = Overlay;

        // Panneau principal
        _panelRoot = RT(MakeChild(gameObject, "DeckBuilderPanel"));
        _panelRoot.anchorMin        = new Vector2(0.02f, 0.03f);
        _panelRoot.anchorMax        = new Vector2(0.98f, 0.97f);
        _panelRoot.offsetMin        = Vector2.zero;
        _panelRoot.offsetMax        = Vector2.zero;
        _panelRoot.localScale       = Vector3.one * 0.95f;
        _panelRoot.gameObject.AddComponent<Image>().color = BgMedium;

        // Layout horizontal 3 zones
        var hlg = _panelRoot.gameObject.AddComponent<HorizontalLayoutGroup>();
        hlg.childAlignment         = TextAnchor.UpperLeft;
        hlg.childForceExpandWidth  = false;
        hlg.childForceExpandHeight = true;
        hlg.childControlWidth      = true;
        hlg.childControlHeight     = true;
        hlg.spacing                = 0f;
        hlg.padding                = new RectOffset(0, 0, 0, 0);

        BuildLeftZone(_panelRoot.gameObject);
        BuildCenterZone(_panelRoot.gameObject);
        BuildRightZone(_panelRoot.gameObject);

        // ── Séparateurs verticaux overlay (entre Left/Center et Center/Right) ──
        // Positionnés en overlay absolu sur le panel root, indépendants du HLG
        BuildVerticalSeparator(_panelRoot.gameObject, 0.285f); // ≈ fin de ZoneLeft (28 / (28+38+34))
        BuildVerticalSeparator(_panelRoot.gameObject, 0.665f); // ≈ fin de ZoneCenter (28+38) / (28+38+34)

        BuildTooltip();
        BuildConfirmPopup();
        BuildToastNotif();
    }

    // ════════════════════════════════════════════════════════════════════════
    // ZONE GAUCHE — Decks sauvegardés (30%)
    // ════════════════════════════════════════════════════════════════════════

    void BuildLeftZone(GameObject parent)
    {
        var zone = MakeChild(parent, "ZoneLeft");
        var le   = zone.AddComponent<LayoutElement>();
        le.flexibleWidth = 28f;
        zone.AddComponent<Image>().color = new Color(0.07f, 0.07f, 0.10f, 1f);

        var vlg = zone.AddComponent<VerticalLayoutGroup>();
        vlg.childAlignment         = TextAnchor.UpperCenter;
        vlg.childForceExpandWidth  = true;
        vlg.childForceExpandHeight = false;
        vlg.childControlWidth      = true;
        vlg.childControlHeight     = true;
        vlg.spacing                = 4f;
        vlg.padding                = new RectOffset(10, 10, 10, 10);

        // Header
        var headerGo = MakeChild(zone, "LeftHeader");
        RT(headerGo).sizeDelta = new Vector2(0f, 46f);
        headerGo.AddComponent<LayoutElement>().preferredHeight = 46f;
        _leftHeaderLabel = MakeLabel(MakeChild(headerGo, "Lbl"), "Decks", 17f, AccentGold, noWrap: true);
        _leftHeaderLabel.fontStyle = FontStyles.Bold;
        Stretch(RT(_leftHeaderLabel.gameObject));

        // Séparateur
        MakeHSep(zone, AccentGold);

        // Liste scrollable des decks
        var scrollGo = MakeChild(zone, "DeckListScroll");
        var scrollLE  = scrollGo.AddComponent<LayoutElement>();
        scrollLE.flexibleHeight = 1f;

        var scrollRect = scrollGo.AddComponent<ScrollRect>();
        scrollRect.horizontal        = false;
        scrollRect.vertical          = true;
        scrollRect.movementType      = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 20f;

        var vp    = MakeChild(scrollGo, "Viewport");
        Stretch(RT(vp));
        vp.AddComponent<RectMask2D>();
        // Image transparente pour capturer les events de scroll molette
        var vpImg = vp.AddComponent<Image>();
        vpImg.color = new Color(0f, 0f, 0f, 0f);
        vpImg.raycastTarget = true;
        scrollRect.viewport = RT(vp);

        // Image transparente sur le scrollGo aussi pour fiabiliser la capture molette
        var scrollImg = scrollGo.AddComponent<Image>();
        scrollImg.color = new Color(0f, 0f, 0f, 0f);
        scrollImg.raycastTarget = true;

        _deckListContainer = MakeChild(vp, "DeckListContent");
        var contentRt = RT(_deckListContainer);
        contentRt.anchorMin        = new Vector2(0f, 1f);
        contentRt.anchorMax        = new Vector2(1f, 1f);
        contentRt.pivot            = new Vector2(0.5f, 1f);
        contentRt.sizeDelta        = Vector2.zero;
        contentRt.anchoredPosition = Vector2.zero;

        var contentVlg = _deckListContainer.AddComponent<VerticalLayoutGroup>();
        contentVlg.childAlignment         = TextAnchor.UpperCenter;
        contentVlg.childForceExpandWidth  = true;
        contentVlg.childForceExpandHeight = false;
        contentVlg.childControlWidth      = true;
        contentVlg.childControlHeight     = true;
        contentVlg.spacing                = 6f;
        contentVlg.padding                = new RectOffset(4, 4, 4, 4);
        _deckListContainer.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scrollRect.content = contentRt;

        // Bouton "+ Nouveau deck"
        MakeHSep(zone, TextDim);
        var newBtnGo = MakeChild(zone, "NewDeckBtn");
        var newBtnLE  = newBtnGo.AddComponent<LayoutElement>();
        newBtnLE.preferredHeight = 38f;
        newBtnLE.minHeight       = 38f;
        var newBtnImg = newBtnGo.AddComponent<Image>();
        var newBtn    = newBtnGo.AddComponent<Button>();
        newBtn.targetGraphic = newBtnImg;
        ApplyColors(newBtn, BtnGreen, BtnGreenH, new Color(0.16f, 0.42f, 0.18f, 1f));
        newBtnImg.color = BtnGreen;
        var newBtnLbl = MakeLabel(MakeChild(newBtnGo, "Lbl"), "+ Nouveau deck", 13f, TextWhite, noWrap: true);
        Stretch(RT(newBtnLbl.gameObject));
        newBtn.onClick.AddListener(OnNewDeckClicked);

        // Stocker la référence au bouton pour le griser si limite atteinte
        _newDeckBtn    = newBtn;
        _newDeckBtnImg = newBtnImg;
        _newDeckBtnLbl = newBtnLbl;

        // Label "Limite atteinte"
        var limitLbl = MakeChild(zone, "LimitLabel");
        var limitLE   = limitLbl.AddComponent<LayoutElement>();
        limitLE.preferredHeight = 20f;
        _limitLabel = MakeLabel(MakeChild(limitLbl, "Lbl"), "Limite atteinte (5/5)", 11f, new Color(0.8f, 0.4f, 0.2f, 1f));
        Stretch(RT(_limitLabel.gameObject));
        _limitLabel.gameObject.SetActive(false);
    }

    Button          _newDeckBtn;
    Image           _newDeckBtnImg;
    TextMeshProUGUI _newDeckBtnLbl;
    TextMeshProUGUI _limitLabel;

    // ════════════════════════════════════════════════════════════════════════
    // ZONE CENTRALE — Édition du deck actif (45%)
    // ════════════════════════════════════════════════════════════════════════

    void BuildCenterZone(GameObject parent)
    {
        var zone = MakeChild(parent, "ZoneCenter");
        var le   = zone.AddComponent<LayoutElement>();
        le.flexibleWidth = 38f;
        zone.AddComponent<Image>().color = BgMedium;

        var vlg = zone.AddComponent<VerticalLayoutGroup>();
        vlg.childAlignment         = TextAnchor.UpperCenter;
        vlg.childForceExpandWidth  = true;
        vlg.childForceExpandHeight = false;
        vlg.childControlWidth      = true;
        vlg.childControlHeight     = true;
        vlg.spacing                = 6f;
        vlg.padding                = new RectOffset(14, 14, 12, 12);

        // ── Header + Champ de nom ──
        var headerZone = MakeChild(zone, "CenterHeader");
        var headerZoneLE = headerZone.AddComponent<LayoutElement>();
        headerZoneLE.preferredHeight = 50f;
        headerZoneLE.flexibleHeight  = 0f;
        var hhlg = headerZone.AddComponent<HorizontalLayoutGroup>();
        hhlg.childAlignment         = TextAnchor.MiddleLeft;
        hhlg.childForceExpandWidth  = false;
        hhlg.childForceExpandHeight = true;
        hhlg.childControlWidth      = true;
        hhlg.childControlHeight     = true;
        hhlg.spacing                = 10f;

        var lbl = MakeChild(headerZone, "HeaderLbl");
        lbl.AddComponent<LayoutElement>().preferredWidth = 100f;
        var headerTmp = MakeLabel(lbl, "Mon deck", 17f, AccentGold, noWrap: true);
        headerTmp.fontStyle = FontStyles.Bold;
        Stretch(RT(headerTmp.gameObject));

        // Champ de nom du deck
        var nameFieldGo = MakeChild(headerZone, "DeckNameField");
        nameFieldGo.AddComponent<LayoutElement>().flexibleWidth = 1f;
        BuildDeckNameField(nameFieldGo);

        MakeHSep(zone, AccentGold);

        // ── Compteur ──
        var counterGo = MakeChild(zone, "Counter");
        var counterLE = counterGo.AddComponent<LayoutElement>();
        counterLE.preferredHeight = 28f;
        counterLE.flexibleHeight  = 0f;
        _deckCounterLabel = MakeLabel(counterGo, "0 / 6 sorts", 14f, TextGray, noWrap: true);
        Stretch(RT(_deckCounterLabel.gameObject));
        _deckCounterLabel.alignment = TextAlignmentOptions.Center;

        // ── Grille 6 slots (3 colonnes × 2 lignes) ──
        var gridZone = MakeChild(zone, "SlotsGrid");
        var gridLE   = gridZone.AddComponent<LayoutElement>();
        gridLE.flexibleHeight = 1f;
        gridLE.minHeight      = 280f;

        // Le grid occupe tout le gridZone via Stretch, centré via childAlignment MiddleCenter
        var grid = MakeChild(gridZone, "Grid");
        Stretch(RT(grid));
        var glg = grid.AddComponent<GridLayoutGroup>();
        glg.cellSize       = new Vector2(120f, 120f);
        glg.spacing        = new Vector2(14f, 14f);
        glg.startCorner    = GridLayoutGroup.Corner.UpperLeft;
        glg.startAxis      = GridLayoutGroup.Axis.Horizontal;
        glg.childAlignment = TextAnchor.MiddleCenter;
        glg.constraint     = GridLayoutGroup.Constraint.FixedColumnCount;
        glg.constraintCount= 3;  // 3 colonnes × 2 lignes = 6 slots
        glg.padding        = new RectOffset(16, 16, 16, 16);

        for (int i = 0; i < MAX_SPELLS; i++)
        {
            int captured = i;
            _slotGos[i] = BuildSlot(grid, i);
        }

        // ── Footer : Sauvegarder + Changer de classe + Fermer ──
        MakeHSep(zone, TextDim);
        var footer   = MakeChild(zone, "Footer");
        var footerLE = footer.AddComponent<LayoutElement>();
        footerLE.preferredHeight = 44f;
        footerLE.minHeight       = 44f;
        footerLE.flexibleHeight  = 0f;
        var fhlg = footer.AddComponent<HorizontalLayoutGroup>();
        fhlg.childAlignment         = TextAnchor.MiddleCenter;
        fhlg.childForceExpandWidth  = false;
        fhlg.childForceExpandHeight = false;
        fhlg.childControlWidth      = true;
        fhlg.childControlHeight     = true;
        fhlg.spacing                = 16f;

        // Bouton Changer de classe
        var changeClassBtn = MakeFlatBtn(footer, "Changer de classe", 170f, 36f,
            new Color(0.18f, 0.18f, 0.24f, 1f), TextGray, 12f, OnChangeClassClicked);

        // Bouton Sauvegarder
        var saveBtnGo = MakeFlatBtn(footer, "Sauvegarder", 140f, 36f, BtnGreen, TextWhite, 13f, OnSaveClicked);
        _saveBtn      = saveBtnGo.GetComponent<Button>();
        _saveBtnLabel = saveBtnGo.GetComponentInChildren<TextMeshProUGUI>();

        // Bouton Fermer
        MakeFlatBtn(footer, "Fermer", 100f, 36f, BtnDisabled, TextGray, 12f, () => CloseUI());
    }

    GameObject BuildSlot(GameObject parent, int index)
    {
        var go = MakeChild(parent, $"Slot_{index}");

        var img = go.AddComponent<Image>();
        img.color = new Color(0.15f, 0.15f, 0.20f, 1f);

        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        ApplyColors(btn, new Color(0.15f, 0.15f, 0.20f, 1f), new Color(0.25f, 0.25f, 0.34f, 1f), new Color(0.08f, 0.08f, 0.12f, 1f));

        // Icône du sort
        var iconGo = MakeChild(go, "Icon");
        var iconRt = RT(iconGo);
        iconRt.anchorMin = new Vector2(0.1f, 0.25f);
        iconRt.anchorMax = new Vector2(0.9f, 0.95f);
        iconRt.offsetMin = iconRt.offsetMax = Vector2.zero;
        var iconImg = iconGo.AddComponent<Image>();
        iconImg.preserveAspect = true;
        iconImg.color          = Color.white;
        iconImg.enabled        = false;
        _slotIcons[index]      = iconImg;

        // Label "+" (slot vide)
        var plusGo = MakeChild(go, "Plus");
        Stretch(RT(plusGo));
        var plusLbl = plusGo.AddComponent<TextMeshProUGUI>();
        plusLbl.text                = "+";
        plusLbl.fontSize            = 32f;
        plusLbl.color               = new Color(0.40f, 0.40f, 0.48f, 1f);
        plusLbl.alignment           = TextAlignmentOptions.Center;
        plusLbl.enableWordWrapping  = false;
        OracleUIImportantFont.Apply(plusLbl);

        // Coût PA (badge en bas à droite)
        var costGo = MakeChild(go, "Cost");
        var costRt = RT(costGo);
        costRt.anchorMin = new Vector2(0.6f, 0f);
        costRt.anchorMax = new Vector2(1f, 0.35f);
        costRt.offsetMin = costRt.offsetMax = Vector2.zero;
        var costLbl = costGo.AddComponent<TextMeshProUGUI>();
        costLbl.fontSize       = 11f;
        costLbl.color          = AccentGold;
        costLbl.alignment      = TextAlignmentOptions.Center;
        costLbl.raycastTarget  = false;
        OracleUIImportantFont.Apply(costLbl);
        _slotCostLabels[index] = costLbl;

        int captured = index;
        btn.onClick.AddListener(() => OnSlotClicked(captured));

        return go;
    }

    void BuildDeckNameField(GameObject parent)
    {
        var bg = parent.AddComponent<Image>();
        bg.color = BgField;

        _deckNameField = parent.AddComponent<TMP_InputField>();
        _deckNameField.transition = Selectable.Transition.ColorTint;

        var textArea = MakeChild(parent, "TextArea");
        Stretch(RT(textArea));
        textArea.AddComponent<RectMask2D>();

        var textGo = MakeChild(textArea, "Text");
        Stretch(RT(textGo));
        var textTmp = textGo.AddComponent<TextMeshProUGUI>();
        textTmp.fontSize  = 14f;
        textTmp.color     = TextWhite;
        textTmp.alignment = TextAlignmentOptions.MidlineLeft;
        OracleUIImportantFont.Apply(textTmp);
        _deckNameField.textComponent = textTmp;

        var placeholderGo = MakeChild(textArea, "Placeholder");
        Stretch(RT(placeholderGo));
        var placeholderTmp = placeholderGo.AddComponent<TextMeshProUGUI>();
        placeholderTmp.fontSize    = 14f;
        placeholderTmp.color       = TextDim;
        placeholderTmp.alignment   = TextAlignmentOptions.MidlineLeft;
        placeholderTmp.fontStyle   = FontStyles.Italic;
        placeholderTmp.text        = "Nom du deck...";
        OracleUIImportantFont.Apply(placeholderTmp);
        _deckNameField.placeholder = placeholderTmp;

        _deckNameField.characterLimit = 30;
        _deckNameField.text           = "";

        _deckNameField.onValueChanged.AddListener(v => _editingDeckName = v);
    }

    // ════════════════════════════════════════════════════════════════════════
    // ZONE DROITE — Sorts disponibles (25%)
    // ════════════════════════════════════════════════════════════════════════

    void BuildRightZone(GameObject parent)
    {
        var zone = MakeChild(parent, "ZoneRight");
        var le   = zone.AddComponent<LayoutElement>();
        le.flexibleWidth = 34f;
        zone.AddComponent<Image>().color = new Color(0.07f, 0.07f, 0.10f, 1f);

        var vlg = zone.AddComponent<VerticalLayoutGroup>();
        vlg.childAlignment         = TextAnchor.UpperCenter;
        vlg.childForceExpandWidth  = true;
        vlg.childForceExpandHeight = false;
        vlg.childControlWidth      = true;
        vlg.childControlHeight     = true;
        vlg.spacing                = 4f;
        vlg.padding                = new RectOffset(8, 8, 10, 10);

        // Header
        var headerGo = MakeChild(zone, "RightHeader");
        headerGo.AddComponent<LayoutElement>().preferredHeight = 46f;
        _rightHeaderLabel = MakeLabel(MakeChild(headerGo, "Lbl"), "Sorts disponibles", 14f, AccentGold, noWrap: true);
        _rightHeaderLabel.fontStyle = FontStyles.Bold;
        Stretch(RT(_rightHeaderLabel.gameObject));

        MakeHSep(zone, AccentGold);

        // Zone scrollable des sorts
        var scrollGo = MakeChild(zone, "SpellListScroll");
        scrollGo.AddComponent<LayoutElement>().flexibleHeight = 1f;

        var scrollRect = scrollGo.AddComponent<ScrollRect>();
        scrollRect.horizontal        = false;
        scrollRect.vertical          = true;
        scrollRect.movementType      = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 20f;

        var vp    = MakeChild(scrollGo, "Viewport");
        Stretch(RT(vp));
        vp.AddComponent<RectMask2D>();
        // Image transparente pour capturer les events de scroll molette
        var vpImg = vp.AddComponent<Image>();
        vpImg.color = new Color(0f, 0f, 0f, 0f);
        vpImg.raycastTarget = true;
        scrollRect.viewport = RT(vp);

        // Image transparente sur le scrollGo aussi pour fiabiliser la capture molette
        var scrollImg = scrollGo.AddComponent<Image>();
        scrollImg.color = new Color(0f, 0f, 0f, 0f);
        scrollImg.raycastTarget = true;

        _spellListContainer = MakeChild(vp, "SpellListContent");
        var contentRt = RT(_spellListContainer);
        contentRt.anchorMin        = new Vector2(0f, 1f);
        contentRt.anchorMax        = new Vector2(1f, 1f);
        contentRt.pivot            = new Vector2(0.5f, 1f);
        contentRt.sizeDelta        = Vector2.zero;
        contentRt.anchoredPosition = Vector2.zero;

        var contentVlg = _spellListContainer.AddComponent<VerticalLayoutGroup>();
        contentVlg.childAlignment         = TextAnchor.UpperCenter;
        contentVlg.childForceExpandWidth  = true;
        contentVlg.childForceExpandHeight = false;
        contentVlg.childControlWidth      = true;
        contentVlg.childControlHeight     = true;
        contentVlg.spacing                = 3f;
        contentVlg.padding                = new RectOffset(2, 2, 4, 4);
        _spellListContainer.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scrollRect.content = contentRt;
    }

    // ════════════════════════════════════════════════════════════════════════
    // TOOLTIP
    // ════════════════════════════════════════════════════════════════════════

    void BuildTooltip()
    {
        _tooltipPanel = MakeChild(gameObject, "Tooltip");
        RT(_tooltipPanel).sizeDelta = new Vector2(260f, 120f);
        _tooltipPanel.AddComponent<Image>().color = new Color(0.06f, 0.06f, 0.10f, 0.96f);
        _tooltipPanel.SetActive(false);

        var lbl = MakeChild(_tooltipPanel, "TooltipLabel");
        Stretch(RT(lbl));
        var rt = RT(lbl);
        rt.offsetMin = new Vector2(8f, 6f);
        rt.offsetMax = new Vector2(-8f, -6f);
        _tooltipLabel = lbl.AddComponent<TextMeshProUGUI>();
        _tooltipLabel.fontSize   = 11f;
        _tooltipLabel.color      = TextWhite;
        _tooltipLabel.alignment  = TextAlignmentOptions.TopLeft;
        _tooltipLabel.wordWrappingRatios = 0.4f;
        OracleUIImportantFont.Apply(_tooltipLabel);
    }

    void ShowTooltip(SpellData spell, Vector2 screenPos)
    {
        if (_tooltipPanel == null || spell == null) return;
        _tooltipSpell = spell;

        string cat = spell.deckCategory == SpellDeckCategory.Attack  ? "Attaque"  :
                     spell.deckCategory == SpellDeckCategory.Tactic  ? "Tactique" : "Survie";

        _tooltipLabel.text = $"<b>{spell.spellName}</b>  [{cat}]\n" +
                             $"PA : {spell.paCost}   Portée : {spell.rangeMin}-{spell.rangeMax}\n\n" +
                             (string.IsNullOrEmpty(spell.description) ? "(pas de description)" : spell.description);

        var rt = RT(_tooltipPanel);
        Vector2 localPos;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(
            (RectTransform)_canvas.transform, screenPos, _canvas.worldCamera, out localPos);

        // Ajuster pour rester dans l'écran
        float tw = rt.sizeDelta.x;
        float th = rt.sizeDelta.y;
        float cx = _canvas.GetComponent<CanvasScaler>().referenceResolution.x;
        float cy = _canvas.GetComponent<CanvasScaler>().referenceResolution.y;
        float ox = (localPos.x + tw + 10f > cx * 0.5f) ? -tw - 10f : 10f;
        float oy = (localPos.y - th - 10f < -cy * 0.5f) ? th + 10f : 0f;

        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot     = Vector2.zero;
        rt.anchoredPosition = localPos + new Vector2(ox, oy);
        _tooltipPanel.SetActive(true);
    }

    void HideTooltip()
    {
        if (_tooltipPanel != null) _tooltipPanel.SetActive(false);
        _tooltipSpell = null;
        if (_tooltipCoroutine != null)
        {
            StopCoroutine(_tooltipCoroutine);
            _tooltipCoroutine = null;
        }
    }

    // ════════════════════════════════════════════════════════════════════════
    // POPUP DE CONFIRMATION
    // ════════════════════════════════════════════════════════════════════════

    void BuildConfirmPopup()
    {
        _confirmPopup = MakeChild(gameObject, "ConfirmPopup");
        Stretch(RT(_confirmPopup));
        _confirmPopup.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);
        _confirmPopup.SetActive(false);

        var panel = MakeChild(_confirmPopup, "Panel");
        var panRt = RT(panel);
        panRt.anchorMin = panRt.anchorMax = new Vector2(0.5f, 0.5f);
        panRt.sizeDelta = new Vector2(360f, 160f);
        panel.AddComponent<Image>().color = BgMedium;
        panel.AddComponent<GraphicRaycaster>();

        var vlg = panel.AddComponent<VerticalLayoutGroup>();
        vlg.childAlignment         = TextAnchor.MiddleCenter;
        vlg.childForceExpandWidth  = true;
        vlg.childForceExpandHeight = false;
        vlg.childControlWidth      = true;
        vlg.childControlHeight     = true;
        vlg.spacing                = 10f;
        vlg.padding                = new RectOffset(16, 16, 16, 16);

        var msgGo = MakeChild(panel, "Message");
        msgGo.AddComponent<LayoutElement>().preferredHeight = 50f;
        _confirmMsgLabel = MakeLabel(msgGo, "", 14f, TextWhite);
        Stretch(RT(_confirmMsgLabel.gameObject));
        _confirmMsgLabel.alignment  = TextAlignmentOptions.Center;
        _confirmMsgLabel.wordWrappingRatios = 0.4f;

        var btnRow = MakeChild(panel, "BtnRow");
        btnRow.AddComponent<LayoutElement>().preferredHeight = 38f;
        var hhlg = btnRow.AddComponent<HorizontalLayoutGroup>();
        hhlg.childAlignment         = TextAnchor.MiddleCenter;
        hhlg.childForceExpandWidth  = false;
        hhlg.childForceExpandHeight = true;
        hhlg.spacing                = 12f;

        MakeFlatBtn(btnRow, "Oui", 110f, 36f, BtnRed, TextWhite, 13f, OnConfirmYes);
        MakeFlatBtn(btnRow, "Non", 110f, 36f, BtnDisabled, TextGray, 13f, OnConfirmNo);
    }

    TextMeshProUGUI _confirmMsgLabel;
    System.Action   _confirmYesAction;

    void ShowConfirmPopup(string message, System.Action onYes)
    {
        if (_confirmPopup == null) return;
        _confirmMsgLabel.text = message;
        _confirmYesAction     = onYes;
        _confirmPopup.SetActive(true);
    }

    void OnConfirmYes()
    {
        _confirmPopup.SetActive(false);
        _confirmYesAction?.Invoke();
        _confirmYesAction = null;
    }

    void OnConfirmNo()
    {
        _confirmPopup.SetActive(false);
        _confirmYesAction = null;
    }

    // ════════════════════════════════════════════════════════════════════════
    // TOAST NOTIFICATION
    // ════════════════════════════════════════════════════════════════════════

    void BuildToastNotif()
    {
        _toastGo = MakeChild(gameObject, "Toast");
        var toastRt = RT(_toastGo);
        toastRt.anchorMin = new Vector2(0.5f, 0.1f);
        toastRt.anchorMax = new Vector2(0.5f, 0.1f);
        toastRt.sizeDelta = new Vector2(320f, 48f);
        var toastImg = _toastGo.AddComponent<Image>();
        toastImg.color = BtnGreen;
        _toastLabel = MakeChild(_toastGo, "Label").AddComponent<TextMeshProUGUI>();
        Stretch(RT(_toastLabel.gameObject));
        _toastLabel.fontSize  = 14f;
        _toastLabel.color     = TextWhite;
        _toastLabel.alignment = TextAlignmentOptions.Center;
        OracleUIImportantFont.Apply(_toastLabel);
        _toastGo.SetActive(false);
    }

    TextMeshProUGUI _toastLabel;

    void ShowToast(string message, float duration = 2f)
    {
        if (_toastGo == null) return;
        if (_toastCoroutine != null) StopCoroutine(_toastCoroutine);
        _toastLabel.text = message;
        _toastGo.SetActive(true);
        _toastCoroutine = StartCoroutine(HideToastAfter(duration));
    }

    IEnumerator HideToastAfter(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (_toastGo != null) _toastGo.SetActive(false);
    }

    // ════════════════════════════════════════════════════════════════════════
    // EVENTS — Abonnements / Désabonnements
    // ════════════════════════════════════════════════════════════════════════

    void BindEvents()
    {
        HubManager.OnClassChanged       += OnClassChanged;
        DeckSaveManager.OnDecksChanged  += OnDecksChanged;
        ClassCarouselUI.OnClassConfirmed+= OnCarouselClassConfirmed;
    }

    void UnbindEvents()
    {
        HubManager.OnClassChanged       -= OnClassChanged;
        DeckSaveManager.OnDecksChanged  -= OnDecksChanged;
        ClassCarouselUI.OnClassConfirmed-= OnCarouselClassConfirmed;
    }

    void OnClassChanged(ClassData newClass)
    {
        // La classe a changé (via carrousel ou autre) → rafraîchir toutes les zones
        ResetToDraft();
        RefreshLeftZone();
        RefreshRightZone();
        UpdateHeaders();
    }

    void OnDecksChanged()
    {
        RefreshLeftZone();
        UpdateNewDeckButtonState();
    }

    void OnCarouselClassConfirmed()
    {
        // Après confirmation dans le carrousel, rafraîchir le deckbuilder
        ResetToDraft();
        RefreshLeftZone();
        RefreshRightZone();
        UpdateHeaders();
    }

    // ════════════════════════════════════════════════════════════════════════
    // ÉTAT INITIAL
    // ════════════════════════════════════════════════════════════════════════

    void LoadInitialState()
    {
        var cls = HubManager.Instance?.SelectedClass;
        if (cls == null) return;

        // Charger le deck actif pour la classe courante
        var activeDeck = DeckSaveManager.Instance?.GetActiveDeckForClass(cls.classId);
        if (activeDeck != null)
        {
            LoadDeck(activeDeck);
        }
        else
        {
            // Aucun deck actif → brouillon vide
            ResetToDraft();
        }

        RefreshLeftZone();
        RefreshRightZone();
        UpdateHeaders();
    }

    void ResetToDraft()
    {
        _editingDeckId   = null;
        _editingSpells.Clear();

        // Générer un nom par défaut
        var cls = HubManager.Instance?.SelectedClass;
        if (cls != null)
        {
            int count = DeckSaveManager.Instance?.GetDeckCountForClass(cls.classId) ?? 0;
            _editingDeckName = $"Deck {count + 1}";
        }
        else
        {
            _editingDeckName = "Nouveau deck";
        }

        if (_deckNameField != null) _deckNameField.text = _editingDeckName;
        RefreshSlots();
        UpdateDeckCounter();
    }

    void LoadDeck(DeckSaveData deck)
    {
        _editingDeckId   = deck.deckId;
        _editingDeckName = deck.deckName;
        _editingSpells   = DeckSaveManager.GetSpellsFromIds(deck.spellIds);

        if (_deckNameField != null) _deckNameField.text = _editingDeckName;
        RefreshSlots();
        UpdateDeckCounter();

        // Mettre à jour le SelectedDeck volatil
        if (HubManager.Instance != null)
            HubManager.Instance.SelectedDeck = new List<SpellData>(_editingSpells);
    }

    // ════════════════════════════════════════════════════════════════════════
    // RAFRAÎCHISSEMENT DE L'UI
    // ════════════════════════════════════════════════════════════════════════

    void UpdateHeaders()
    {
        var cls = HubManager.Instance?.SelectedClass;
        string name = cls != null ? cls.displayName : "???";
        if (_leftHeaderLabel  != null) _leftHeaderLabel.text  = $"Decks {name}";
        if (_rightHeaderLabel != null) _rightHeaderLabel.text = "Sorts disponibles";
    }

    void RefreshSlots()
    {
        for (int i = 0; i < MAX_SPELLS; i++)
        {
            if (_slotGos[i] == null) continue;

            bool filled = i < _editingSpells.Count && _editingSpells[i] != null;
            var  spell  = filled ? _editingSpells[i] : null;

            // Icône
            var iconImg = _slotIcons[i];
            if (iconImg != null)
            {
                if (filled)
                {
                    Sprite spr = SpellIconLoader.GetIcon(spell.spellName);
                    if (spr == null) spr = spell.icon;
                    if (spr != null)
                    {
                        iconImg.sprite         = spr;
                        iconImg.preserveAspect = true;
                        iconImg.color          = Color.white;
                        iconImg.enabled        = true;
                    }
                    else
                    {
                        iconImg.enabled = false;
                    }
                }
                else
                {
                    iconImg.enabled = false;
                }
            }

            // Label "+"
            var plus = _slotGos[i].transform.Find("Plus");
            if (plus != null) plus.gameObject.SetActive(!filled);

            // Coût PA
            var costLbl = _slotCostLabels[i];
            if (costLbl != null)
            {
                costLbl.text    = filled ? $"{spell.paCost}PA" : "";
                costLbl.enabled = filled;
            }

            // Couleur de fond selon catégorie
            var slotImg = _slotGos[i].GetComponent<Image>();
            if (slotImg != null)
            {
                slotImg.color = filled ? CategoryColor(spell.deckCategory) * new Color(0.28f, 0.28f, 0.28f, 1f) + CardBg * 0.72f
                                       : new Color(0.15f, 0.15f, 0.20f, 1f);
            }
        }
    }

    void UpdateDeckCounter()
    {
        if (_deckCounterLabel == null) return;
        int n = _editingSpells.Count;
        string suffix = (_editingDeckId != null) ? "  —  <i>Modification d'un deck existant</i>" : "";
        _deckCounterLabel.text  = $"{n} / {MAX_SPELLS} sorts{suffix}";
        _deckCounterLabel.color = (n == MAX_SPELLS) ? new Color(0.3f, 0.85f, 0.35f, 1f) : new Color(0.9f, 0.65f, 0.2f, 1f);
        _deckCounterLabel.richText = true;
    }

    void RefreshLeftZone()
    {
        if (_deckListContainer == null) return;

        // Vider la liste
        foreach (Transform child in _deckListContainer.transform)
            Destroy(child.gameObject);

        var cls = HubManager.Instance?.SelectedClass;
        if (cls == null) return;

        var decks = DeckSaveManager.Instance?.GetDecksForClass(cls.classId);
        if (decks == null || decks.Count == 0)
        {
            var emptyLbl = MakeChild(_deckListContainer, "EmptyMsg").AddComponent<TextMeshProUGUI>();
            emptyLbl.text      = "Aucun deck sauvegardé.";
            emptyLbl.fontSize  = 12f;
            emptyLbl.color     = TextDim;
            emptyLbl.alignment = TextAlignmentOptions.Center;
            OracleUIImportantFont.Apply(emptyLbl);
            var emptyLE = _deckListContainer.transform.GetChild(0).gameObject.AddComponent<LayoutElement>();
            emptyLE.preferredHeight = 40f;
        }
        else
        {
            foreach (var deck in decks)
            {
                BuildDeckCard(_deckListContainer, deck);
            }
        }

        UpdateNewDeckButtonState();
    }

    void BuildDeckCard(GameObject parent, DeckSaveData deck)
    {
        var card   = MakeChild(parent, $"DeckCard_{deck.deckId}");
        var cardLE = card.AddComponent<LayoutElement>();
        cardLE.preferredHeight = 70f;
        cardLE.minHeight       = 70f;
        cardLE.flexibleHeight  = 0f;

        bool isActive = (_editingDeckId == deck.deckId);
        var cardImg   = card.AddComponent<Image>();
        cardImg.color = isActive ? CardBgSel : CardBg;

        // Hover via Button (pas d'onClick sur la card elle-même, mais highlight visuel)
        var cardBtn = card.AddComponent<Button>();
        cardBtn.targetGraphic = cardImg;
        ApplyColors(cardBtn,
            isActive ? CardBgSel : CardBg,
            isActive ? new Color(0.30f, 0.24f, 0.10f, 1f) : new Color(0.18f, 0.18f, 0.24f, 1f),
            isActive ? CardBgSel * 0.85f : CardBg * 0.85f);
        cardBtn.onClick.AddListener(() => { }); // bouton vide — hover uniquement

        var vlg = card.AddComponent<VerticalLayoutGroup>();
        vlg.childAlignment         = TextAnchor.UpperLeft;
        vlg.childForceExpandWidth  = true;
        vlg.childForceExpandHeight = false;
        vlg.childControlWidth      = true;
        vlg.childControlHeight     = true;
        vlg.spacing                = 2f;
        vlg.padding                = new RectOffset(8, 8, 6, 6);

        // Nom du deck (gras, 14, AccentGold si actif sinon TextWhite)
        var nameLblGo = MakeChild(card, "Name");
        var nameLblLE = nameLblGo.AddComponent<LayoutElement>();
        nameLblLE.preferredHeight = 20f;
        nameLblLE.flexibleHeight  = 0f;
        var nameLbl = MakeLabel(nameLblGo, deck.deckName, 14f, isActive ? AccentGold : TextWhite, noWrap: true);
        nameLbl.fontStyle = isActive ? FontStyles.Bold : FontStyles.Bold;
        Stretch(RT(nameLbl.gameObject));

        // Compteur sorts (petit, TextDim)
        int spellCount = deck.spellIds?.Count ?? 0;
        var countLblGo = MakeChild(card, "Count");
        var countLblLE = countLblGo.AddComponent<LayoutElement>();
        countLblLE.preferredHeight = 16f;
        countLblLE.flexibleHeight  = 0f;
        var countLbl = MakeLabel(countLblGo, $"{spellCount}/{MAX_SPELLS} sorts", 11f, TextDim, noWrap: true);
        Stretch(RT(countLbl.gameObject));

        // Boutons actions côte-à-côte
        var btnRow = MakeChild(card, "BtnRow");
        var btnRowLE = btnRow.AddComponent<LayoutElement>();
        btnRowLE.preferredHeight = 22f;
        btnRowLE.flexibleHeight  = 0f;
        var hhlg = btnRow.AddComponent<HorizontalLayoutGroup>();
        hhlg.childAlignment         = TextAnchor.MiddleLeft;
        hhlg.childForceExpandWidth  = false;
        hhlg.childForceExpandHeight = true;
        hhlg.childControlWidth      = true;
        hhlg.childControlHeight     = true;
        hhlg.spacing                = 6f;

        string capturedId   = deck.deckId;
        string capturedName = deck.deckName;

        // Bouton Charger (CardBgSel style)
        MakeFlatBtn(btnRow, "Charger", 62f, 20f,
            new Color(0.22f, 0.18f, 0.08f, 1f), AccentGold, 11f,
            () => OnLoadDeckClicked(capturedId));

        // Bouton Supprimer (rouge sombre)
        MakeFlatBtn(btnRow, "Suppr.", 52f, 20f,
            new Color(0.32f, 0.08f, 0.08f, 1f), new Color(0.95f, 0.55f, 0.55f, 1f), 11f,
            () => OnDeleteDeckClicked(capturedId, capturedName));
    }

    void UpdateNewDeckButtonState()
    {
        if (_newDeckBtn == null) return;
        var cls = HubManager.Instance?.SelectedClass;
        bool atLimit = cls != null && (DeckSaveManager.Instance?.GetDeckCountForClass(cls.classId) ?? 0) >= DeckSaveManager.MaxDecksPerClass;

        _newDeckBtn.interactable = !atLimit;
        if (_newDeckBtnImg  != null) _newDeckBtnImg.color  = atLimit ? BtnDisabled : BtnGreen;
        if (_newDeckBtnLbl  != null) _newDeckBtnLbl.color  = atLimit ? TextDisabled : TextWhite;
        if (_limitLabel     != null) _limitLabel.gameObject.SetActive(atLimit);
    }

    void RefreshRightZone()
    {
        if (_spellListContainer == null) return;

        // Vider
        foreach (Transform child in _spellListContainer.transform)
            Destroy(child.gameObject);

        var cls = HubManager.Instance?.SelectedClass;
        if (cls == null) return;

        // 3 sections : Attaques, Tactiques, Survie
        BuildSpellSection(_spellListContainer, "Attaques", cls.attackSpells,   CatAtk);
        BuildSpellSection(_spellListContainer, "Tactiques", cls.tacticSpells,  CatTac);
        BuildSpellSection(_spellListContainer, "Survie",    cls.survivalSpells, CatSur);
    }

    void BuildSpellSection(GameObject parent, string title, List<SpellData> spells, Color catColor)
    {
        if (spells == null || spells.Count == 0) return;

        // Titre de section
        var titleGo = MakeChild(parent, $"Section_{title}");
        var titleLE = titleGo.AddComponent<LayoutElement>();
        titleLE.preferredHeight = 20f;
        titleLE.minHeight       = 20f;
        titleLE.flexibleHeight  = 0f;
        var titleImg = titleGo.AddComponent<Image>();
        titleImg.color = catColor * new Color(0.5f, 0.5f, 0.5f, 1f);
        var titleLbl = MakeLabel(MakeChild(titleGo, "Lbl"), title.ToUpper(), 12f, TextWhite, noWrap: true);
        titleLbl.fontStyle = FontStyles.Bold;
        Stretch(RT(titleLbl.gameObject));

        foreach (var spell in spells)
        {
            if (spell == null) continue;
            BuildSpellRow(parent, spell, catColor);
        }
    }

    void BuildSpellRow(GameObject parent, SpellData spell, Color catColor)
    {
        var row   = MakeChild(parent, $"SpellRow_{spell.spellName}");
        var rowLE = row.AddComponent<LayoutElement>();
        rowLE.preferredHeight = 38f;
        rowLE.minHeight       = 38f;
        rowLE.flexibleHeight  = 0f;

        bool inDeck   = _editingSpells.Contains(spell);
        var  rowImg   = row.AddComponent<Image>();
        Color rowNormal    = inDeck ? catColor * new Color(0.22f, 0.22f, 0.22f, 1f) + CardBg * 0.5f : CardBgDim;
        Color rowHighlight = inDeck ? catColor * new Color(0.32f, 0.32f, 0.32f, 1f) + CardBg * 0.4f
                                    : new Color(0.14f, 0.14f, 0.18f, 0.9f);
        rowImg.color = rowNormal;

        var btn = row.AddComponent<Button>();
        btn.targetGraphic = rowImg;
        ApplyColors(btn, rowNormal, rowHighlight, rowNormal * 0.85f);

        var hhlg = row.AddComponent<HorizontalLayoutGroup>();
        hhlg.childAlignment         = TextAnchor.MiddleLeft;
        hhlg.childForceExpandWidth  = false;
        hhlg.childForceExpandHeight = true;
        hhlg.childControlWidth      = true;
        hhlg.childControlHeight     = true;
        hhlg.spacing                = 6f;
        hhlg.padding                = new RectOffset(6, 6, 4, 4);

        // Icône
        var iconGo  = MakeChild(row, "Icon");
        iconGo.AddComponent<LayoutElement>().preferredWidth = 40f;
        var iconImg = iconGo.AddComponent<Image>();
        iconImg.preserveAspect = true;
        Sprite spr = SpellIconLoader.GetIcon(spell.spellName);
        if (spr == null) spr = spell.icon;
        if (spr != null)
        {
            iconImg.sprite = spr;
            iconImg.color  = inDeck ? Color.white : new Color(0.7f, 0.7f, 0.7f, 1f);
        }
        else
        {
            iconImg.color = catColor * new Color(0.6f, 0.6f, 0.6f, 1f);
        }

        // Texte : nom + coût PA
        var textZone = MakeChild(row, "TextZone");
        textZone.AddComponent<LayoutElement>().flexibleWidth = 1f;
        var tvlg = textZone.AddComponent<VerticalLayoutGroup>();
        tvlg.childAlignment         = TextAnchor.MiddleLeft;
        tvlg.childForceExpandWidth  = true;
        tvlg.childForceExpandHeight = false;
        tvlg.childControlWidth      = true;
        tvlg.childControlHeight     = true;
        tvlg.spacing                = 1f;

        var nameLblGo = MakeChild(textZone, "Name");
        nameLblGo.AddComponent<LayoutElement>().preferredHeight = 18f;
        var nameLbl = MakeLabel(nameLblGo, spell.spellName, 12f, inDeck ? TextWhite : TextGray);
        nameLbl.fontStyle = inDeck ? FontStyles.Bold : FontStyles.Normal;
        Stretch(RT(nameLbl.gameObject));

        var costLblGo = MakeChild(textZone, "Cost");
        costLblGo.AddComponent<LayoutElement>().preferredHeight = 16f;
        var costLbl = MakeLabel(costLblGo, $"{spell.paCost} PA — portée {spell.rangeMin}-{spell.rangeMax}", 10f, inDeck ? AccentGold : TextDim);
        Stretch(RT(costLbl.gameObject));

        // Badge "✓" si dans le deck
        if (inDeck)
        {
            var checkGo = MakeChild(row, "Check");
            checkGo.AddComponent<LayoutElement>().preferredWidth = 20f;
            var checkLbl = MakeLabel(checkGo, "+", 16f, new Color(0.3f, 0.9f, 0.35f, 1f));
            Stretch(RT(checkLbl.gameObject));
        }

        // Gestion tooltip
        var trigger = row.AddComponent<UnityEngine.EventSystems.EventTrigger>();

        var enterEntry = new UnityEngine.EventSystems.EventTrigger.Entry();
        enterEntry.eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter;
        SpellData capturedSpell = spell;
        enterEntry.callback.AddListener((data) =>
        {
            var pd = (UnityEngine.EventSystems.PointerEventData)data;
            if (_tooltipCoroutine != null) StopCoroutine(_tooltipCoroutine);
            _tooltipCoroutine = StartCoroutine(ShowTooltipDelayed(capturedSpell, pd.position));
        });
        trigger.triggers.Add(enterEntry);

        var exitEntry = new UnityEngine.EventSystems.EventTrigger.Entry();
        exitEntry.eventID = UnityEngine.EventSystems.EventTriggerType.PointerExit;
        exitEntry.callback.AddListener((_) => HideTooltip());
        trigger.triggers.Add(exitEntry);

        btn.onClick.AddListener(() => OnSpellRowClicked(capturedSpell));
    }

    IEnumerator ShowTooltipDelayed(SpellData spell, Vector2 screenPos)
    {
        yield return new WaitForSeconds(TOOLTIP_DELAY);
        ShowTooltip(spell, screenPos);
        _tooltipCoroutine = null;
    }

    // ════════════════════════════════════════════════════════════════════════
    // HANDLERS
    // ════════════════════════════════════════════════════════════════════════

    void OnSlotClicked(int index)
    {
        if (index < 0 || index >= _editingSpells.Count) return;
        _editingSpells.RemoveAt(index);
        RefreshSlots();
        UpdateDeckCounter();
        RefreshRightZone();
    }

    void OnSpellRowClicked(SpellData spell)
    {
        if (spell == null) return;
        HideTooltip();

        if (_editingSpells.Contains(spell))
        {
            // Retirer du deck
            _editingSpells.Remove(spell);
        }
        else
        {
            // Ajouter au deck
            if (_editingSpells.Count >= MAX_SPELLS)
            {
                Debug.LogWarning("[DeckBuilderUI] Deck plein (15 sorts max) — impossible d'ajouter un sort supplémentaire.");
                ShowToast("Deck plein (15/15) !");
                return;
            }
            _editingSpells.Add(spell);
        }

        RefreshSlots();
        UpdateDeckCounter();
        RefreshRightZone();
    }

    void OnNewDeckClicked()
    {
        var cls = HubManager.Instance?.SelectedClass;
        if (cls == null) return;

        if (DeckSaveManager.Instance?.GetDeckCountForClass(cls.classId) >= DeckSaveManager.MaxDecksPerClass)
        {
            Debug.LogWarning("[DeckBuilderUI] Limite de decks atteinte.");
            return;
        }

        ResetToDraft();
        RefreshLeftZone();
    }

    void OnLoadDeckClicked(string deckId)
    {
        var deck = DeckSaveManager.Instance?.GetDeck(deckId);
        if (deck == null) return;

        DeckSaveManager.Instance.SetActiveDeck(deckId);
        LoadDeck(deck);
        RefreshLeftZone();
        RefreshRightZone();
    }

    void OnDeleteDeckClicked(string deckId, string deckName)
    {
        ShowConfirmPopup($"Supprimer le deck\n'{deckName}' ?", () =>
        {
            bool wasActive = (_editingDeckId == deckId);
            DeckSaveManager.Instance?.DeleteDeck(deckId);
            // OnDecksChanged sera déclenché par DeleteDeck → SaveNow → OnDecksChanged
            if (wasActive)
            {
                // Le deck édité vient d'être supprimé → reset en brouillon
                ResetToDraft();
                RefreshRightZone();
            }
        });
    }

    void OnChangeClassClicked()
    {
        ClassCarouselUI.Show();
    }

    void OnSaveClicked()
    {
        if (_isSaving) return;

        var cls = HubManager.Instance?.SelectedClass;
        if (cls == null)
        {
            Debug.LogWarning("[DeckBuilderUI] Impossible de sauvegarder : aucune classe sélectionnée.");
            return;
        }

        string name = string.IsNullOrWhiteSpace(_editingDeckName) ? $"Deck" : _editingDeckName.Trim();

        // Anti-spam : désactiver le bouton pendant la sauvegarde
        _isSaving = true;
        if (_saveBtn != null)      _saveBtn.interactable    = false;
        if (_saveBtnLabel != null) _saveBtnLabel.text       = "Sauvegarde...";

        bool success = false;
        if (_editingDeckId != null)
        {
            // Mettre à jour le deck existant
            success = DeckSaveManager.Instance?.UpdateDeck(_editingDeckId, name, _editingSpells) ?? false;
            if (success) DeckSaveManager.Instance?.SetActiveDeck(_editingDeckId);
        }
        else
        {
            // Créer un nouveau deck
            string newId = DeckSaveManager.Instance?.CreateDeck(name, cls.classId, _editingSpells);
            if (!string.IsNullOrEmpty(newId))
            {
                _editingDeckId = newId;
                DeckSaveManager.Instance?.SetActiveDeck(newId);
                success = true;
            }
        }

        // Mettre à jour le deck volatil pour CombatInitializer
        if (HubManager.Instance != null)
            HubManager.Instance.SelectedDeck = new List<SpellData>(_editingSpells);

        // Feedback visuel
        if (success)
        {
            ShowToast("Deck sauvegardé", 2f);
            OnDeckSaved?.Invoke();
            RefreshLeftZone();
        }
        else
        {
            ShowToast("Erreur de sauvegarde !", 2f);
        }

        // Réactiver le bouton après un bref délai
        StartCoroutine(ReEnableSaveBtn());
    }

    IEnumerator ReEnableSaveBtn()
    {
        yield return new WaitForSeconds(0.5f);
        _isSaving = false;
        if (_saveBtn != null)      _saveBtn.interactable = true;
        if (_saveBtnLabel != null) _saveBtnLabel.text    = "Sauvegarder";
    }

    // ════════════════════════════════════════════════════════════════════════
    // ANIMATION D'ENTRÉE / SORTIE
    // ════════════════════════════════════════════════════════════════════════

    void AnimateIn()
    {
        _canvasGroup.alpha = 0f;
        _panelRoot.localScale = Vector3.one * 0.95f;

        _canvasGroup.DOFade(1f, ANIM_DUR).SetEase(Ease.OutQuad);
        _panelRoot.DOScale(1f, ANIM_DUR).SetEase(Ease.OutBack);
    }

    void CloseUI()
    {
        DOTween.Kill(_canvasGroup);
        DOTween.Kill(_panelRoot);

        _canvasGroup.DOFade(0f, ANIM_DUR).SetEase(Ease.InQuad);
        _panelRoot.DOScale(0.95f, ANIM_DUR).SetEase(Ease.InQuad)
            .OnComplete(() => Destroy(gameObject));
    }

    // ════════════════════════════════════════════════════════════════════════
    // HELPERS UI
    // ════════════════════════════════════════════════════════════════════════

    static GameObject MakeChild(GameObject parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent.transform, false);
        return go;
    }

    static RectTransform RT(GameObject go) => go.GetComponent<RectTransform>();

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    static TextMeshProUGUI MakeLabel(GameObject go, string text, float size, Color color, bool noWrap = false)
    {
        var tmp = go.GetComponent<TextMeshProUGUI>() ?? go.AddComponent<TextMeshProUGUI>();
        tmp.text                = text;
        tmp.fontSize            = size;
        tmp.color               = color;
        tmp.alignment           = TextAlignmentOptions.MidlineLeft;
        tmp.raycastTarget       = false;
        tmp.enableWordWrapping  = !noWrap;
        OracleUIImportantFont.Apply(tmp);
        return tmp;
    }

    static void MakeHSep(GameObject parent, Color color)
    {
        var sep   = MakeChild(parent, "Sep");
        var sepLE = sep.AddComponent<LayoutElement>();
        sepLE.preferredHeight = 1f;
        sepLE.minHeight       = 1f;
        sep.AddComponent<Image>().color = color;
    }

    /// <summary>
    /// Crée un séparateur vertical de 2px en overlay absolu sur le parent.
    /// xAnchor : position relative 0-1 sur la largeur du parent.
    /// </summary>
    static void BuildVerticalSeparator(GameObject parent, float xAnchor)
    {
        var sep   = MakeChild(parent, $"VSep_{xAnchor:F3}");
        var rt    = RT(sep);
        rt.anchorMin        = new Vector2(xAnchor, 0f);
        rt.anchorMax        = new Vector2(xAnchor, 1f);
        rt.pivot            = new Vector2(0.5f, 0.5f);
        rt.sizeDelta        = new Vector2(2f, 0f);
        rt.anchoredPosition = Vector2.zero;
        sep.AddComponent<Image>().color = new Color(AccentGold.r, AccentGold.g, AccentGold.b, 0.35f);
    }

    static GameObject MakeFlatBtn(GameObject parent, string label, float w, float h,
                                   Color bgColor, Color textColor, float fontSize, System.Action onClick)
    {
        var go  = MakeChild(parent, label + "Btn");
        var le  = go.AddComponent<LayoutElement>();
        le.preferredWidth  = w;
        le.preferredHeight = h;
        le.minWidth        = w;
        le.minHeight       = h;

        var img = go.AddComponent<Image>();
        img.color = bgColor;
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        ApplyColors(btn, bgColor, bgColor * 1.2f, bgColor * 0.8f);

        var lbl = MakeLabel(MakeChild(go, "Lbl"), label, fontSize, textColor, noWrap: true);
        lbl.alignment     = TextAlignmentOptions.Center;
        lbl.raycastTarget = false;
        Stretch(RT(lbl.gameObject));

        if (onClick != null) btn.onClick.AddListener(() => onClick());
        return go;
    }

    static void ApplyColors(Button btn, Color normal, Color highlighted, Color pressed)
    {
        var cb = btn.colors;
        cb.normalColor      = normal;
        cb.highlightedColor = highlighted;
        cb.pressedColor     = pressed;
        cb.selectedColor    = highlighted;
        cb.disabledColor    = new Color(normal.r * 0.5f, normal.g * 0.5f, normal.b * 0.5f, normal.a * 0.7f);
        cb.colorMultiplier  = 1f;
        btn.colors          = cb;
    }

    static Color CategoryColor(SpellDeckCategory cat)
    {
        switch (cat)
        {
            case SpellDeckCategory.Attack:   return CatAtk;
            case SpellDeckCategory.Tactic:   return CatTac;
            case SpellDeckCategory.Survival: return CatSur;
            default: return Color.gray;
        }
    }

    static void EnsureEventSystem()
    {
        if (UnityEngine.EventSystems.EventSystem.current == null)
        {
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<UnityEngine.EventSystems.EventSystem>();
            esGo.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
        }
    }
}
