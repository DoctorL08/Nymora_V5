using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;

/// <summary>
/// Carrousel de sélection de classe pour Nymora.
/// Construit procéduralement un Canvas overlay avec panneau central + tuiles latérales.
/// Utilise DOTween pour les transitions slide/fade.
/// Usage :
///   ClassCarouselUI.Show();   // ouvre le carrousel
///   ClassCarouselUI.Hide();   // ferme sans changer la classe
///   ClassCarouselUI.OnClassConfirmed += ...;  // abonnement
/// </summary>
public class ClassCarouselUI : MonoBehaviour
{
    // ── Palette Oracle (miroir HubHUD) ────────────────────────────────────────
    static readonly Color BgDark     = new Color(0.05f, 0.05f, 0.08f, 1.00f);
    static readonly Color BgMedium   = new Color(0.10f, 0.10f, 0.14f, 1.00f);
    static readonly Color AccentGold = new Color(0.788f, 0.659f, 0.298f, 1f);
    static readonly Color TextWhite  = Color.white;
    static readonly Color TextGray   = new Color(0.78f, 0.78f, 0.78f, 1f);
    static readonly Color TextDim    = new Color(0.42f, 0.42f, 0.45f, 1f);
    static readonly Color CatAtk     = new Color(0.75f, 0.25f, 0.20f, 1f);
    static readonly Color CatTac     = new Color(0.25f, 0.45f, 0.75f, 1f);
    static readonly Color CatSur     = new Color(0.25f, 0.65f, 0.30f, 1f);
    static readonly Color BtnConfirm = new Color(0.25f, 0.60f, 0.28f, 1f);
    static readonly Color BtnCancel  = new Color(0.22f, 0.22f, 0.26f, 1f);
    static readonly Color OverlayBg  = new Color(0f, 0f, 0f, 0.92f);

    // ── Transition ────────────────────────────────────────────────────────────
    const float ANIM_DURATION = 0.3f;
    const float SLIDE_DISTANCE = 600f;  // px de déplacement horizontal pour le slide

    // ── Événement public ──────────────────────────────────────────────────────
    /// <summary>Déclenché quand l'utilisateur confirme sa sélection de classe.</summary>
    public static event System.Action OnClassConfirmed;

    // ── État statique ─────────────────────────────────────────────────────────
    static ClassCarouselUI _instance;
    public static bool IsOpen => _instance != null;

    // ── Classes disponibles ───────────────────────────────────────────────────
    // Uniquement les 3 classes implémentées — les autres sont exclues si LoadClassById retourne null
    static readonly NymoraClassId[] _candidateIds =
    {
        NymoraClassId.Soulrender,
        NymoraClassId.Ghostra,
        NymoraClassId.Necram
    };

    List<ClassData> _availableClasses = new List<ClassData>();
    int             _currentIndex     = 0;

    // ── UI Refs ───────────────────────────────────────────────────────────────
    Canvas          _canvas;
    RectTransform   _panelRoot;

    // Tuile centrale
    RectTransform   _centerTile;
    ClassPreviewAnimator _centerAnimator;
    TextMeshProUGUI _centerClassName;
    TextMeshProUGUI _centerLore;
    TextMeshProUGUI _centerPassiveName;
    TextMeshProUGUI _centerPassiveMechanic;
    TextMeshProUGUI _centerSpellsLabel;
    TextMeshProUGUI _centerSignatureName;
    TextMeshProUGUI _centerSignatureDesc;
    TextMeshProUGUI _centerStagesText;

    // Tuiles latérales
    RectTransform   _leftTile;
    Image           _leftSprite;
    TextMeshProUGUI _leftClassName;
    ClassPreviewAnimator _leftAnimator;

    RectTransform   _rightTile;
    Image           _rightSprite;
    TextMeshProUGUI _rightClassName;
    ClassPreviewAnimator _rightAnimator;

    // Bloc personnage (conteneur center)
    RectTransform   _charBlock;

    // Verrou d'animation
    bool _isAnimating = false;

    // ════════════════════════════════════════════════════════════════════════════
    // STATIC API
    // ════════════════════════════════════════════════════════════════════════════

    public static void Show()
    {
        if (IsOpen) return;

        EnsureEventSystem();

        var go = new GameObject("ClassCarouselUI");
        _instance = go.AddComponent<ClassCarouselUI>();
    }

    public static void Hide()
    {
        if (_instance != null)
            Destroy(_instance.gameObject);
    }

    // ════════════════════════════════════════════════════════════════════════════
    // LIFECYCLE
    // ════════════════════════════════════════════════════════════════════════════

    void Awake()
    {
        // Charger les classes disponibles (uniquement celles dont le LoadClassById retourne non-null)
        foreach (var id in _candidateIds)
        {
            var cls = HubManager.LoadClassById(id);
            if (cls != null)
                _availableClasses.Add(cls);
        }

        if (_availableClasses.Count == 0)
        {
            Debug.LogWarning("[ClassCarouselUI] Aucune classe disponible — fermeture.");
            Destroy(gameObject);
            return;
        }

        // Partir de la classe actuellement sélectionnée dans HubManager
        if (HubManager.Instance != null && HubManager.Instance.SelectedClass != null)
        {
            int startIdx = _availableClasses.FindIndex(c => c.classId == HubManager.Instance.SelectedClass.classId);
            if (startIdx >= 0)
                _currentIndex = startIdx;
        }

        BuildUI();
        RefreshUI();
    }

