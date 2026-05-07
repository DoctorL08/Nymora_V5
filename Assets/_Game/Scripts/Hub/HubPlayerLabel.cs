using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Photon.Pun;

/// <summary>
/// Affiche le nom du joueur au-dessus de son personnage dans le hub,
/// UNIQUEMENT quand la souris survole le personnage.
/// Placer sur LocalPlayer (même GO que HubCharacterController).
/// </summary>
public class HubPlayerLabel : MonoBehaviour
{
    [Header("Position")]
    [Tooltip("Décalage monde au-dessus du sprite.")]
    public Vector3 worldOffset = new Vector3(0f, 1.85f, 0f);

    [Header("Hover")]
    [Tooltip("Rayon en pixels écran autour du personnage pour déclencher l'affichage.")]
    public float hoverPixelRadius = 52f;

    [Header("Nom de secours")]
    public string fallbackName = "Joueur";

    // ── Palette ──────────────────────────────────────────────────────────
    static readonly Color LabelBg   = new Color(0f,    0f,    0f,    0.62f);
    static readonly Color LabelText = new Color(0.95f, 0.87f, 0.60f, 1f);

    // ── Refs ─────────────────────────────────────────────────────────────
    Camera             _cam;
    Canvas             _canvas;
    RectTransform      _root;
    TextMeshProUGUI    _nameTmp;
    TextMeshProUGUI    _titleTmp;
    string             _baseName;
    bool               _isLocalLabel;

    // ── Lifecycle ─────────────────────────────────────────────────────────

    void Start()
    {
        _cam    = Camera.main;
        _canvas = FindObjectOfType<Canvas>();
        if (_canvas != null) CreateLabel();
    }

    void OnEnable()
    {
        ClanManager.OnClanChanged       += OnClanChanged;
        CosmeticManager.OnCosmeticChanged += OnCosmeticChanged;
    }

    void OnDisable()
    {
        ClanManager.OnClanChanged       -= OnClanChanged;
        CosmeticManager.OnCosmeticChanged -= OnCosmeticChanged;
    }

    void Update()
    {
        if (_root == null || _cam == null) return;

        // Vérifier si la souris est dans le rayon autour du personnage
        Vector3 sp   = _cam.WorldToScreenPoint(transform.position);
        float   dist = Vector2.Distance(Input.mousePosition, new Vector2(sp.x, sp.y));
        bool    over = dist <= hoverPixelRadius;

        if (_root.gameObject.activeSelf != over)
            _root.gameObject.SetActive(over);
    }

    void LateUpdate()
    {
        if (_root == null || !_root.gameObject.activeSelf || _cam == null) return;
        Vector3 sp     = _cam.WorldToScreenPoint(transform.position + worldOffset);
        _root.position = new Vector3(sp.x, sp.y, 0f);
    }

    // ── Construction UI ───────────────────────────────────────────────────

    void CreateLabel()
    {
        // Joueur distant → NickName du propriétaire Photon
        // Joueur local   → AccountManager > PhotonNetwork.NickName > fallback
        var pv = GetComponent<PhotonView>();
        string name;
        if (pv != null && !pv.IsMine)
        {
            _isLocalLabel = false;
            name = pv.Owner?.NickName ?? "";
            if (string.IsNullOrEmpty(name)) name = fallbackName;
        }
        else
        {
            _isLocalLabel = true;
            name = AccountManager.Instance != null && AccountManager.Instance.IsLoggedIn
                ? AccountManager.Instance.CurrentAccount.displayName
                : string.IsNullOrEmpty(PhotonNetwork.NickName)
                    ? fallbackName
                    : PhotonNetwork.NickName;
        }
        _baseName = name;

        var go = new GameObject("PlayerNameLabel", typeof(RectTransform));
        go.transform.SetParent(_canvas.transform, false);

        _root           = (RectTransform)go.transform;
        _root.sizeDelta = new Vector2(140f, 32f);
        _root.pivot     = new Vector2(0.5f, 0f);
        go.SetActive(false);    // caché au départ — visible au survol uniquement

        go.AddComponent<Image>().color = LabelBg;

        var tGo = new GameObject("T", typeof(RectTransform));
        tGo.transform.SetParent(go.transform, false);
        var tRt = (RectTransform)tGo.transform;
        tRt.anchorMin = new Vector2(0f, 0.5f);
        tRt.anchorMax = new Vector2(1f, 1f);
        tRt.offsetMin = new Vector2(4f, 0f);
        tRt.offsetMax = new Vector2(-4f, -1f);

        _nameTmp               = tGo.AddComponent<TextMeshProUGUI>();
        _nameTmp.fontSize      = 10.5f;
        _nameTmp.color         = LabelText;
        _nameTmp.alignment     = TextAlignmentOptions.Center;
        _nameTmp.fontStyle     = FontStyles.Bold;
        _nameTmp.raycastTarget = false;

        var sGo = new GameObject("Sub", typeof(RectTransform));
        sGo.transform.SetParent(go.transform, false);
        var sRt = (RectTransform)sGo.transform;
        sRt.anchorMin = new Vector2(0f, 0f);
        sRt.anchorMax = new Vector2(1f, 0.5f);
        sRt.offsetMin = new Vector2(4f, 1f);
        sRt.offsetMax = new Vector2(-4f, 0f);

        _titleTmp               = sGo.AddComponent<TextMeshProUGUI>();
        _titleTmp.fontSize      = 8f;
        _titleTmp.color         = LabelText;
        _titleTmp.alignment     = TextAlignmentOptions.Center;
        _titleTmp.fontStyle     = FontStyles.Italic;
        _titleTmp.raycastTarget = false;
        _titleTmp.gameObject.SetActive(false);

        RefreshLabel();
    }

    /// <summary>Met à jour le nom affiché (utile si le NickName change après Start).</summary>
    public void SetName(string name)
    {
        _baseName = name;
        RefreshLabel();
    }

    // ── Composition + cosmétiques ─────────────────────────────────────────

    void RefreshLabel()
    {
        if (_nameTmp == null) return;

        string displayName = _baseName;

        // Tag clan : appliqué seulement sur le label local en V0 mock.
        if (_isLocalLabel
            && ClanManager.Instance != null
            && ClanManager.Instance.GetClan() != null)
        {
            var clan = ClanManager.Instance.GetClan();
            if (clan != null && !string.IsNullOrEmpty(clan.tag))
                displayName = $"[{clan.tag}] {_baseName}";
        }
        _nameTmp.text = displayName;

        // Titre : appliqué seulement sur le label local en V0 mock.
        string title = "";
        if (_isLocalLabel && CosmeticManager.Instance != null)
        {
            var data = CosmeticManager.Instance.GetEquippedData(CosmeticType.Title);
            if (data != null && !string.IsNullOrEmpty(data.TextValue))
                title = data.TextValue;
        }

        if (string.IsNullOrEmpty(title))
        {
            _titleTmp.text = "";
            _titleTmp.gameObject.SetActive(false);
        }
        else
        {
            _titleTmp.text = title;
            _titleTmp.gameObject.SetActive(true);
        }
    }

    void OnClanChanged(ClanData _)
    {
        if (_isLocalLabel) RefreshLabel();
    }

    void OnCosmeticChanged(CosmeticType type, string _)
    {
        if (_isLocalLabel && type == CosmeticType.Title) RefreshLabel();
    }
}
