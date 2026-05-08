using UnityEngine;

/// <summary>
/// Phase 5.8 — Helper statique pour signaler qu'un clic a été consommé par un autre
/// système (ex : ouverture de PlayerContextMenu via HubPlayerAvatar) afin que
/// HubCharacterController n'enchaîne pas un MoveFree() sur la même frame.
///
/// Pattern "click frame number" : pas besoin de reset explicite — la valeur expire
/// d'elle-même à la frame suivante via la comparaison Time.frameCount.
/// </summary>
public static class HubInputState
{
    static int _consumedFrame = -1;

    public static void MarkClickConsumedThisFrame()
    {
        _consumedFrame = Time.frameCount;
    }

    public static bool WasClickConsumedThisFrame()
    {
        return _consumedFrame == Time.frameCount;
    }
}