    void OnDestroy()
    {
        // Kill tous les tweens pour éviter les leaks (par target + par ID de séquence)
        if (_panelRoot != null)
            DOTween.Kill(_panelRoot);
        if (_centerTile != null)
            DOTween.Kill(_centerTile);
        if (_leftTile != null)
            DOTween.Kill(_leftTile);
        if (_rightTile != null)
            DOTween.Kill(_rightTile);
        DOTween.Kill("CarouselSlide");

        _instance = null;
    }

    // ════════════════════════════════════════════════════════════════════════════
    // CONSTRUCTION UI
    // ════════════════════════════════════════════════════════════════════════════

    void BuildUI()
    {
        // ── Canvas overlay ────────────────────────────────────────────────────
        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode   = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 500;

        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode         = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode     = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight  = 0.5f;

        gameObject.AddComponent<GraphicRaycaster>();

        // ── Fond noir 70% ──────────────────────────────────────────────────────
        var overlayGo = MakeChild(gameObject, "Overlay");
        Stretch(RT(overlayGo));
        overlayGo.AddComponent<Image>().color = OverlayBg;

        // Bloquer les clics vers le dessous
        var blocker = overlayGo.AddComponent<Button>();
        blocker.onClick.AddListener(() => { /* absorbe les clics */ });
        blocker.targetGraphic = overlayGo.GetComponent<Image>();

        // ── Panneau principal (80% écran) ─────────────────────────────────────
        var panelGo = MakeChild(gameObject, "CarouselPanel");
        _panelRoot  = RT(panelGo);
        _panelRoot.anchorMin        = new Vector2(0.10f, 0.08f);
        _panelRoot.anchorMax        = new Vector2(0.90f, 0.92f);
        _panelRoot.offsetMin        = Vector2.zero;
        _panelRoot.offsetMax        = Vector2.zero;
        panelGo.AddComponent<Image>().color = BgDark;

        // ── Titre du panneau ──────────────────────────────────────────────────
        var titleGo = MakeChild(panelGo, "Title");
        var titleRt = RT(titleGo);
        titleRt.anchorMin        = new Vector2(0f, 0.88f);
        titleRt.anchorMax        = new Vector2(1f, 1.00f);
        titleRt.offsetMin        = new Vector2(20f, 0f);
        titleRt.offsetMax        = new Vector2(-20f, 0f);
        var titleTmp             = titleGo.AddComponent<TextMeshProUGUI>();
        titleTmp.text            = "Sélection de classe";
        titleTmp.fontSize        = 28f;
        titleTmp.alignment       = TextAlignmentOptions.Center;
        titleTmp.color           = AccentGold;
        OracleUIImportantFont.Apply(titleTmp);

        // ── Zone des 3 tuiles (0% → 88% hauteur du panel) ─────────────────────
        var tilesZoneGo = MakeChild(panelGo, "TilesZone");
        var tilesZoneRt = RT(tilesZoneGo);
        tilesZoneRt.anchorMin = new Vector2(0f,  0.12f);
        tilesZoneRt.anchorMax = new Vector2(1f,  0.88f);
        tilesZoneRt.offsetMin = new Vector2(10f, 0f);
        tilesZoneRt.offsetMax = new Vector2(-10f, 0f);
        // overflow masqué pour les slides
        tilesZoneGo.AddComponent<RectMask2D>();

        // ── Tuile gauche (15% largeur) ─────────────────────────────────────────
        var leftGo = MakeChild(tilesZoneGo, "LeftTile");
        _leftTile  = RT(leftGo);
        _leftTile.anchorMin = new Vector2(0f,    0f);
        _leftTile.anchorMax = new Vector2(0.18f, 1f);
        _leftTile.offsetMin = new Vector2(4f,  10f);
        _leftTile.offsetMax = new Vector2(-4f, -10f);
        var leftBg = leftGo.AddComponent<Image>();
        leftBg.color = new Color(0.08f, 0.08f, 0.11f, 0.70f);
        BuildLeftTile(leftGo);
        MakeClickable(leftGo, () => CycleClass(-1));

        // ── Tuile centrale (60% largeur, centrée) ─────────────────────────────
        var centerGo = MakeChild(tilesZoneGo, "CenterTile");
        _centerTile  = RT(centerGo);
        _centerTile.anchorMin = new Vector2(0.20f, 0f);
        _centerTile.anchorMax = new Vector2(0.80f, 1f);
        _centerTile.offsetMin = new Vector2(4f,  10f);
        _centerTile.offsetMax = new Vector2(-4f, -10f);
        centerGo.AddComponent<Image>().color = BgMedium;
        BuildCenterTile(centerGo);

        // ── Tuile droite (15% largeur) ─────────────────────────────────────────
        var rightGo = MakeChild(tilesZoneGo, "RightTile");
        _rightTile  = RT(rightGo);
        _rightTile.anchorMin = new Vector2(0.82f, 0f);
        _rightTile.anchorMax = new Vector2(1.00f, 1f);
        _rightTile.offsetMin = new Vector2(4f,  10f);
        _rightTile.offsetMax = new Vector2(-4f, -10f);
        var rightBg = rightGo.AddComponent<Image>();
        rightBg.color = new Color(0.08f, 0.08f, 0.11f, 0.70f);
        BuildRightTile(rightGo);
        MakeClickable(rightGo, () => CycleClass(+1));

        // ── Flèches navigation (extrémités gauche/droite) ─────────────────────
        BuildNavArrow(panelGo, isLeft: true,  onClick: () => CycleClass(-1));
        BuildNavArrow(panelGo, isLeft: false, onClick: () => CycleClass(+1));

        // ── Boutons bas ────────────────────────────────────────────────────────
        BuildBottomButtons(panelGo);
    }

