using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Panneau de sélection de difficulté IA pour le mode Entraînement.
/// À attacher manuellement à un GameObject dans Training.unity (ou spawner via CombatInitializer).
///
/// Ce composant doit être présent AVANT que CombatInitializer démarre le combat.
/// CombatInitializer lit <see cref="SelectedDifficulty"/> puis configure OpponentAI.
///
/// USAGE :
///   1. Attacher ce composant à un GameObject vide dans Training.unity.
///   2. Le panneau s'affiche au démarrage et attend que l'utilisateur clique sur "Lancer le combat".
///   3. À l'événement <see cref="OnStartCombatRequested"/>, CombatInitializer lance la séquence.
/// </summary>
public class TrainingMenuUI : MonoBehaviour
{
    // ── État partagé (lu par CombatInitializer) ───────────────────────────
    public static AIDifficulty SelectedDifficulty = AIDifficulty.Normal;

    /// <summary>Déclenché quand l'utilisateur clique sur "Lancer le combat".</summary>
    public static event System.Action OnStartCombatRequested;

    // ── State interne ─────────────────────────────────────────────────────
    private GameObject _panelRoot;

    // =========================================================
    // LIFECYCLE
    // =========================================================
    private GameObject _canvasGO;

    private void Start()
    {
        EnsureEventSystem();
        BuildUI();
        Debug.Log($"[TrainingMenuUI] Menu spawné, difficulté courante : {SelectedDifficulty}");
    }

    /// <summary>
    /// Garantit la présence d'un EventSystem dans la scène
    /// (sinon les boutons ne reçoivent pas les clics).
    /// </summary>
    private void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include) == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            Debug.Log("[TrainingMenuUI] EventSystem créé automatiquement.");
        }
    }

    // =========================================================
    // CONSTRUCTION UI PROCÉDURALE
    // =========================================================
    private void BuildUI()
    {
        // Nettoyer l'ancien Canvas si rebuild (évite l'empilement)
        if (_canvasGO != null) Destroy(_canvasGO);
        _panelRoot = null;

        // Canvas overlay (sortingOrder très élevé pour passer au-dessus de tout HUD existant)
        _canvasGO = new GameObject("TrainingMenuCanvas");
        _canvasGO.transform.SetParent(transform, false);
        var canvas = _canvasGO.AddComponent<Canvas>();
        canvas.renderMode   = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10000;
        var scaler = _canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        _canvasGO.AddComponent<GraphicRaycaster>();

        // Panneau central
        _panelRoot = new GameObject("Panel");
        _panelRoot.transform.SetParent(_canvasGO.transform, false);
        var panelRT         = _panelRoot.AddComponent<RectTransform>();
        panelRT.anchorMin   = new Vector2(0.3f, 0.25f);
        panelRT.anchorMax   = new Vector2(0.7f, 0.75f);
        panelRT.offsetMin   = Vector2.zero;
        panelRT.offsetMax   = Vector2.zero;
        var bg              = _panelRoot.AddComponent<Image>();
        bg.color            = new Color(0f, 0f, 0f, 0.85f);

        AddText(_panelRoot.transform, "Niveau de difficulté", new Vector2(0.5f, 0.85f), 28);

        AddDifficultyButton(_panelRoot.transform, "Facile",         AIDifficulty.Easy,   new Vector2(0.5f, 0.65f));
        AddDifficultyButton(_panelRoot.transform, "Intermédiaire",  AIDifficulty.Normal, new Vector2(0.5f, 0.50f));
        AddDifficultyButton(_panelRoot.transform, "Expert",         AIDifficulty.Hard,   new Vector2(0.5f, 0.35f));

        AddStartButton(_panelRoot.transform, new Vector2(0.5f, 0.15f));
    }

    // ─── Bouton de sélection de difficulté ───────────────────────────────
    private void AddDifficultyButton(Transform parent, string label, AIDifficulty diff, Vector2 anchor)
    {
        var go = new GameObject("Btn_" + label);
        go.transform.SetParent(parent, false);

        var rt            = go.AddComponent<RectTransform>();
        rt.anchorMin      = anchor;
        rt.anchorMax      = anchor;
        rt.sizeDelta      = new Vector2(280f, 45f);
        rt.anchoredPosition = Vector2.zero;

        var img           = go.AddComponent<Image>();
        img.color         = (SelectedDifficulty == diff)
            ? new Color(0.2f, 0.4f, 0.7f, 0.9f)
            : new Color(0.3f, 0.3f, 0.3f, 0.9f);

        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(() =>
        {
            Debug.Log($"[TrainingMenuUI] Difficulté sélectionnée : {diff}");
            SelectedDifficulty = diff;
            BuildUI();  // redraw pour mettre à jour la couleur du bouton sélectionné
        });

        // Texte
        var txtGO = new GameObject("Text");
        txtGO.transform.SetParent(go.transform, false);
        var txtRT         = txtGO.AddComponent<RectTransform>();
        txtRT.anchorMin   = Vector2.zero;
        txtRT.anchorMax   = Vector2.one;
        txtRT.offsetMin   = Vector2.zero;
        txtRT.offsetMax   = Vector2.zero;
        var t             = txtGO.AddComponent<Text>();
        t.text            = label;
        t.font            = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize        = 18;
        t.color           = Color.white;
        t.alignment       = TextAnchor.MiddleCenter;
    }

    // ─── Bouton "Lancer le combat" ────────────────────────────────────────
    private void AddStartButton(Transform parent, Vector2 anchor)
    {
        var go = new GameObject("StartBtn");
        go.transform.SetParent(parent, false);

        var rt            = go.AddComponent<RectTransform>();
        rt.anchorMin      = anchor;
        rt.anchorMax      = anchor;
        rt.sizeDelta      = new Vector2(220f, 50f);
        rt.anchoredPosition = Vector2.zero;

        var img           = go.AddComponent<Image>();
        img.color         = new Color(0.15f, 0.6f, 0.15f, 0.95f);

        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(() =>
        {
            Debug.Log($"[TrainingMenuUI] Lancer le combat — difficulté finale : {SelectedDifficulty}");
            OnStartCombatRequested?.Invoke();
            // Détruit le menu (pas juste désactivé) pour être sûr qu'il ne reste pas en surimpression
            Destroy(gameObject);
        });

        // Texte
        var txtGO = new GameObject("Text");
        txtGO.transform.SetParent(go.transform, false);
        var txtRT         = txtGO.AddComponent<RectTransform>();
        txtRT.anchorMin   = Vector2.zero;
        txtRT.anchorMax   = Vector2.one;
        txtRT.offsetMin   = Vector2.zero;
        txtRT.offsetMax   = Vector2.zero;
        var t             = txtGO.AddComponent<Text>();
        t.text            = "Lancer le combat";
        t.font            = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize        = 18;
        t.color           = Color.white;
        t.alignment       = TextAnchor.MiddleCenter;
    }

    // ─── Texte titre ──────────────────────────────────────────────────────
    private void AddText(Transform parent, string text, Vector2 anchor, int size)
    {
        var go = new GameObject("Txt_" + text);
        go.transform.SetParent(parent, false);

        var rt            = go.AddComponent<RectTransform>();
        rt.anchorMin      = anchor;
        rt.anchorMax      = anchor;
        rt.sizeDelta      = new Vector2(400f, 40f);
        rt.anchoredPosition = Vector2.zero;

        var t             = go.AddComponent<Text>();
        t.text            = text;
        t.font            = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize        = size;
        t.color           = Color.white;
        t.alignment       = TextAnchor.MiddleCenter;
    }
}
