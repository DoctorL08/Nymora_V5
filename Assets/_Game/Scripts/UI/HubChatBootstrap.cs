using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Phase 5.7 — Bootstrap auto du ChatUI dans la scène Hub.
///
/// [RuntimeInitializeOnLoadMethod] s'abonne à SceneManager.sceneLoaded.
/// - Entrée "Hub" : instancie GO "ChatUI_Hub" parent Canvas, Initialize(Mode.Floating).
/// - Sortie Hub  : détruit le GO (le chat flottant n'a pas de sens en combat).
/// Protection doublon : _activeChatUI statique + FindObjectOfType avant instanciation.
/// </summary>
public static class HubChatBootstrap
{
    static GameObject _activeChatUI;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        // Cas où la scène Hub est déjà chargée au moment du bootstrap.
        var active = SceneManager.GetActiveScene();
        if (active.IsValid() && active.name == "Hub") SpawnForHub();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "Hub") SpawnForHub();
        else DestroyHubChat();
    }

    static void SpawnForHub()
    {
        if (_activeChatUI != null) return;

        var existing = Object.FindObjectOfType<ChatUI>();
        if (existing != null && existing.mode == ChatUI.Mode.Floating)
        {
            _activeChatUI = existing.gameObject;
            return;
        }

        Canvas canvas = Object.FindObjectOfType<Canvas>();
        if (canvas == null)
        {
            Debug.LogWarning("[HubChatBootstrap] Aucun Canvas actif dans la scène Hub — ChatUI non instancié.");
            return;
        }

        var go = new GameObject("ChatUI_Hub");
        go.SetActive(false);                 // empêche Awake de construire avant que mode soit set
        go.transform.SetParent(canvas.transform, false);
        var chatUI = go.AddComponent<ChatUI>();
        chatUI.mode = ChatUI.Mode.Floating;
        go.SetActive(true);                  // Awake → BuildUI avec mode=Floating

        _activeChatUI = go;
        Debug.Log("[HubChatBootstrap] ChatUI_Hub instancié en mode Floating.");
    }

    static void DestroyHubChat()
    {
        if (_activeChatUI == null) return;
        Object.Destroy(_activeChatUI);
        _activeChatUI = null;
    }
}
