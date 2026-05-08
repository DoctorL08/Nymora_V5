using System.Collections;
using Photon.Pun;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Phase 6 — Écran post-combat plein écran. API statique Show(MatchResultData).
///
/// Construit en code (pas de prefab). Affiche :
///   • Header Victoire/Défaite/Égalité (ou "Forfait" si abandon)
///   • MMR avant → après (animé) — masqué hors Ranked1v1 réseau
///   • XP gagnée + niveau + barre progression — masqué hors Ranked1v1
///   • Rang actuel (avec étoile dorée si rank-up)
///   • "Meilleur tour" (depuis CombatStatsTracker)
///   • Boutons Rejouer / Retour Hub
///
/// Pas de RPC nécessaire : OnCombatEnd est déjà déclenché sur les 2 clients via TurnManager.
/// </summary>
public class PostMatchScreen : MonoBehaviour
{
    public static PostMatchScreen Instance { get; private set; }

    // ── Palette ──────────────────────────────────────────────────────────
    static readonly Color BgOverlay   = new Color(0f, 0f, 0f, 0.85f);
    static readonly Color BgPanel     = new Color(0.08f, 0.08f, 0.12f, 0.97f);
    static readonly Color BgCard      = new Color(0.13f, 0.13f, 0.18f, 1f);
    static readonly Color HeaderWin   = new Color(0.95f, 0.78f, 0.32f, 1f);
    static readonly Color HeaderLose  = new Color(0.78f, 0.30f, 0.30f, 1f);
    static readonly Color HeaderDraw  = new Color(0.65f, 0.65f, 0.70f, 1f);
    static readonly Color AccentGold  = new Color(0.788f, 0.659f, 0.298f, 1f);
    static readonly Color AccentGoldH = new Color(0.88f, 0.75f, 0.38f, 1f);
    static readonly Color BtnNeutral  = new Color(0.22f, 0.22f, 0.28f, 1f);
    static readonly Color TextWhite   = Color.white;
    static readonly Color TextDim     = new Color(0.65f, 0.65f, 0.70f, 1f);
    static readonly Color BarBgColor  = new Color(0.20f, 0.20f, 0.25f, 1f);
    static readonly Color BarFillColor = new Color(0.40f, 0.75f, 0.95f, 1f);

    // ── Refs runtime ─────────────────────────────────────────────────────
    GameObject _root;
    TextMeshProUGUI _headerTmp;
    TextMeshProUGUI _mmrLineTmp;
    TextMeshProUGUI _rankLineTmp;
    TextMeshProUGUI _xpLineTmp;
    TextMeshProUGUI _statsLineTmp;
    TextMeshProUGUI _nymosLineTmp;
    Image _xpBarFill;
    Button _replayBtn;
    Button _hubBtn;
    MatchResultData _data;

    // ── API publique ─────────────────────────────────────────────────────

    public static void Show(MatchResultData data)
    {
        EnsureInstance();
        if (Instance != null) Instance.ShowInternal(data);
    }