    void BuildCenterTile(GameObject parent)
    {
        // ── Bloc personnage en haut ────────────────────────────────────────────
        _charBlock = RT(MakeChild(parent, "CharBlock"));
        _charBlock.anchorMin = new Vector2(0.20f, 0.74f);
        _charBlock.anchorMax = new Vector2(0.80f, 1.00f);
        _charBlock.offsetMin = Vector2.zero;
        _charBlock.offsetMax = Vector2.zero;

        // Sprite IDLE animé
        var spriteGo = MakeChild(_charBlock.gameObject, "CharSprite");
        var spriteRt = RT(spriteGo);
        spriteRt.anchorMin        = new Vector2(0.15f, 0.20f);
        spriteRt.anchorMax        = new Vector2(0.85f, 0.95f);
        spriteRt.offsetMin        = Vector2.zero;
        spriteRt.offsetMax        = Vector2.zero;
        var spriteImg             = spriteGo.AddComponent<Image>();
        spriteImg.preserveAspect  = true;
        spriteImg.color           = Color.white;
        _centerAnimator           = spriteGo.AddComponent<ClassPreviewAnimator>();

        // Flèches direction (sous le perso)
        var dirBlock   = MakeChild(_charBlock.gameObject, "DirBlock");
        var dirBlockRt = RT(dirBlock);
        dirBlockRt.anchorMin = new Vector2(0f, 0f);
        dirBlockRt.anchorMax = new Vector2(1f, 0.18f);
        dirBlockRt.offsetMin = Vector2.zero;
        dirBlockRt.offsetMax = Vector2.zero;
        BuildDirectionArrows(dirBlock);

        // ── Nom de classe ──────────────────────────────────────────────────────
        var nameGo = MakeChild(parent, "ClassName");
        var nameRt = RT(nameGo);
        nameRt.anchorMin = new Vector2(0f, 0.66f);
        nameRt.anchorMax = new Vector2(1f, 0.74f);
        nameRt.offsetMin = new Vector2(12f, 0f);
        nameRt.offsetMax = new Vector2(-12f, 0f);
        _centerClassName         = nameGo.AddComponent<TextMeshProUGUI>();
        _centerClassName.fontSize = 26f;
        _centerClassName.fontStyle = FontStyles.Bold;
        _centerClassName.alignment = TextAlignmentOptions.Center;
        _centerClassName.color     = AccentGold;
        OracleUIImportantFont.Apply(_centerClassName);

        // ── Lore (zone élargie pour afficher tout le texte) ────────────────────
        var loreGo = MakeChild(parent, "Lore");
        var loreRt = RT(loreGo);
        loreRt.anchorMin = new Vector2(0f, 0.50f);
        loreRt.anchorMax = new Vector2(1f, 0.66f);
        loreRt.offsetMin = new Vector2(16f, 4f);
        loreRt.offsetMax = new Vector2(-16f, -4f);
        _centerLore                  = loreGo.AddComponent<TextMeshProUGUI>();
        _centerLore.fontSize         = 14f;
        _centerLore.alignment        = TextAlignmentOptions.Top;
        _centerLore.color            = new Color(0.85f, 0.85f, 0.88f, 1f);
        _centerLore.enableWordWrapping = true;
        _centerLore.overflowMode     = TextOverflowModes.Truncate;

        // ── Passif (header + mécanique) ────────────────────────────────────────
        var passiveBlock = MakeChild(parent, "PassiveBlock");
        var passiveBlockRt = RT(passiveBlock);
        passiveBlockRt.anchorMin = new Vector2(0f, 0.40f);
        passiveBlockRt.anchorMax = new Vector2(1f, 0.50f);
        passiveBlockRt.offsetMin = new Vector2(16f, 0f);
        passiveBlockRt.offsetMax = new Vector2(-16f, 0f);

        var passiveLabelGo = MakeChild(passiveBlock, "PassiveLabel");
        var plRt           = RT(passiveLabelGo);
        plRt.anchorMin     = new Vector2(0f, 0.55f);
        plRt.anchorMax     = new Vector2(1f, 1f);
        plRt.offsetMin     = Vector2.zero;
        plRt.offsetMax     = Vector2.zero;
        _centerPassiveName         = passiveLabelGo.AddComponent<TextMeshProUGUI>();
        _centerPassiveName.fontSize = 16f;
        _centerPassiveName.fontStyle = FontStyles.Bold;
        _centerPassiveName.alignment = TextAlignmentOptions.MidlineLeft;
        _centerPassiveName.color     = AccentGold;
        OracleUIImportantFont.Apply(_centerPassiveName);

        var passiveMechGo = MakeChild(passiveBlock, "PassiveMechanic");
        var pmRt          = RT(passiveMechGo);
        pmRt.anchorMin    = new Vector2(0f, 0f);
        pmRt.anchorMax    = new Vector2(1f, 0.55f);
        pmRt.offsetMin    = Vector2.zero;
        pmRt.offsetMax    = Vector2.zero;
        _centerPassiveMechanic         = passiveMechGo.AddComponent<TextMeshProUGUI>();
        _centerPassiveMechanic.fontSize = 13f;
        _centerPassiveMechanic.alignment = TextAlignmentOptions.TopLeft;
        _centerPassiveMechanic.color     = new Color(0.82f, 0.82f, 0.85f, 1f);
        _centerPassiveMechanic.enableWordWrapping = true;
        _centerPassiveMechanic.overflowMode = TextOverflowModes.Ellipsis;

        // ── Bloc info (Paliers gauche / Sort signature droite) ─────────────────
        var infoBlock = MakeChild(parent, "InfoBlock");
        var infoBlockRt = RT(infoBlock);
        infoBlockRt.anchorMin = new Vector2(0.04f, 0.07f);
        infoBlockRt.anchorMax = new Vector2(0.96f, 0.40f);
        infoBlockRt.offsetMin = Vector2.zero;
        infoBlockRt.offsetMax = Vector2.zero;
        var infoBg = infoBlock.AddComponent<UnityEngine.UI.Image>();
        infoBg.color = new Color(0.10f, 0.07f, 0.04f, 0.85f);

        // Bordure dorée 2px en haut
        var infoBorderGo = MakeChild(infoBlock, "InfoBorderTop");
        var infoBorderRt = RT(infoBorderGo);
        infoBorderRt.anchorMin = new Vector2(0f, 1f);
        infoBorderRt.anchorMax = new Vector2(1f, 1f);
        infoBorderRt.pivot     = new Vector2(0.5f, 1f);
        infoBorderRt.sizeDelta = new Vector2(0f, 2f);
        infoBorderRt.anchoredPosition = Vector2.zero;
        infoBorderGo.AddComponent<UnityEngine.UI.Image>().color = AccentGold;

        // Séparateur vertical doré au milieu (2px)
        var sepGo = MakeChild(infoBlock, "VerticalSep");
        var sepRt = RT(sepGo);
        sepRt.anchorMin        = new Vector2(0.5f, 0.05f);
        sepRt.anchorMax        = new Vector2(0.5f, 0.95f);
        sepRt.pivot            = new Vector2(0.5f, 0.5f);
        sepRt.sizeDelta        = new Vector2(2f, 0f);
        sepRt.anchoredPosition = Vector2.zero;
        sepGo.AddComponent<UnityEngine.UI.Image>().color = new Color(AccentGold.r, AccentGold.g, AccentGold.b, 0.55f);

        // ── Colonne GAUCHE : Paliers ───────────────────────────────────────────
        var leftCol = MakeChild(infoBlock, "StagesCol");
        var leftRt  = RT(leftCol);
        leftRt.anchorMin = new Vector2(0f, 0f);
        leftRt.anchorMax = new Vector2(0.5f, 1f);
        leftRt.offsetMin = new Vector2(10f, 6f);
        leftRt.offsetMax = new Vector2(-8f, -6f);

        var stagesHeaderGo = MakeChild(leftCol, "StagesHeader");
        var shRt = RT(stagesHeaderGo);
        shRt.anchorMin = new Vector2(0f, 0.85f);
        shRt.anchorMax = new Vector2(1f, 1f);
        shRt.offsetMin = Vector2.zero;
        shRt.offsetMax = Vector2.zero;
        var stagesHdr = stagesHeaderGo.AddComponent<TextMeshProUGUI>();
        stagesHdr.text      = "Paliers du passif";
        stagesHdr.fontSize  = 14f;
        stagesHdr.fontStyle = FontStyles.Bold;
        stagesHdr.alignment = TextAlignmentOptions.MidlineLeft;
        stagesHdr.color     = AccentGold;
        OracleUIImportantFont.Apply(stagesHdr);

        var stagesTextGo = MakeChild(leftCol, "StagesText");
        var stRt = RT(stagesTextGo);
        stRt.anchorMin = new Vector2(0f, 0f);
        stRt.anchorMax = new Vector2(1f, 0.85f);
        stRt.offsetMin = new Vector2(0f, 0f);
        stRt.offsetMax = new Vector2(0f, -2f);
        _centerStagesText                  = stagesTextGo.AddComponent<TextMeshProUGUI>();
        _centerStagesText.fontSize         = 12f;
        _centerStagesText.alignment        = TextAlignmentOptions.TopLeft;
        _centerStagesText.color            = new Color(0.85f, 0.85f, 0.88f, 1f);
        _centerStagesText.enableWordWrapping = true;
        _centerStagesText.richText         = true;

        // ── Colonne DROITE : Sort signature ────────────────────────────────────
        var rightCol = MakeChild(infoBlock, "SigCol");
        var rightRt  = RT(rightCol);
        rightRt.anchorMin = new Vector2(0.5f, 0f);
        rightRt.anchorMax = new Vector2(1f, 1f);
        rightRt.offsetMin = new Vector2(8f, 6f);
        rightRt.offsetMax = new Vector2(-10f, -6f);

        var sigHeaderGo = MakeChild(rightCol, "SigHeader");
        var sigHRt = RT(sigHeaderGo);
        sigHRt.anchorMin = new Vector2(0f, 0.85f);
        sigHRt.anchorMax = new Vector2(1f, 1f);
        sigHRt.offsetMin = Vector2.zero;
        sigHRt.offsetMax = Vector2.zero;
        var sigHdr = sigHeaderGo.AddComponent<TextMeshProUGUI>();
        sigHdr.text      = "Sort signature";
        sigHdr.fontSize  = 14f;
        sigHdr.fontStyle = FontStyles.Bold;
        sigHdr.alignment = TextAlignmentOptions.MidlineLeft;
        sigHdr.color     = AccentGold;
        OracleUIImportantFont.Apply(sigHdr);

        var sigNameGo = MakeChild(rightCol, "SigName");
        var sigNRt = RT(sigNameGo);
        sigNRt.anchorMin = new Vector2(0f, 0.66f);
        sigNRt.anchorMax = new Vector2(1f, 0.85f);
        sigNRt.offsetMin = new Vector2(0f, 0f);
        sigNRt.offsetMax = new Vector2(0f, -2f);
        _centerSignatureName = sigNameGo.AddComponent<TextMeshProUGUI>();
        _centerSignatureName.fontSize = 16f;
        _centerSignatureName.fontStyle = FontStyles.Bold;
        _centerSignatureName.alignment = TextAlignmentOptions.MidlineLeft;
        _centerSignatureName.color     = new Color(0.98f, 0.88f, 0.55f, 1f);
        OracleUIImportantFont.Apply(_centerSignatureName);

        var sigDescGo = MakeChild(rightCol, "SigDesc");
        var sigDRt = RT(sigDescGo);
        sigDRt.anchorMin = new Vector2(0f, 0f);
        sigDRt.anchorMax = new Vector2(1f, 0.66f);
        sigDRt.offsetMin = new Vector2(0f, 0f);
        sigDRt.offsetMax = new Vector2(0f, 0f);
        _centerSignatureDesc                  = sigDescGo.AddComponent<TextMeshProUGUI>();
        _centerSignatureDesc.fontSize         = 12f;
        _centerSignatureDesc.alignment        = TextAlignmentOptions.TopLeft;
        _centerSignatureDesc.color            = new Color(0.85f, 0.85f, 0.88f, 1f);
        _centerSignatureDesc.enableWordWrapping = true;
        _centerSignatureDesc.overflowMode     = TextOverflowModes.Truncate;

        // ── Aperçu sorts (chips) en bas ────────────────────────────────────────
        var spellsGo = MakeChild(parent, "SpellsPreview");
        var spellsRt = RT(spellsGo);
        spellsRt.anchorMin = new Vector2(0f, 0f);
        spellsRt.anchorMax = new Vector2(1f, 0.07f);
        spellsRt.offsetMin = new Vector2(10f, 2f);
        spellsRt.offsetMax = new Vector2(-10f, 0f);
        _centerSpellsLabel = spellsGo.AddComponent<TextMeshProUGUI>();
        _centerSpellsLabel.fontSize = 11f;
        _centerSpellsLabel.alignment = TextAlignmentOptions.Center;
        _centerSpellsLabel.color = TextGray;
    }

