using System;

/// <summary>
/// Phase 5.7 — Types de données du système de chat.
/// Aucune logique réseau ici — uniquement les enums et structures sérialisables.
/// </summary>
public enum ChatChannelType
{
    Global,
    PrivateMessage,
    Combat,
    Clan,
    System
}

[Serializable]
public class ChatMessage
{
    public ChatChannelType channelType;
    public string sender;
    public string recipient;     // vide sauf PrivateMessage
    public string text;
    public long timestampUtc;    // unix seconds
    public bool isLocalOnly;     // true pour Système / Clan V0 mock

    public string FormatTimestamp(bool show)
    {
        if (!show) return string.Empty;
        var dt = DateTimeOffset.FromUnixTimeSeconds(timestampUtc).ToLocalTime();
        return $"[{dt:HH:mm}] ";
    }
}