    static void EnsureInstance()
    {
        if (Instance != null) return;
        var canvas = FindObjectOfType<Canvas>();
        if (canvas == null)
        {
            Debug.LogWarning("[PostMatchScreen] Aucun Canvas — écran non instanciable.");
            return;
        }
        var go = new GameObject("PostMatchScreen");
        go.transform.SetParent(canvas.transform, false);
        Instance = go.AddComponent<PostMatchScreen>();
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

    // ── Construction UI ──────────────────────────────────────────────────

    void BuildUI()
    {
        // Overlay full-screen
        _root = new GameObject("Overlay", typeof(RectTransform));
        _root.transform.SetParent(transform, false);
        var oRt = (RectTransform)_root.transform;
        oRt.anchorMin = Vector2.zero;
        oRt.anchorMax = Vector2.one;
        oRt.offsetMin = oRt.offsetMax = Vector2.zero;
        var overlayImg = _root.AddComponent<Image>();
        overlayImg.color = BgOverlay;
        overlayImg.raycastTarget = true;

        // Panel central — Phase 6 redesign : 580x640, padding cohérent, footer fixe pour les boutons
        const float PANEL_W = 580f, PANEL_H = 640f;
        const float PAD_X = 24f;
        const float HEADER_H = 88f;
        const float FOOTER_H = 96f;
        const float CARD_GAP = 8f;

        var panelGo = UIChild(_root, "Panel");
        var pRt = (RectTransform)panelGo.transform;
        pRt.sizeDelta = new Vector2(PANEL_W, PANEL_H);
        pRt.anchorMin = pRt.anchorMax = new Vector2(0.5f, 0.5f);
        pRt.pivot = new Vector2(0.5f, 0.5f);
        pRt.anchoredPosition = Vector2.zero;
        panelGo.AddComponent<Image>().color = BgPanel;

        // ── Header ──────────────────────────────────────────────────────
        var headerGo = UIChild(panelGo, "Header");
        var hRt = (RectTransform)headerGo.transform;
        hRt.anchorMin = new Vector2(0f, 1f); hRt.anchorMax = new Vector2(1f, 1f);
        hRt.pivot = new Vector2(0.5f, 1f);
        hRt.sizeDelta = new Vector2(0f, HEADER_H);
        hRt.anchoredPosition = Vector2.zero;
        _headerTmp = headerGo.AddComponent<TextMeshProUGUI>();
        _headerTmp.fontSize = 36f;
        _headerTmp.color = HeaderWin;
        _headerTmp.alignment = TextAlignmentOptions.Center;
        _headerTmp.fontStyle = FontStyles.Bold;
        _headerTmp.raycastTarget = false;
        _headerTmp.margin = new Vector4(0f, 8f, 0f, 0f);
        OracleUIImportantFont.Apply(_headerTmp);

        // Ligne dorée sous le header
        var sepGo = UIChild(panelGo, "HeaderSep");
        var sepRt = (RectTransform)sepGo.transform;
        sepRt.anchorMin = new Vector2(0f, 1f); sepRt.anchorMax = new Vector2(1f, 1f);
        sepRt.pivot = new Vector2(0.5f, 1f);
        sepRt.sizeDelta = new Vector2(-2f * PAD_X, 2f);
        sepRt.anchoredPosition = new Vector2(0f, -HEADER_H + 2f);
        sepGo.AddComponent<Image>().color = AccentGold;

        // ── Cards ───────────────────────────────────────────────────────
        // Zone utile : de y=-(HEADER_H+8) à y=-(PANEL_H-FOOTER_H-8) ; on stack du haut.
        float y = -(HEADER_H + 12f);
        _mmrLineTmp   = BuildCardLine(panelGo, "MMRCard",   y, 56f, PAD_X, "▸ ", HeaderWin);   y -= 56f + CARD_GAP;
        _rankLineTmp  = BuildCardLine(panelGo, "RankCard",  y, 48f, PAD_X, "★ ", AccentGold);  y -= 48f + CARD_GAP;
        _xpLineTmp    = BuildCardLine(panelGo, "XPCard",    y, 80f, PAD_X, "✦ ", BarFillColor);
        _xpBarFill    = BuildXPBar(_xpLineTmp.transform.parent.gameObject);
        y -= 80f + CARD_GAP;
        _statsLineTmp = BuildCardLine(panelGo, "StatsCard", y, 48f, PAD_X, "⚔ ", new Color(0.85f, 0.55f, 0.55f, 1f)); y -= 48f + CARD_GAP;
        _nymosLineTmp = BuildCardLine(panelGo, "NymosCard", y, 48f, PAD_X, "◈ ", AccentGold);

        // ── Footer (boutons) ────────────────────────────────────────────
        // Séparateur horizontal au-dessus du footer
        var footSepGo = UIChild(panelGo, "FooterSep");
        var fsRt = (RectTransform)footSepGo.transform;
        fsRt.anchorMin = new Vector2(0f, 0f); fsRt.anchorMax = new Vector2(1f, 0f);
        fsRt.pivot = new Vector2(0.5f, 0f);
        fsRt.sizeDelta = new Vector2(-2f * PAD_X, 1f);
        fsRt.anchoredPosition = new Vector2(0f, FOOTER_H - 4f);
        footSepGo.AddComponent<Image>().color = new Color(0.30f, 0.30f, 0.36f, 1f);

        // 2 boutons côte à côte, ancrés depuis le BOTTOM du panel (y positif = au-dessus du bord bas)
        const float BTN_W = 220f, BTN_H = 50f;
        float btnY = (FOOTER_H - BTN_H) * 0.5f; // centré vertical dans la zone footer
        _replayBtn = BuildButton(panelGo, "ReplayBtn", "↻  Rejouer",      new Vector2(-(BTN_W * 0.5f + 8f), btnY), AccentGold, BTN_W, BTN_H, OnReplayClicked, darkLabel: true);
        _hubBtn    = BuildButton(panelGo, "HubBtn",    "⌂  Retour au Hub", new Vector2( (BTN_W * 0.5f + 8f), btnY), BtnNeutral, BTN_W, BTN_H, OnHubClicked,    darkLabel: false);
    }

    TextMeshProUGUI BuildCardLine(GameObject parent, string name, float y, float h, float padX, string iconPrefix, Color accentStripeColor)
    {
        var go = UIChild(parent, name);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(-2f * padX, h);
        rt.anchoredPosition = new Vector2(0f, y);
        go.AddComponent<Image>().color = BgCard;

        // Bande accent à gauche (3px de large)
        var stripeGo = UIChild(go, "Stripe");
        var stripeRt = (RectTransform)stripeGo.transform;
        stripeRt.anchorMin = new Vector2(0f, 0f); stripeRt.anchorMax = new Vector2(0f, 1f);
        stripeRt.pivot = new Vector2(0f, 0.5f);
        stripeRt.sizeDelta = new Vector2(3f, 0f);
        stripeRt.anchoredPosition = Vector2.zero;
        stripeGo.AddComponent<Image>().color = accentStripeColor;

        var tGo = UIChild(go, "T");
        var tRt = (RectTransform)tGo.transform;
        tRt.anchorMin = Vector2.zero; tRt.anchorMax = Vector2.one;
        tRt.offsetMin = new Vector2(16f, 4f);
        tRt.offsetMax = new Vector2(-12f, -4f);
        var tmp = tGo.AddComponent<TextMeshProUGUI>();
        tmp.fontSize = 15f;
        tmp.color = TextWhite;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.raycastTarget = false;
        OracleUIImportantFont.Apply(tmp);
        // Le prefix d'icône est conservé dans le name pour ShowInternal qui l'inclura dans le texte final.
        tmp.text = iconPrefix; // valeur initiale ; sera surchargée par ShowInternal
        return tmp;
    }

    Image BuildXPBar(GameObject xpCardGo)
    {
        var bgGo = UIChild(xpCardGo, "BarBg");
        var bgRt = (RectTransform)bgGo.transform;
        bgRt.anchorMin = new Vector2(0f, 0f); bgRt.anchorMax = new Vector2(1f, 0f);
        bgRt.pivot = new Vector2(0.5f, 0f);
        bgRt.sizeDelta = new Vector2(-32f, 12f);
        bgRt.anchoredPosition = new Vector2(0f, 8f);
        bgGo.AddComponent<Image>().color = BarBgColor;

        var fillGo = UIChild(bgGo, "BarFill");
        var fillRt = (RectTransform)fillGo.transform;
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = new Vector2(0f, 1f);
        fillRt.pivot = Vector2.zero;
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;
        var img = fillGo.AddComponent<Image>();
        img.color = BarFillColor;
        return img;
    }

    Button BuildButton(GameObject parent, string name, string label, Vector2 anchoredPos, Color color, float w, float h, System.Action onClick, bool darkLabel)
    {
        var go = UIChild(parent, name);
        var rt = (RectTransform)go.transform;
        // Anchor BOTTOM-CENTER : anchoredPos.y POSITIF = au-dessus du bord bas du panel (à l'INTÉRIEUR).
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = anchoredPos;
        var img = go.AddComponent<Image>();
        img.color = color;
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        var cs = btn.colors;
        cs.highlightedColor = darkLabel
            ? AccentGoldH
            : new Color(color.r * 1.4f, color.g * 1.4f, color.b * 1.4f, 1f);
        cs.pressedColor = new Color(color.r * 0.6f, color.g * 0.6f, color.b * 0.6f, 1f);
        btn.colors = cs;
        btn.onClick.AddListener(() => onClick?.Invoke());

        var tGo = UIChild(go, "T");
        var tRt = (RectTransform)tGo.transform;
        tRt.anchorMin = Vector2.zero; tRt.anchorMax = Vector2.one;
        tRt.offsetMin = tRt.offsetMax = Vector2.zero;
        var tmp = tGo.AddComponent<TextMeshProUGUI>();
        tmp.text = label;
        tmp.fontSize = 16f;
        tmp.color = darkLabel ? new Color(0.10f, 0.07f, 0.03f, 1f) : TextWhite;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontStyle = FontStyles.Bold;
        tmp.raycastTarget = false;
        OracleUIImportantFont.Apply(tmp);
        return btn;
    }

    // ── Show / Refresh ───────────────────────────────────────────────────

    void ShowInternal(MatchResultData data)
    {
        _data = data;

        // Header
        if (data.isDraw)
        {
            _headerTmp.text = "ÉGALITÉ";
            _headerTmp.color = HeaderDraw;
        }
        else if (data.isVictory)
        {
            _headerTmp.text = data.isForfeit ? "VICTOIRE (forfait adverse)" : "VICTOIRE";
            _headerTmp.color = HeaderWin;
        }
        else
        {
            _headerTmp.text = data.isForfeit ? "DÉFAITE (abandon)" : "DÉFAITE";
            _headerTmp.color = HeaderLose;
        }

        // MMR (Ranked1v1 réseau uniquement)
        if (data.isNetworkDuel && data.sceneName == "Ranked1v1")
        {
            int delta = data.mmrAfter - data.mmrBefore;
            string deltaTxt = $"<color={(delta >= 0 ? "#88EE88" : "#EE8888")}><b>{delta:+0;-0;0}</b></color>";
            _mmrLineTmp.text = $"<color=#FFCC55>▸</color> <b>MMR</b>   <color=#AAAAAA>{data.mmrBefore}</color> → <color=#FFCC55><b>{data.mmrAfter}</b></color>   {deltaTxt}";
            _rankLineTmp.text = data.rankAfter != data.rankBefore
                ? $"<color=#FFD700>★</color> <b>Rang</b>   {data.rankBefore} → <color=#FFCC55><b>{data.rankAfter}</b></color>   <color=#FFD700><b>★ PROMOTION</b></color>"
                : $"<color=#FFD700>★</color> <b>Rang</b>   <color=#FFCC55>{data.rankAfter}</color>";
        }
        else
        {
            _mmrLineTmp.text  = "<color=#666666>▸ MMR   <i>— mode hors classement</i></color>";
            _rankLineTmp.text = "<color=#666666>★ Rang  <i>— mode hors classement</i></color>";
        }

        // XP
        if (data.sceneName == "Ranked1v1" && data.xpGained > 0)
        {
            int totalLevelXP = data.xpInCurrentLevel + data.xpToNextLevel;
            float progress = totalLevelXP > 0 ? (float)data.xpInCurrentLevel / totalLevelXP : 0f;
            int pct = Mathf.RoundToInt(progress * 100f);
            string lvlUp = data.leveledUp ? "   <color=#FFD700><b>★ LEVEL UP !</b></color>" : "";
            _xpLineTmp.text =
                $"<color=#5CBFEF>✦</color> <b>{data.className}</b>   <color=#88EE88>+{data.xpGained} XP</color>   Niveau <b>{data.currentLevel}</b>{lvlUp}\n" +
                $"<size=11><color=#AAAAAA>{data.xpInCurrentLevel} / {totalLevelXP} XP vers niveau {data.currentLevel + 1}  ({pct}%)</color></size>";

            if (_xpBarFill != null)
            {
                var rt = (RectTransform)_xpBarFill.transform;
                rt.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
            }
        }
        else
        {
            _xpLineTmp.text = "<color=#666666>✦ XP   <i>— mode hors classement</i></color>";
            if (_xpBarFill != null)
            {
                var rt = (RectTransform)_xpBarFill.transform;
                rt.anchorMax = new Vector2(0f, 1f);
            }
        }

        // Stats combat
        string statsTxt = $"<color=#D88080>⚔</color> <b>Combat</b>   {data.totalRounds} tour(s)";
        if (data.bestRound > 0)
            statsTxt += $"   <color=#AAAAAA>·</color>   Meilleur tour : <b>T{data.bestRound}</b> <color=#FFCC55>({data.bestRoundDamage} dégâts)</color>";
        _statsLineTmp.text = statsTxt;

        // Nymos
        if (data.sceneName == "Ranked1v1" && data.nymosGained > 0)
            _nymosLineTmp.text = $"<color=#FFCC55>◈</color> <b>Nymos</b>   <color=#88EE88>+{data.nymosGained}</color> <color=#FFCC55>Ñ</color>";
        else
            _nymosLineTmp.text = "<color=#666666>◈ Nymos   <i>— mode hors classement</i></color>";

        // Bouton "Rejouer" : disponible en Training (reload scène) ; Ranked1v1 → retour Hub.
        // En cas de Ranked1v1, on garde le bouton actif mais il fait juste un retour Hub
        // (l'utilisateur peut relancer depuis le hub).

        if (_root != null)
        {
            _root.SetActive(true);
            _root.transform.SetAsLastSibling();
        }

        StartCoroutine(AnimateMMR(data));
    }

    IEnumerator AnimateMMR(MatchResultData data)
    {
        if (!data.isNetworkDuel || data.sceneName != "Ranked1v1") yield break;
        const float DURATION = 1.2f;
        float t = 0f;
        int delta = data.mmrAfter - data.mmrBefore;
        string deltaTxt = $"<color={(delta >= 0 ? "#88EE88" : "#EE8888")}><b>{delta:+0;-0;0}</b></color>";
        while (t < DURATION)
        {
            t += Time.deltaTime;
            int current = Mathf.RoundToInt(Mathf.Lerp(data.mmrBefore, data.mmrAfter, t / DURATION));
            _mmrLineTmp.text = $"<color=#FFCC55>▸</color> <b>MMR</b>   <color=#AAAAAA>{data.mmrBefore}</color> → <color=#FFCC55><b>{current}</b></color>   {deltaTxt}";
            yield return null;
        }
        _mmrLineTmp.text = $"<color=#FFCC55>▸</color> <b>MMR</b>   <color=#AAAAAA>{data.mmrBefore}</color> → <color=#FFCC55><b>{data.mmrAfter}</b></color>   {deltaTxt}";
    }

    // ── Boutons ──────────────────────────────────────────────────────────

    void OnHubClicked()
    {
        Hide();
        if (PhotonNetwork.InRoom) PhotonNetwork.LeaveRoom();
        HubManager.ReturnToHub();
    }

    void OnReplayClicked()
    {
        Hide();
        // Training : reload directement la scène. Ranked1v1 : retour Hub (rematch auto V1).
        if (_data.sceneName == "Training")
        {
            SceneManager.LoadScene("Training");
        }
        else
        {
            if (PhotonNetwork.InRoom) PhotonNetwork.LeaveRoom();
            HubManager.ReturnToHub();
            // V1 TODO : déclencher HubMatchmaker.StartSearch1v1 automatiquement après chargement Hub.
        }
    }

    void Hide()
    {
        if (_root != null) _root.SetActive(false);
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    static GameObject UIChild(GameObject parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent.transform, false);
        return go;
    }
}

/// <summary>
/// Données passées à PostMatchScreen.Show pour construire l'écran post-combat.
/// Toutes les valeurs sont calculées dans CombatInitializer juste avant l'affichage.
/// </summary>
public struct MatchResultData
{
    public bool isVictory;
    public bool isDraw;
    public bool isForfeit;
    public bool isNetworkDuel;
    public string sceneName;     // "Ranked1v1" ou "Training"

    // MMR
    public int mmrBefore;
    public int mmrAfter;
    public MMRRank rankBefore;
    public MMRRank rankAfter;

    // XP
    public int xpGained;
    public int currentLevel;
    public int xpInCurrentLevel;
    public int xpToNextLevel;
    public bool leveledUp;
    public string className;
    public NymoraClassId classId;

    // Stats combat
    public int totalRounds;
    public int bestRound;
    public int bestRoundDamage;

    // Nymos
    public int nymosGained;
}
