using System.Collections;
using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;

/// <summary>
/// Avatar réseau d'un joueur dans le Hub.
///
/// • Si photonView.IsMine  : invisible, suit la position de LocalPlayer et la broadcast.
/// • Si !photonView.IsMine : affiche un sprite + label avec le nom du joueur distant,
///                           se déplace par interpolation vers la position reçue.
///
/// Nécessite : PhotonView + PhotonTransformView sur le même GameObject.
/// Ce prefab doit être dans Assets/_Game/Resources/HubPlayerAvatar.prefab
/// (requis par PhotonNetwork.Instantiate).
/// </summary>
[RequireComponent(typeof(PhotonView))]
[RequireComponent(typeof(PhotonTransformView))]
public class HubPlayerAvatar : MonoBehaviourPunCallbacks
{
    // ── Références visuelles ──────────────────────────────────────────────
    [Header("Visuel")]
    [Tooltip("SpriteRenderer de l'avatar (affiché uniquement pour les joueurs distants).")]
    public SpriteRenderer avatarSprite;

    [Tooltip("Sprite par défaut si aucun sprite personnalisé n'est assigné.")]
    public Sprite fallbackSprite;

    [Header("Label")]
    [Tooltip("Décalage monde au-dessus du sprite pour le label de nom.")]
    public Vector3 labelOffset = new Vector3(0f, 0.7f, 0f);

    // ── État interne ──────────────────────────────────────────────────────
    Transform          _localPlayer;   // référence au LocalPlayer (uniquement si IsMine)
    TextMeshProUGUI    _nameLabel;
    Camera             _cam;

    const string HUB_SCENE_NAME = "Hub";

    // ── Couleurs du label ─────────────────────────────────────────────────
    static readonly Color LabelBg   = new Color(0f, 0f, 0f, 0.62f);
    static readonly Color LabelText = new Color(0.95f, 0.87f, 0.60f, 1f);

    // ── Lifecycle ─────────────────────────────────────────────────────────

    public override void OnEnable()
    {
        base.OnEnable();
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    public override void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        base.OnDisable();
    }

    void Awake()
    {
        _cam = Camera.main;

        if (photonView.IsMine)
        {
            // Avatar local : invisible — sert uniquement à broadcaster la position
            if (avatarSprite != null) avatarSprite.enabled = false;

            HubManager.OnClassChanged += HandleLocalClassChanged;
        }
        else
        {
            // Avatar distant : afficher sprite + label
            if (avatarSprite != null)
            {
                avatarSprite.enabled = true;
                if (avatarSprite.sprite == null && fallbackSprite != null)
                    avatarSprite.sprite = fallbackSprite;
            }

            BuildNameLabel();

            // Phase 5.7 — bulle de chat Global au-dessus de l'avatar distant
            // (rapprochée du joueur car HubChatBubble se positionne via worldOffset).
            if (GetComponent<HubChatBubble>() == null)
                gameObject.AddComponent<HubChatBubble>();
        }

        // Charger la classe embarquée dans l'instantiationData (tous avatars, IsMine et !IsMine)
        StartCoroutine(ApplyInstantiationDataNextFrame());

        // Masquer immédiatement si l'avatar est instancié hors du Hub
        ApplyVisibility();
    }

    void Update()
    {
        if (photonView.IsMine)
        {
            // Suivre le LocalPlayer → PhotonTransformView broadcast automatiquement cette position
            if (_localPlayer != null)
                transform.position = _localPlayer.position;
            return;
        }

        // Phase 5.8 — détection de clic sur l'avatar distant (rayon écran 48px) → PlayerContextMenu.
        // Pas de Collider/EventSystem ici car les avatars sont en world space sans UI.
        if (Input.GetMouseButtonDown(0) && _cam != null)
        {
            Vector3 sp = _cam.WorldToScreenPoint(transform.position);
            if (sp.z > 0f &&
                Vector2.Distance(Input.mousePosition, new Vector2(sp.x, sp.y)) <= 48f)
            {
                string username = photonView.Owner?.NickName;
                if (!string.IsNullOrEmpty(username))
                {
                    PlayerContextMenu.Open(username);
                    // Marquer le clic comme consommé pour que HubCharacterController
                    // n'enchaîne pas un déplacement vers la case de l'avatar cliqué.
                    HubInputState.MarkClickConsumedThisFrame();
                }
            }
        }
    }

    void LateUpdate()
    {
        UpdateLabelPosition();
    }

