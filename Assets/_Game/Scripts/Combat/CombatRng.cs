using System;
using UnityEngine;

/// <summary>
/// RNG déterministe cantonné au gameplay combat. Seedé par <see cref="InitForMatch"/> en début
/// de match avec un entier identique sur tous les clients (en réseau : dérivé du nom de la room
/// via FNV-1a, idem que <see cref="ArenaGenerator"/>). Tous les sites Random.* qui doivent rester
/// identiques entre les deux clients d'un duel doivent passer par cette API.
///
/// Les sites cosmétiques (jitter FloatingDamage, particles, animations VFX) continuent à utiliser
/// <see cref="UnityEngine.Random"/> et n'impactent pas la synchronisation gameplay.
///
/// L'ordre d'appel doit être identique sur les deux clients pour rester déterministe — c'est garanti
/// tant que tous les calculs gameplay sont alimentés par les mêmes RPC ordonnés (mode Reliable).
/// </summary>
public static class CombatRng
{
    static System.Random _rng;
    static int _matchSeed;
    static bool _initialized;

    public static bool IsInitialized => _initialized;
    public static int MatchSeed => _matchSeed;

    /// <summary>Seed le RNG pour la durée du match. Appelé une seule fois par
    /// <see cref="CombatInitializer"/> avant le premier tour.</summary>
    public static void InitForMatch(int seed)
    {
        _matchSeed = seed;
        _rng = new System.Random(seed);
        _initialized = true;
        Debug.Log($"[CombatRng] InitForMatch seed={seed}");
    }

    /// <summary>Retour aléatoire entre <paramref name="minInclusive"/> et <paramref name="maxExclusive"/>.
    /// Sémantique identique à <see cref="UnityEngine.Random.Range(int,int)"/>.</summary>
    public static int Range(int minInclusive, int maxExclusive)
    {
        EnsureInitialized();
        if (maxExclusive <= minInclusive) return minInclusive;
        return _rng.Next(minInclusive, maxExclusive);
    }

    /// <summary>Float [0,1) — sémantique identique à <see cref="UnityEngine.Random.value"/>.</summary>
    public static float Value
    {
        get
        {
            EnsureInitialized();
            return (float)_rng.NextDouble();
        }
    }

    /// <summary>Float dans [<paramref name="min"/>, <paramref name="max"/>].</summary>
    public static float Range(float min, float max)
    {
        EnsureInitialized();
        return min + (float)_rng.NextDouble() * (max - min);
    }

    /// <summary>Réinitialise complètement (uniquement pour tests / re-match dans la même session).</summary>
    public static void Reset()
    {
        _rng = null;
        _matchSeed = 0;
        _initialized = false;
    }

    static void EnsureInitialized()
    {
        if (_initialized) return;
        // Fallback défensif : si un site appelle CombatRng avant InitForMatch (cas hors flow normal :
        // scène ouverte directement en Editor sans CombatInitializer), on seed sur le tick système
        // pour éviter NRE. Pas de garantie de sync, mais pas de crash. Warning explicite.
        int fallback = unchecked((int)DateTime.UtcNow.Ticks);
        Debug.LogWarning($"[CombatRng] EnsureInitialized fallback seed={fallback} — InitForMatch n'a pas été appelé. " +
                         "Ce chemin ne doit jamais arriver en flow normal (CombatInitializer.InitSequence).");
        _matchSeed = fallback;
        _rng = new System.Random(fallback);
        _initialized = true;
    }
}
