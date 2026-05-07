using UnityEngine;

/// <summary>
/// Phase 5.4 — Listener qui distribue les bonus Nymos lors du déblocage d'un achievement.
/// Singleton persistant DontDestroyOnLoad, créé automatiquement via RuntimeInitializeOnLoadMethod.
/// Découplage volontaire : AchievementManager (5.3) reste agnostique de l'économie Nymos (5.4).
/// </summary>
[DisallowMultipleComponent]
public class AchievementRewardListener : MonoBehaviour
{
    public static AchievementRewardListener Instance { get; private set; }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    void OnEnable()
    {
        AchievementManager.OnAchievementUnlocked += HandleAchievementUnlocked;
    }

    void OnDisable()
    {
        AchievementManager.OnAchievementUnlocked -= HandleAchievementUnlocked;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void HandleAchievementUnlocked(string achievementId)
    {
        int reward = AchievementRewards.GetReward(achievementId);
        if (reward <= 0) return;

        if (NymoManager.Instance == null)
        {
            Debug.LogWarning($"[AchievementRewardListener] NymoManager absent — bonus {reward} Ñ non attribué pour {achievementId}.");
            return;
        }

        NymoManager.Instance.AddNymos(reward);
        Debug.Log($"[AchievementRewardListener] Achievement {achievementId} → +{reward} Ñ.");
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance == null)
        {
            var go = new GameObject("AchievementRewardListener");
            go.AddComponent<AchievementRewardListener>();
        }
    }
}