    void OnDestroy()
    {
        if (photonView.IsMine)
            HubManager.OnClassChanged -= HandleLocalClassChanged;

        // Nettoyer le label si le joueur quitte
        if (_nameLabel != null)
            Destroy(_nameLabel.transform.parent.gameObject);
    }

    // ── API publique ──────────────────────────────────────────────────────

    /// <summary>Appelé par HubNetworkSpawner juste après l'instantiation locale.</summary>
    public void LinkToLocalPlayer(Transform localPlayerTransform)
    {
        _localPlayer = localPlayerTransform;
    }

    // ── Construction du label ─────────────────────────────────────────────

    void BuildNameLabel()
    {
        var canvas = FindObjectOfType<Canvas>();
        if (canvas == null) return;

        string playerName = photonView.Owner?.NickName;
        if (string.IsNullOrEmpty(playerName)) playerName = "???";

        // Conteneur
        var go = new GameObject($"Label_{playerName}", typeof(RectTransform));
        go.transform.SetParent(canvas.transform, false);

        var rt = (RectTransform)go.transform;
        rt.sizeDelta = new Vector2(130f, 22f);
        rt.pivot     = new Vector2(0.5f, 0f);

        go.AddComponent<UnityEngine.UI.Image>().color = LabelBg;

        // Texte
        var textGo = new GameObject("T", typeof(RectTransform));
        textGo.transform.SetParent(go.transform, false);
        var tRt = (RectTransform)textGo.transform;
        tRt.anchorMin = Vector2.zero;
        tRt.anchorMax = Vector2.one;
        tRt.offsetMin = new Vector2(4f, 1f);
        tRt.offsetMax = new Vector2(-4f, -1f);

        _nameLabel               = textGo.AddComponent<TextMeshProUGUI>();
        _nameLabel.text          = playerName;
        _nameLabel.fontSize      = 10.5f;
        _nameLabel.color         = LabelText;
        _nameLabel.alignment     = TextAlignmentOptions.Center;
        _nameLabel.fontStyle     = FontStyles.Bold;
        _nameLabel.raycastTarget = false;
    }

    void UpdateLabelPosition()
    {
        if (_nameLabel == null || _cam == null) return;

        var rt = _nameLabel.transform.parent.GetComponent<RectTransform>();
        if (rt == null) return;

        Vector3 sp = _cam.WorldToScreenPoint(transform.position + labelOffset);
        rt.position = new Vector3(sp.x, sp.y, 0f);

        // Cacher si derrière la caméra
        bool visible = sp.z > 0f;
        if (rt.gameObject.activeSelf != visible)
            rt.gameObject.SetActive(visible);
    }

    // ── Visibilité hors-Hub ───────────────────────────────────────────────

    void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplyVisibility();
    }

    void ApplyVisibility()
    {
        bool inHub = SceneManager.GetActiveScene().name == HUB_SCENE_NAME;

        // Masquer le label Canvas (GameObject séparé) avant de désactiver le GameObject
        if (_nameLabel != null)
            _nameLabel.transform.parent.gameObject.SetActive(inHub);

        if (gameObject.activeSelf != inHub)
            gameObject.SetActive(inHub);
    }

    // ── Sync de la classe via RPC bufferisé ───────────────────────────────

    IEnumerator ApplyInstantiationDataNextFrame()
    {
        yield return null; // attendre que PlayerAnimator.Start() s'exécute
        var data = photonView.InstantiationData;
        if (data != null && data.Length > 0 && data[0] is int classIdInt)
        {
            var cls = HubManager.LoadClassById((NymoraClassId)classIdInt);
            if (cls != null && !string.IsNullOrEmpty(cls.characterKey))
            {
                var animator = GetComponent<PlayerAnimator>();
                if (animator != null) animator.LoadCharacterAnimations(cls.characterKey);
            }
        }
    }

    void HandleLocalClassChanged(ClassData cls)
    {
        if (!photonView.IsMine) return;
        BroadcastLocalClass();
    }

    void BroadcastLocalClass()
    {
        var cls = HubManager.Instance?.SelectedClass;
        if (cls == null) return;
        photonView.RPC(nameof(RpcSetHubClassId), Photon.Pun.RpcTarget.AllBuffered, (int)cls.classId);
    }

    [PunRPC]
    void RpcSetHubClassId(int classIdInt)
    {
        var cls = HubManager.LoadClassById((NymoraClassId)classIdInt);
        if (cls == null || string.IsNullOrEmpty(cls.characterKey)) return;
        var animator = GetComponent<PlayerAnimator>();
        if (animator != null) animator.LoadCharacterAnimations(cls.characterKey);
    }
}