    void BuildDirectionArrows(GameObject parent)
    {
        // Flèche gauche (cycle direction ←)
        var leftArrowGo  = MakeChild(parent, "DirLeft");
        var leftArrowRt  = RT(leftArrowGo);
        leftArrowRt.anchorMin = new Vector2(0.25f, 0.1f);
        leftArrowRt.anchorMax = new Vector2(0.45f, 0.9f);
        leftArrowRt.offsetMin = Vector2.zero;
        leftArrowRt.offsetMax = Vector2.zero;
        BuildIconButton(leftArrowGo, "←", 20f, TextWhite,
            new Color(0.15f, 0.15f, 0.20f, 0.80f),
            () => _centerAnimator?.CycleDirection(-1));

        // Flèche droite (cycle direction →)
        var rightArrowGo = MakeChild(parent, "DirRight");
        var rightArrowRt = RT(rightArrowGo);
        rightArrowRt.anchorMin = new Vector2(0.55f, 0.1f);
        rightArrowRt.anchorMax = new Vector2(0.75f, 0.9f);
        rightArrowRt.offsetMin = Vector2.zero;
        rightArrowRt.offsetMax = Vector2.zero;
        BuildIconButton(rightArrowGo, "→", 20f, TextWhite,
            new Color(0.15f, 0.15f, 0.20f, 0.80f),
            () => _centerAnimator?.CycleDirection(+1));
    }

