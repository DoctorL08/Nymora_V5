using System.Collections.Generic;
using UnityEngine;
using DG.Tweening;

[RequireComponent(typeof(SpriteRenderer))]
public class CharacterCircle : MonoBehaviour
{
    private SpriteRenderer _renderer;
    private PassiveManager _passive;
    private Tween _activeTween;
    private ParticleSystem _particleSystem;
    private Color _baseColor = Color.white;
    private Color _classColor = Color.white;
    private int   _currentPalier;
    private bool  _initialized;

    private static Sprite _runtimeCircleSprite;

    private static readonly Dictionary<NymoraClassId, Color> ClassColors = new Dictionary<NymoraClassId, Color>
    {
        { NymoraClassId.Soulrender, new Color(0.545f, 0f,     0f) },
        { NymoraClassId.Ghostra,    new Color(0.290f, 0.565f, 0.886f) },
        { NymoraClassId.Necram,     new Color(0.247f, 0.725f, 0.314f) },
    };

    private void Awake()
    {
        _renderer = GetComponent<SpriteRenderer>();
        if (_renderer.sprite == null)
            _renderer.sprite = GetOrCreateCircleSprite();
    }

    private void OnEnable()
    {
        CosmeticManager.OnCosmeticChanged += OnCosmeticChanged;
    }

    private void OnDisable()
    {
        CosmeticManager.OnCosmeticChanged -= OnCosmeticChanged;
    }

    public void Initialize(PassiveManager manager, NymoraClassId classId)
    {
        _passive = manager;
        if (ClassColors.TryGetValue(classId, out var col))
            _classColor = col;
        else
            _classColor = Color.white;

        _baseColor   = ResolveAuraColor(_classColor);
        _initialized = true;

        if (_passive != null)
        {
            _passive.OnPalierChanged += ApplyPalier;
            ApplyPalier(_passive.NymoPalier);
        }
    }

    private static Color ResolveAuraColor(Color classFallback)
    {
        if (CosmeticManager.Instance == null) return classFallback;
        var data = CosmeticManager.Instance.GetEquippedData(CosmeticType.AuraColor);
        return data != null ? data.ColorValue : classFallback;
    }

    private void OnCosmeticChanged(CosmeticType type, string _)
    {
        if (type != CosmeticType.AuraColor || !_initialized) return;
        _baseColor = ResolveAuraColor(_classColor);
        ApplyPalier(_currentPalier);
    }

    public void ApplyPalier(int palier)
    {
        _currentPalier = palier;
        _activeTween?.Kill();
        _activeTween = null;
        transform.localScale = Vector3.one;

        switch (palier)
        {
            case 0: // Base — cercle statique, semi-transparent
                _renderer.color = new Color(_baseColor.r, _baseColor.g, _baseColor.b, 0.5f);
                StopParticles();
                break;

            case 1: // Éveillé — pulse lent
                _renderer.color = new Color(_baseColor.r, _baseColor.g, _baseColor.b, 0.7f);
                _activeTween = transform.DOScale(1.15f, 0.6f)
                    .SetLoops(-1, LoopType.Yoyo)
                    .SetEase(Ease.InOutSine)
                    .SetLink(gameObject);
                StopParticles();
                break;

            case 2: // Enragé — aura large + particules
                _renderer.color = new Color(_baseColor.r, _baseColor.g, _baseColor.b, 0.9f);
                transform.localScale = Vector3.one * 1.4f;
                StartParticles();
                break;
        }
    }

    private void StartParticles()
    {
        if (_particleSystem == null)
        {
            var go = new GameObject("CircleParticles");
            go.transform.SetParent(transform, false);
            _particleSystem = go.AddComponent<ParticleSystem>();

            var main = _particleSystem.main;
            main.startLifetime  = 1.0f;
            main.startSpeed     = 0.3f;
            main.startSize      = 0.08f;
            main.startColor     = _baseColor;
            main.maxParticles   = 20;

            var emission = _particleSystem.emission;
            emission.rateOverTime = 12f;

            var shape = _particleSystem.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius    = 0.4f;
        }
        _particleSystem.Play();
    }

    private void StopParticles()
    {
        if (_particleSystem != null)
            _particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void OnDestroy()
    {
        _activeTween?.Kill();
        if (_passive != null)
            _passive.OnPalierChanged -= ApplyPalier;
    }

    // ── Sprite cercle généré procéduralement (anneau avec dégradé elliptique) ──
    private static Sprite GetOrCreateCircleSprite()
    {
        if (_runtimeCircleSprite != null) return _runtimeCircleSprite;

        const int size = 128;
        var tex    = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Point;
        tex.wrapMode   = TextureWrapMode.Clamp;

        var    pixels = new Color[size * size];
        Vector2 center = new Vector2(size / 2f, size / 2f);
        float outerR = size * 0.48f;
        float innerR = size * 0.42f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center);
                float a;
                if      (d > outerR) a = 0f;
                else if (d > innerR) a = Mathf.Lerp(1f, 0f, (d - innerR) / (outerR - innerR));
                else                 a = 1f;

                // Fondu vertical pour effet "vue isométrique"
                float yNorm = (y - center.y) / (size * 0.5f);
                if (Mathf.Abs(yNorm) > 0.5f)
                    a *= Mathf.Lerp(1f, 0f, (Mathf.Abs(yNorm) - 0.5f) * 2f);

                pixels[y * size + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();

        _runtimeCircleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 200f);
        return _runtimeCircleSprite;
    }
}
