using DG.Tweening;
using Photon.Pun;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Phase 4.2 — Popup de confirmation d'abandon en combat.
///
/// Usage (depuis CombatHUD) :
/// <code>
/// ForfeitConfirmDialog.Show();
/// </code>
///
/// L'UI est créée procéduralement (pas de prefab requis).
/// Un seul panneau peut exister à la fois (garde anti-double-clic intégré).
/// </summary>
public class ForfeitConfirmDialog : MonoBehaviour
{
    static ForfeitConfirmDialog _instance;

    // =========================================================
    // API publique
    // =========================================================

    /// <summary>
    /// Affiche la popup de confirmation d'abandon.
    /// Si une popup est déjà ouverte, ne crée pas de doublon.
    /// </summary>
    public static void Show()
    {
        if (_instance != null) return;   // anti-double-clic

        // Cherche en priorité un Canvas overlay actif (HUD principal).
        // Fallback : n'importe quel Canvas, sinon en crée un dédié.
        Canvas target = null;
        var allCanvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None);
        int bestOrder = int.MinValue;
        foreach (var c in allCanvases)
        {
            if (c == null || !c.isActiveAndEnabled) continue;
            if (c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
            if (c.sortingOrder >= bestOrder)
            {
                bestOrder = c.sortingOrder;
                target = c;
            }
        }

        if (target == null)
        {
            // Fallback ultime : crée un canvas overlay dédié pour la popup
            Debug.LogWarning("[ForfeitConfirmDialog] Aucun Canvas overlay actif, création d'un canvas dédié.");
            var canvasGo = new GameObject("ForfeitDialogCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            target = canvasGo.GetComponent<Canvas>();
            target.renderMode = RenderMode.ScreenSpaceOverlay;
            target.sortingOrder = 9999;
        }

        Debug.Log($"[ForfeitConfirmDialog] Show on canvas '{target.name}' (sortingOrder={target.sortingOrder})");
        _instance = Build(target);
    }

    // =========================================================
    // Construction procédurale
    // =========================================================

    static ForfeitConfirmDialog Build(Canvas canvas)
    {
        // --- Fond plein écran semi-opaque ---
        var rootGo = new GameObject("ForfeitConfirmDialog", typeof(RectTransform));
        rootGo.transform.SetParent(canvas.transform, false);
        rootGo.transform.SetAsLastSibling();

        var rootRt = (RectTransform)rootGo.transform;
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;

        var bg = rootGo.AddComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.70f);
        bg.raycastTarget = true;

        var dialog = rootGo.AddComponent<ForfeitConfirmDialog>();

        // --- Panneau central ---
        var panelGo = new GameObject("Panel", typeof(RectTransform));
        panelGo.transform.SetParent(rootGo.transform, false);

        var panelRt = (RectTransform)panelGo.transform;
        panelRt.anchorMin = new Vector2(0.5f, 0.5f);
        panelRt.anchorMax = new Vector2(0.5f, 0.5f);
        panelRt.pivot     = new Vector2(0.5f, 0.5f);
        panelRt.sizeDelta = new Vector2(520f, 280f);
        panelRt.anchoredPosition = Vector2.zero;
        panelRt.localScale = new Vector3(0.85f, 0.85f, 1f);

        var panelImg = panelGo.AddComponent<Image>();
        panelImg.color = new Color(0.08f, 0.08f, 0.12f, 0.97f);
        panelImg.raycastTarget = true;

        // --- Titre ---
        var titleGo = new GameObject("Title", typeof(RectTransform));
        titleGo.transform.SetParent(panelGo.transform, false);
        var titleRt = (RectTransform)titleGo.transform;
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot     = new Vector2(0.5f, 1f);
        titleRt.sizeDelta = new Vector2(0f, 60f);
        titleRt.anchoredPosition = new Vector2(0f, -20f);

        var titleTmp = titleGo.AddComponent<TextMeshProUGUI>();
        titleTmp.text      = "Abandonner le combat ?";
        titleTmp.fontSize  = 28f;
        titleTmp.fontStyle = FontStyles.Bold;
        titleTmp.color     = new Color(0.95f, 0.30f, 0.30f, 1f);
        titleTmp.alignment = TextAlignmentOptions.Center;
        titleTmp.raycastTarget = false;

        // --- Corps ---
        var bodyGo = new GameObject("Body", typeof(RectTransform));
        bodyGo.transform.SetParent(panelGo.transform, false);
        var bodyRt = (RectTransform)bodyGo.transform;
        bodyRt.anchorMin = new Vector2(0f, 0.5f);
        bodyRt.anchorMax = new Vector2(1f, 0.5f);
        bodyRt.pivot     = new Vector2(0.5f, 0.5f);
        bodyRt.sizeDelta = new Vector2(-60f, 60f);
        bodyRt.anchoredPosition = new Vector2(0f, 20f);

        var bodyTmp = bodyGo.AddComponent<TextMeshProUGUI>();
        bodyTmp.text      = "Tu vas perdre ce combat.\nL'abandon sera enregistré dans tes statistiques.";
        bodyTmp.fontSize  = 18f;
        bodyTmp.color     = new Color(0.82f, 0.82f, 0.82f, 1f);
        bodyTmp.alignment = TextAlignmentOptions.Center;
        bodyTmp.enableWordWrapping = true;
        bodyTmp.raycastTarget = false;

        // --- Boutons ---
        float btnY   = -100f;
        float btnW   = 180f;
        float btnH   = 52f;
        float btnGap = 30f;

        var yesBtn = CreateButton(panelGo.transform, "BtnYes", "Abandonner",
            new Color(0.72f, 0.12f, 0.12f, 1f),
            new Vector2(-btnW * 0.5f - btnGap * 0.5f, btnY),
            new Vector2(btnW, btnH));

        var noBtn = CreateButton(panelGo.transform, "BtnNo", "Annuler",
            new Color(0.28f, 0.28f, 0.30f, 1f),
            new Vector2(btnW * 0.5f + btnGap * 0.5f, btnY),
            new Vector2(btnW, btnH));

        yesBtn.onClick.AddListener(dialog.OnYes);
        noBtn.onClick.AddListener(dialog.OnNo);

        // --- Animation DOTween entrée ---
        var panelRt2 = panelGo.GetComponent<RectTransform>();
        panelRt2.DOScale(Vector3.one, 0.20f)
                .SetEase(Ease.OutBack)
                .SetUpdate(true);

        var bgImg = rootGo.GetComponent<Image>();
        bgImg.color = new Color(0f, 0f, 0f, 0f);
        bgImg.DOFade(0.70f, 0.15f).SetUpdate(true);

        return dialog;
    }