    void BuildLeftTile(GameObject parent)
    {
        // Sprite (1ère frame, alpha 0.5)
        var spriteGo = MakeChild(parent, "LeftSprite");
        var spriteRt = RT(spriteGo);
        spriteRt.anchorMin       = new Vector2(0.05f, 0.30f);
        spriteRt.anchorMax       = new Vector2(0.95f, 0.90f);
        spriteRt.offsetMin       = Vector2.zero;
        spriteRt.offsetMax       = Vector2.zero;
        _leftSprite              = spriteGo.AddComponent<Image>();
        _leftSprite.color        = new Color(1f, 1f, 1f, 0.50f);
        _leftSprite.preserveAspect = true;
        _leftAnimator            = spriteGo.AddComponent<ClassPreviewAnimator>();

        // Nom de classe
        var nameGo = MakeChild(parent, "LeftName");
        var nameRt = RT(nameGo);
        nameRt.anchorMin = new Vector2(0f, 0.88f);
        nameRt.anchorMax = new Vector2(1f, 1.00f);
        nameRt.offsetMin = new Vector2(4f, 0f);
        nameRt.offsetMax = new Vector2(-4f, 0f);
        _leftClassName         = nameGo.AddComponent<TextMeshProUGUI>();
        _leftClassName.fontSize = 16f;
        _leftClassName.alignment = TextAlignmentOptions.Center;
        _leftClassName.color    = TextGray;
        OracleUIImportantFont.Apply(_leftClassName);
    }

