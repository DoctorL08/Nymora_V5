using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Anime une Image UI avec les frames IDLE d'une classe Nymora dans une direction isométrique donnée.
/// Charge les sprites depuis Resources/Characters/Frames/{ClassName}_idle_{suffix}/.
/// Si aucune frame n'est trouvée (ex : Necram), fallback sur l'icône ClassData.
/// </summary>
[RequireComponent(typeof(Image))]
public class ClassPreviewAnimator : MonoBehaviour
{
    // ── Directions ───────────────────────────────────────────────────────────
    private static readonly string[] DirectionSuffixes = { "SO", "SE", "NE", "NO" };

    // ── State ────────────────────────────────────────────────────────────────
    private Image        _image;
    private Sprite[]     _frames;
    private int          _directionIndex = 0;
    private NymoraClassId _currentClassId;
    private bool         _hasFrames;
    private Coroutine    _animCoroutine;
    private float        _fps = 8f;

    // ── Lifecycle ─────────────────────────────────────────────────────────────
    void Awake()
    {
        _image = GetComponent<Image>();
    }

    void OnDestroy()
    {
        StopAnimation();
    }

    // ── Public API ────────────────────────────────────────────────────────────

    /// <summary>Change la classe affichée et recharge les frames IDLE.</summary>
    public void SetClass(NymoraClassId classId)
    {
        _currentClassId = classId;
        LoadFrames();
        Play();
    }

    /// <summary>Définit la direction (0=SO, 1=SE, 2=NE, 3=NO) et recharge les frames.</summary>
    public void SetDirection(int directionIndex)
    {
        _directionIndex = ((directionIndex % 4) + 4) % 4;
        LoadFrames();
        Play();
    }

    /// <summary>Cycle la direction de +1 ou -1.</summary>
    public void CycleDirection(int delta)
    {
        SetDirection(_directionIndex + delta);
    }

    /// <summary>Démarre l'animation (relance si déjà active).</summary>
    public void Play()
    {
        StopAnimation();
        if (!_hasFrames)
        {
            // Fallback statique — frame déjà affichée dans LoadFrames
            return;
        }
        _animCoroutine = StartCoroutine(AnimLoop());
    }

    /// <summary>Arrête l'animation.</summary>
    public void Stop()
    {
        StopAnimation();
    }

    /// <summary>Change la vitesse d'animation (frames par seconde).</summary>
    public void SetSpeed(float fps)
    {
        _fps = Mathf.Max(1f, fps);
        // Relancer avec la nouvelle vitesse si en cours
        if (_animCoroutine != null)
            Play();
    }

    // ── Privé ─────────────────────────────────────────────────────────────────

    private void LoadFrames()
    {
        string suffix    = DirectionSuffixes[_directionIndex];
        // Utiliser la clé de classe (enum nom) — ex: "Ghostra", "Soulrender", "Necram"
        string className = _currentClassId.ToString();
        string path      = $"Characters/Frames/{className}_idle_{suffix}";

        var loaded = Resources.LoadAll<Sprite>(path);

        if (loaded != null && loaded.Length > 0)
        {
            // Trier par nom (Resources.LoadAll ne garantit pas l'ordre)
            System.Array.Sort(loaded, (a, b) =>
                System.String.Compare(a.name, b.name, System.StringComparison.Ordinal));
            _frames    = loaded;
            _hasFrames = true;
        }
        else
        {
            // Fallback : icône ClassData
            _frames    = null;
            _hasFrames = false;
            ApplyFallbackIcon();
        }
    }

    private void ApplyFallbackIcon()
    {
        // ClassData n'a pas de champ icon — tenter le chargement d'un sprite nommé {ClassName}_icon
        string className = _currentClassId.ToString();
        var icon = Resources.Load<Sprite>($"Characters/{className}_icon");
        if (icon != null)
        {
            _image.sprite = icon;
        }
        else
        {
            // Rien disponible — laisser l'image vide sans crasher
            _image.sprite = null;
        }
    }

    private IEnumerator AnimLoop()
    {
        if (_frames == null || _frames.Length == 0) yield break;

        int index = 0;
        float delay = 1f / _fps;

        while (true)
        {
            _image.sprite = _frames[index];
            index         = (index + 1) % _frames.Length;
            yield return new WaitForSeconds(delay);
        }
    }

    private void StopAnimation()
    {
        if (_animCoroutine != null)
        {
            StopCoroutine(_animCoroutine);
            _animCoroutine = null;
        }
    }
}
