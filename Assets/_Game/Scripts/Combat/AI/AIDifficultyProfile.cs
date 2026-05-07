/// <summary>
/// Profil de comportement de l'IA pour un niveau de difficulté donné.
/// Contient tous les paramètres qui varient selon la difficulté (délais, seuils, comportement).
/// </summary>
[System.Serializable]
public class AIDifficultyProfile
{
    public AIDifficulty difficulty;

    [UnityEngine.Tooltip("Délai (s) avant que l'IA commence à jouer — simule la réflexion.")]
    public float thinkDelaySeconds = 0.6f;

    [UnityEngine.Tooltip("Délai (s) entre chaque action de l'IA.")]
    public float actionDelaySeconds = 0.4f;

    [UnityEngine.Tooltip("Probabilité (0-1) de choisir un sort offensif plutôt qu'utilitaire.")]
    public float aggressiveness = 0.5f;

    [UnityEngine.Tooltip("Seuil de PV (0-1) en dessous duquel l'IA se soigne en priorité.")]
    public float healThreshold = 0.4f;

    [UnityEngine.Tooltip("Si vrai, l'IA tient compte de l'état de son passif pour prioriser ses actions.")]
    public bool passiveAware = false;

    [UnityEngine.Tooltip("Si vrai, l'IA tient compte du positionnement (dos, distance) pour optimiser ses sorts.")]
    public bool optimizesPositioning = false;

    [UnityEngine.Tooltip("Nombre de tours d'anticipation (0 = réactif, 1 = prévoit 1 tour, 2 = mini-lookahead).")]
    public int lookAheadTurns = 0;
}