    void BuildRightTile(GameObject parent)
    {
        // Sprite (1ère frame, alpha 0.5)
        var spriteGo = MakeChild(parent, "RightSprite");
        var spriteRt = RT(spriteGo);
        spriteRt.anchorMin        = new Vector2(0.05f, 0.30f);
        spriteRt.anchorMax        = new Vector2(0.95f, 0.90f);
        spriteRt.offsetMin        = Vector2.zero;
        spriteRt.offsetMax        = Vector2.zero;
        _rightSprite              = spriteGo.AddComponent<Image>();
        _rightSprite.color        = new Color(1f, 1f, 1f, 0.50f);
        _rightSprite.preserveAspect = true;
        _rightAnimator            = spriteGo.AddComponent<ClassPreviewAnimator>();

        // Nom de classe
        var nameGo = MakeChild(parent, "RightName");
        var nameRt = RT(nameGo);
        nameRt.anchorMin = new Vector2(0f, 0.88f);
        nameRt.anchorMax = new Vector2(1f, 1.00f);
        nameRt.offsetMin = new Vector2(4f, 0f);
        nameRt.offsetMax = new Vector2(-4f, 0f);
        _rightClassName         = nameGo.AddComponent<TextMeshProUGUI>();
        _rightClassName.fontSize = 16f;
        _rightClassName.alignment = TextAlignmentOptions.Center;
        _rightClassName.color    = TextGray;
        OracleUIImportantFont.Apply(_rightClassName);
    }

    void BuildNavArrow(GameObject parent, bool isLeft, System.Action onClick)
    {
        string label   = isLeft ? "◄" : "►";
        string goName  = isLeft ? "NavLeft" : "NavRight";
        float anchorX0 = isLeft ? 0.00f : 0.93f;
        float anchorX1 = isLeft ? 0.07f : 1.00f;

        var arrowGo = MakeChild(parent, goName);
        var arrowRt = RT(arrowGo);
        arrowRt.anchorMin = new Vector2(anchorX0, 0.45f);
        arrowRt.anchorMax = new Vector2(anchorX1, 0.55f);
        arrowRt.offsetMin = new Vector2(4f,  0f);
        arrowRt.offsetMax = new Vector2(-4f, 0f);
        BuildIconButton(arrowGo, label, 28f, AccentGold,
            new Color(0.12f, 0.12f, 0.17f, 0.90f), onClick);
    }

    void BuildBottomButtons(GameObject parent)
    {
        // Bouton Confirmer (vert, bas-centre)
        var confirmGo = MakeChild(parent, "BtnConfirm");
        var confirmRt = RT(confirmGo);
        confirmRt.anchorMin = new Vector2(0.35f, 0.01f);
        confirmRt.anchorMax = new Vector2(0.62f, 0.10f);
        confirmRt.offsetMin = new Vector2(4f,  4f);
        confirmRt.offsetMax = new Vector2(-4f, -4f);
        BuildIconButton(confirmGo, "Confirmer", 22f, TextWhite, BtnConfirm, OnConfirm);

        // Bouton Annuler (gris, bas-droite)
        var cancelGo = MakeChild(parent, "BtnCancel");
        var cancelRt = RT(cancelGo);
        cancelRt.anchorMin = new Vector2(0.64f, 0.01f);
        cancelRt.anchorMax = new Vector2(0.88f, 0.10f);
        cancelRt.offsetMin = new Vector2(4f,  4f);
        cancelRt.offsetMax = new Vector2(-4f, -4f);
        BuildIconButton(cancelGo, "Annuler", 22f, TextGray, BtnCancel, Hide);
    }

    // ════════════════════════════════════════════════════════════════════════════
    // REFRESHUI — met à jour toutes les données affichées
    // ════════════════════════════════════════════════════════════════════════════

