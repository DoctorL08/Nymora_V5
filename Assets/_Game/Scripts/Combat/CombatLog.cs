using System;
using UnityEngine;

/// <summary>Journal de combat texte pour HUD / consoles.</summary>
public static class CombatLog
{
    /// <summary>Messages de log de combat (effets de sort, etc.).</summary>
    public static event Action<string> OnMessage;

    /// <summary>Messages de chat joueur : (nomJoueur, texte).</summary>
    public static event Action<string, string> OnChatMessage;

    /// <summary>Phase 6 — événement strongly-typed déclenché à chaque application de dégâts (cible, montant). Utilisé par CombatStatsTracker pour calculer le "meilleur tour".</summary>
    public static event Action<TacticalCharacter, int> OnDamageDealt;

    public static void Append(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        Debug.Log("[CombatLog] " + message);
        OnMessage?.Invoke(message);
    }

    /// <summary>Diffuse un message de chat émis par un joueur.</summary>
    public static void AppendChat(string sender, string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        OnChatMessage?.Invoke(sender ?? "?", message);
    }

    public static void AppendDamage(TacticalCharacter target, int amount)
    {
        if (target == null) return;
        OnDamageDealt?.Invoke(target, amount);
        Append($"{target.name} subit <b>{amount}</b> dégât(s).");
    }

    public static void AppendHeal(TacticalCharacter target, int amount)
    {
        if (target == null) return;
        Append($"{target.name} récupère <b>{amount}</b> PV.");
    }

    public static void AppendSpell(TacticalCharacter caster, SpellData spell)
    {
        if (caster == null || spell == null) return;
        Append($"{caster.name} lance <b>{spell.spellName}</b>.");
    }
}
