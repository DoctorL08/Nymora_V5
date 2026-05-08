using System;
using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Phase 5.7 — Pont entre le canal Global de ChatSystem et les bulles HubChatBubble
/// au-dessus des personnages dans le Hub. Reproduit le feedback communautaire de
/// l'ancien chat (un message Global → bulle blanche au-dessus du joueur émetteur).
///
/// • Local (l'utilisateur courant)  : utilise la HubChatBubble portée par LocalPlayer
///   (ajoutée par OracleHubSceneBuilder).
/// • Distant (autres joueurs Hub)   : utilise la HubChatBubble portée par leur
///   HubPlayerAvatar (ajoutée par HubPlayerAvatar.Awake si !IsMine).
///
/// Filtres : uniquement canal Global, uniquement scène "Hub". Les autres canaux
/// (Privé, Combat, Clan, Système) n'émettent aucune bulle.
/// </summary>
public class HubChatBubbleBridge : MonoBehaviour
{
    static GameObject _instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (_instance != null) return;
        _instance = new GameObject("HubChatBubbleBridge");
        DontDestroyOnLoad(_instance);
        _instance.AddComponent<HubChatBubbleBridge>();
    }

    void OnEnable()  => ChatSystem.OnMessageReceived += HandleMessage;
    void OnDisable() => ChatSystem.OnMessageReceived -= HandleMessage;

    void HandleMessage(ChatMessage msg)
    {
        if (msg == null) return;
        if (msg.channelType != ChatChannelType.Global) return;
        if (SceneManager.GetActiveScene().name != "Hub") return;
        if (string.IsNullOrEmpty(msg.text)) return;

        var bubble = ResolveBubble(msg.sender);
        if (bubble != null)
        {
            bubble.ShowMessage(msg.text);
        }
        else
        {
            Debug.LogWarning($"[HubChatBubbleBridge] Pas de HubChatBubble trouvée pour sender=\"{msg.sender}\" — bulle non affichée. Vérifie que LocalPlayer a un HubChatBubble (OracleHubSceneBuilder) ou que HubPlayerAvatar.Awake ajoute bien le composant pour les distants.");
        }
    }

    HubChatBubble ResolveBubble(string senderName)
    {
        if (string.IsNullOrEmpty(senderName)) return null;

        // 1) Sender distant (match strict sur HubPlayerAvatar.Owner.NickName).
        foreach (var av in FindObjectsOfType<HubPlayerAvatar>())
        {
            var pv = av.photonView;
            if (pv == null || pv.Owner == null || pv.IsMine) continue;
            if (string.Equals(pv.Owner.NickName, senderName, StringComparison.OrdinalIgnoreCase))
            {
                var bubble = av.GetComponent<HubChatBubble>();
                if (bubble == null) bubble = av.gameObject.AddComponent<HubChatBubble>();
                return bubble;
            }
        }

        // 2) Sinon : sender local (ou fallback "Joueur" non loggué) → bulle sur LocalPlayer.
        // On reconnaît le LocalPlayer comme le seul HubChatBubble sur un GO sans PhotonView.
        foreach (var b in FindObjectsOfType<HubChatBubble>())
        {
            if (b.GetComponent<PhotonView>() == null) return b;
        }

        // 3) Aucun HubChatBubble n'existe encore (scène Hub créée avant HubChatBubble.cs
        // OU OracleHubSceneBuilder pas relancé) → on l'ajoute dynamiquement sur le LocalPlayer.
        // Le LocalPlayer est identifié par son HubCharacterController (un seul attendu en scène).
        var localChar = FindObjectOfType<HubCharacterController>();
        if (localChar != null)
        {
            return localChar.gameObject.AddComponent<HubChatBubble>();
        }
        return null;
    }
}