    void RefreshUI()
    {
        int count = _availableClasses.Count;
        if (count == 0) return;

        var current = _availableClasses[_currentIndex];
        var left    = _availableClasses[(_currentIndex - 1 + count) % count];
        var right   = _availableClasses[(_currentIndex + 1) % count];

        // ── Tuile centrale ────────────────────────────────────────────────────
        if (_centerAnimator != null)
        {
            _centerAnimator.SetSpeed(8f);
            _centerAnimator.SetClass(current.classId);
        }

        if (_centerClassName != null)
            _centerClassName.text = current.displayName ?? current.classId.ToString();

        if (_centerLore != null)
        {
            // Lore court : prendre les 200 premiers caractères si trop long
            string loreText = current.lore ?? string.Empty;
            _centerLore.text = loreText.Length > 200 ? loreText.Substring(0, 197) + "..." : loreText;
        }

        if (_centerPassiveName != null)
        {
            string passiveName = current.passiveName ?? string.Empty;
            _centerPassiveName.text = string.IsNullOrEmpty(passiveName)
                ? string.Empty
                : $"Passif : {passiveName}";
        }

        if (_centerPassiveMechanic != null)
            _centerPassiveMechanic.text = current.passiveMechanic ?? string.Empty;

        if (_centerSpellsLabel != null)
            _centerSpellsLabel.text = BuildSpellsChips(current);

        // Paliers du passif (colonne gauche du bloc info)
        if (_centerStagesText != null)
            _centerStagesText.text = BuildStagesText(current);

        // Sort signature (colonne droite du bloc info)
        var sig = current.enragedSpell;
        if (_centerSignatureName != null)
        {
            _centerSignatureName.text = sig != null
                ? sig.spellName
                : (string.IsNullOrEmpty(current.enragedSpellName) ? "(non défini)" : current.enragedSpellName);
        }
        if (_centerSignatureDesc != null)
        {
            if (sig != null)
            {
                string costInfo = $"{sig.paCost} PA  •  Portée {sig.rangeMin}-{sig.rangeMax}";
                string desc = string.IsNullOrEmpty(sig.description) ? "" : sig.description;
                _centerSignatureDesc.text = string.IsNullOrEmpty(desc)
                    ? costInfo
                    : $"<color=#{ColorToHex(AccentGold)}>{costInfo}</color>\n{desc}";
            }
            else if (!string.IsNullOrEmpty(current.enragedSpellDescription))
            {
                _centerSignatureDesc.text = current.enragedSpellDescription;
            }
            else
            {
                _centerSignatureDesc.text = "Aucun sort signature défini pour cette classe.";
            }
        }

        // ── Tuile gauche ─────────────────────────────────────────────────────
        if (_leftAnimator != null)
        {
            // SetSpeed avant SetClass pour que la coroutine démarre avec la bonne vitesse
            _leftAnimator.SetSpeed(4f);  // animation ralentie pour les latérales
            _leftAnimator.SetClass(left.classId);
        }
        if (_leftClassName != null)
            _leftClassName.text = left.displayName ?? left.classId.ToString();

        // ── Tuile droite ─────────────────────────────────────────────────────
        if (_rightAnimator != null)
        {
            _rightAnimator.SetSpeed(4f);
            _rightAnimator.SetClass(right.classId);
        }
        if (_rightClassName != null)
            _rightClassName.text = right.displayName ?? right.classId.ToString();
    }

    string BuildSpellsChips(ClassData cls)
    {
        int atkCount = cls.attackSpells  != null ? cls.attackSpells.Count  : 0;
        int tacCount = cls.tacticSpells  != null ? cls.tacticSpells.Count  : 0;
        int surCount = cls.survivalSpells != null ? cls.survivalSpells.Count : 0;

        // Couleurs inline TMP
        string atk = $"<color=#{ColorToHex(CatAtk)}>Attaques {atkCount}</color>";
        string tac = $"<color=#{ColorToHex(CatTac)}>Tactiques {tacCount}</color>";
        string sur = $"<color=#{ColorToHex(CatSur)}>Survie {surCount}</color>";

        return $"{atk}   {tac}   {sur}";
    }

    /// <summary>
    /// Formate les 3 paliers (Base / Éveillé / Enragé) en TMP rich text
    /// pour la colonne gauche du bloc info de la tuile centrale.
    /// </summary>
    string BuildStagesText(ClassData cls)
    {
        if (cls == null) return string.Empty;
        var sb = new System.Text.StringBuilder();
        AppendStage(sb, "Base", cls.stageBase, false);
        sb.AppendLine();
        AppendStage(sb, "Éveillé", cls.stageEveille, false);
        sb.AppendLine();
        AppendStage(sb, "Enragé", cls.stageEnrage, true);
        return sb.ToString();
    }

    void AppendStage(System.Text.StringBuilder sb, string label, PassiveStage stage, bool isEnraged)
    {
        string goldHex = ColorToHex(AccentGold);
        if (stage == null)
        {
            sb.Append($"<color=#{goldHex}><b>{label}</b></color> — (non défini)");
            return;
        }

        string range = stage.jaugeMax < 0
            ? $"jauge {stage.jaugeMin}+"
            : $"jauge {stage.jaugeMin}-{stage.jaugeMax}";

        sb.Append($"<color=#{goldHex}><b>{label}</b></color>  <size=85%><color=#888888>({range})</color></size>");
        if (!string.IsNullOrEmpty(stage.effectDescription))
        {
            sb.Append('\n');
            sb.Append(stage.effectDescription);
        }
        if (isEnraged)
        {
            sb.Append('\n');
            sb.Append($"<color=#{goldHex}><b>>></b> Débloque la carte signature</color>");
        }
    }

