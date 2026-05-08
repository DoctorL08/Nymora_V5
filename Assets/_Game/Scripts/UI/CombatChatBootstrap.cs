using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Phase 5.7 — Bootstrap auto du ChatUI en scène combat (Ranked1v1, Training, etc.).
///
/// - Détecte toute scène ≠ "Hub" et ≠ "MainMenu".
/// - Instancie GO "ChatUI_Combat" parent Canvas, Initialize(Mode.Fixed).
/// - Crée un CombatLogToChatBridge persistant qui relaie CombatLog.OnMessage vers
///   ChatSystem.EmitSystem (V0). OnChatMessage volontairement non-abonné pour éviter
///   double émission via OracleCombatNetBridge.TrySubmitChat.
///
/// Note : l'ancien CombatChatUI legacy a été supprimé (Phase 5.7 update). Les scènes
/// Training.unity / Ranked1v1.unity peuvent encore contenir un GameObject vide
/// "CombatChatUI" → Missing Script warning bénin, à nettoyer manuellement dans Unity.
/// </summary>
public static class CombatChatBootstrap
{
    static GameObject _activeChatUI;
    static CombatLogToChatBridge _bridge;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        var active = SceneManager.GetActiveScene();
        if (active.IsValid() && IsCombatSceneName(active.name)) SpawnForCombat(active.name);
    }

    static bool IsCombatSceneName(string name) =>
        !string.IsNullOrEmpty(name) && name != "Hub" && name != "MainMenu";

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (IsCombatSceneName(scene.name)) SpawnForCombat(scene.name);
        else DestroyCombatChat();
    }

    static void SpawnForCombat(string sceneName)
    {
        if (_activeChatUI != null)
        {
            EnsureBridge();
            return;
        }

        var existing = Object.FindObjectOfType<ChatUI>();
        if (existing != null && existing.mode == ChatUI.Mode.Fixed)
        {
            _activeChatUI = existing.gameObject;
            EnsureBridge();
            return;
        }

        Canvas canvas = Object.FindObjectOfType<Canvas>();
        if (canvas == null)
        {
            Debug.LogWarning($"[CombatChatBootstrap] Aucun Canvas dans {sceneName} — ChatUI non instancié.");
            return;
        }

        var go = new GameObject("ChatUI_Combat");
        go.SetActive(false);                 // empêche Awake avant que mode soit set
        go.transform.SetParent(canvas.transform, false);
        var chatUI = go.AddComponent<ChatUI>();
        chatUI.mode = ChatUI.Mode.Fixed;
        go.SetActive(true);                  // Awake → BuildUI avec mode=Fixed

        _activeChatUI = go;
        Debug.Log($"[CombatChatBootstrap] ChatUI_Combat instancié dans {sceneName}.");
        EnsureBridge();
    }

    static void DestroyCombatChat()
    {
        if (_activeChatUI != null)
        {
            Object.Destroy(_activeChatUI);
            _activeChatUI = null;
        }
    }

    static void EnsureBridge()
    {
        if (_bridge != null) return;
        var bridgeGo = new GameObject("CombatLogToChatBridge");
        Object.DontDestroyOnLoad(bridgeGo);
        _bridge = bridgeGo.AddComponent<CombatLogToChatBridge>();
    }
}

/// <summary>
/// MonoBehaviour persistant : écoute CombatLog et relaie les logs vers ChatSystem.
/// V0 : tous les logs combat arrivent dans le canal Système (compromis car SendCombat
/// nécessite un sender nommé et un canal réseau, alors que les logs sont sans auteur).
/// </summary>
public sealed class CombatLogToChatBridge : MonoBehaviour
{
    void Awake()
    {
        CombatLog.OnMessage += OnCombatLogMessage;
    }

    void OnDestroy()
    {
        CombatLog.OnMessage -= OnCombatLogMessage;
    }

    void OnCombatLogMessage(string msg)
    {
        if (string.IsNullOrEmpty(msg)) return;
        ChatSystem.Instance?.EmitSystem(msg);
    }
}