    static Button CreateButton(Transform parent, string goName, string label,
        Color bgColor, Vector2 anchoredPos, Vector2 size)
    {
        var go = new GameObject(goName, typeof(RectTransform));
        go.transform.SetParent(parent, false);

        var rt = (RectTransform)go.transform;
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot     = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = anchoredPos;

        var img = go.AddComponent<Image>();
        img.color = bgColor;

        var btn = go.AddComponent<Button>();
        var cs  = btn.colors;
        cs.highlightedColor = bgColor * 1.25f;
        cs.pressedColor     = bgColor * 0.75f;
        btn.colors = cs;

        var textGo = new GameObject("Text", typeof(RectTransform));
        textGo.transform.SetParent(go.transform, false);
        var trt = (RectTransform)textGo.transform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;

        var tmp = textGo.AddComponent<TextMeshProUGUI>();
        tmp.text      = label;
        tmp.fontSize  = 20f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color     = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;

        return btn;
    }

    // =========================================================
    // Callbacks boutons
    // =========================================================

    void OnYes()
    {
        int opponentTeamId = GetOpponentTeamId();

        // Online : nécessite à la fois InRoom + OracleCombatNetBridge.Instance présent.
        // Sinon (Training, mode offline, ou bridge non instancié) : forfait local.
        bool online = PhotonNetwork.InRoom
                      && !PhotonNetwork.OfflineMode
                      && OracleCombatNetBridge.Instance != null;

        if (online)
        {
            Debug.Log($"[ForfeitConfirmDialog] Forfait online → opponentTeamId={opponentTeamId}");
            OracleCombatNetBridge.Instance.TriggerForfeit(opponentTeamId);
        }
        else if (CombatInitializer.Instance != null)
        {
            Debug.Log($"[ForfeitConfirmDialog] Forfait offline → opponentTeamId={opponentTeamId}");
            CombatInitializer.Instance.LocalForfeit(opponentTeamId);
        }
        else
        {
            Debug.LogWarning("[ForfeitConfirmDialog] Aucun handler disponible (NetBridge + CombatInitializer null).");
        }

        // Enregistrer l'abandon dans les statistiques du joueur
        if (AccountManager.Instance != null && AccountManager.Instance.CurrentAccount != null)
        {
            AccountManager.Instance.CurrentAccount.forfeits++;
            AccountManager.Instance.SaveCurrentAccount();
        }

        Close();
    }

    void OnNo()
    {
        Close();
    }

    void Close()
    {
        var img = GetComponent<Image>();
        if (img != null)
            img.DOFade(0f, 0.12f)
               .SetUpdate(true)
               .OnComplete(() => Destroy(gameObject));
        else
            Destroy(gameObject);
    }

    // =========================================================
    // Helpers
    // =========================================================

    static int GetOpponentTeamId()
    {
        if (PhotonNetwork.InRoom && OracleCombatNetBridge.Instance != null)
        {
            int local = OracleCombatNetBridge.Instance.GetLocalTeamId();
            return (local == 1) ? 2 : 1;
        }
        return 2; // offline : adversaire = équipe 2 par convention
    }

    void OnDestroy()
    {
        if (_instance == this) _instance = null;
    }
}