    static string ColorToHex(Color c)
    {
        return ColorUtility.ToHtmlStringRGB(c);
    }

    // ════════════════════════════════════════════════════════════════════════════
    // NAVIGATION
    // ════════════════════════════════════════════════════════════════════════════

    void CycleClass(int delta)
    {
        if (_isAnimating) return;
        if (_availableClasses.Count <= 1) return;

        _isAnimating = true;

        int count     = _availableClasses.Count;
        int nextIndex = ((_currentIndex + delta) % count + count) % count;

        // Direction du slide (← va vers la gauche visuellement = slide vers la droite)
        float slideDir = delta > 0 ? -1f : 1f;

        // Kill tweens précédents pour éviter les leaks en cas de spam
        DOTween.Kill(_centerTile);
        DOTween.Kill(_leftTile);
        DOTween.Kill(_rightTile);

        // Sauvegarder la position originale
        Vector2 centerOrigPos = _centerTile.anchoredPosition;

        // Slide out des 3 tuiles simultanément
        float slideAmount = SLIDE_DISTANCE * slideDir;

        var centerImgGroup = _centerTile.GetComponent<CanvasGroup>();
        if (centerImgGroup == null) centerImgGroup = _centerTile.gameObject.AddComponent<CanvasGroup>();

        // ID de séquence lié à ce composant pour le kill propre dans OnDestroy
        const string SEQ_ID = "CarouselSlide";
        DOTween.Kill(SEQ_ID);

        var seq = DOTween.Sequence().SetId(SEQ_ID);

        // Slide out + fade out du centre
        seq.Join(_centerTile.DOAnchorPosX(centerOrigPos.x + slideAmount * 0.8f, ANIM_DURATION)
            .SetEase(Ease.InCubic));
        seq.Join(centerImgGroup.DOFade(0f, ANIM_DURATION * 0.6f).SetEase(Ease.InQuad));

        seq.OnComplete(() =>
        {
            // Changer l'index et mettre à jour le contenu
            _currentIndex = nextIndex;

            // Repositionner le centre hors-champ de l'autre côté pour le slide-in
            _centerTile.anchoredPosition = new Vector2(centerOrigPos.x - slideAmount * 0.8f, centerOrigPos.y);
            centerImgGroup.alpha = 0f;

            RefreshUI();

            // Slide-in du centre
            var seqIn = DOTween.Sequence().SetId(SEQ_ID);
            seqIn.Join(_centerTile.DOAnchorPosX(centerOrigPos.x, ANIM_DURATION)
                .SetEase(Ease.OutCubic));
            seqIn.Join(centerImgGroup.DOFade(1f, ANIM_DURATION * 0.8f).SetEase(Ease.OutQuad));
            seqIn.OnComplete(() => _isAnimating = false);
        });
    }

    // ════════════════════════════════════════════════════════════════════════════
    // ACTIONS BOUTONS
    // ════════════════════════════════════════════════════════════════════════════

    void OnConfirm()
    {
        if (_availableClasses.Count == 0) return;

        var selected = _availableClasses[_currentIndex];
        if (HubManager.Instance != null)
            HubManager.Instance.SelectedClass = selected;

        OnClassConfirmed?.Invoke();
        Destroy(gameObject);
    }

    // ════════════════════════════════════════════════════════════════════════════
    // HELPERS UI
    // ════════════════════════════════════════════════════════════════════════════

    static GameObject MakeChild(GameObject parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent.transform, false);
        return go;
    }

    static RectTransform RT(GameObject go)
    {
        var rt = go.GetComponent<RectTransform>();
        return rt != null ? rt : go.AddComponent<RectTransform>();
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    static void BuildIconButton(GameObject go, string label, float fontSize, Color textColor,
        Color bgColor, System.Action onClick)
    {
        var img = go.GetComponent<Image>() ?? go.AddComponent<Image>();
        img.color = bgColor;

        var btn = go.GetComponent<Button>() ?? go.AddComponent<Button>();
        btn.targetGraphic = img;

        var cs = btn.colors;
        cs.normalColor      = bgColor;
        cs.highlightedColor = Color.Lerp(bgColor, Color.white, 0.15f);
        cs.pressedColor     = Color.Lerp(bgColor, Color.black, 0.25f);
        cs.selectedColor    = bgColor;
        btn.colors          = cs;

        if (onClick != null)
            btn.onClick.AddListener(() => onClick());

        var labelGo = MakeChild(go, "Label");
        Stretch(RT(labelGo));
        var tmp            = labelGo.AddComponent<TextMeshProUGUI>();
        tmp.text           = label;
        tmp.fontSize       = fontSize;
        tmp.alignment      = TextAlignmentOptions.Center;
        tmp.color          = textColor;
        tmp.raycastTarget  = false;
    }

    static void MakeClickable(GameObject go, System.Action onClick)
    {
        var img = go.GetComponent<Image>();
        if (img == null)
        {
            img = go.AddComponent<Image>();
            img.color = Color.clear;
        }

        var btn = go.GetComponent<Button>() ?? go.AddComponent<Button>();
        btn.targetGraphic = img;
        if (onClick != null)
            btn.onClick.AddListener(() => onClick());
    }

    static void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include) == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            Debug.Log("[ClassCarouselUI] EventSystem créé automatiquement.");
        }
    }
}
