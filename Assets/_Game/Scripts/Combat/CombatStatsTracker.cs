using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Phase 6 — Tracke les stats du combat courant pour alimenter PostMatchScreen.
///
/// V0 : "meilleur tour" = numéro de tour où le joueur local a infligé le plus de dégâts cumulés.
/// S'abonne à CombatLog.OnDamageDealt et résout team via OracleCombatNetBridge.
/// Le tracker se reset automatiquement à chaque nouveau combat (Reset() appelé par CombatInitializer.StartCombat).
/// </summary>
public static class CombatStatsTracker
{
    static readonly Dictionary<int, int> _localDamageByRound = new Dictionary<int, int>();
    static bool _hooked;

    public static int BestRound { get; private set; }
    public static int BestRoundDamage { get; private set; }

    public static void Reset()
    {
        _localDamageByRound.Clear();
        BestRound = 0;
        BestRoundDamage = 0;
        if (!_hooked)
        {
            CombatLog.OnDamageDealt += HandleDamage;
            _hooked = true;
        }
    }

    /// <summary>Appelé manuellement à la fin d'un combat pour libérer le hook (idempotent).</summary>
    public static void Unhook()
    {
        if (!_hooked) return;
        CombatLog.OnDamageDealt -= HandleDamage;
        _hooked = false;
    }

    static void HandleDamage(TacticalCharacter target, int amount)
    {
        if (target == null || amount <= 0) return;

        var ci = CombatInitializer.Instance;
        if (ci == null) return;

        // Identifier la cible : si target == player → c'est nous qui prenons des dégâts → ignorer.
        // Si target == opponent → on a infligé les dégâts → comptabiliser.
        var bridge = OracleCombatNetBridge.Instance;
        TacticalCharacter localChar = bridge != null ? bridge.GetLocalControlledCharacter() : ci.player;
        if (localChar == null) return;
        if (target == localChar) return; // dégâts subis, pas infligés

        int round = TurnManager.Instance != null ? TurnManager.Instance.RoundNumber : 0;
        if (round <= 0) round = 1;

        _localDamageByRound.TryGetValue(round, out int total);
        total += amount;
        _localDamageByRound[round] = total;

        if (total > BestRoundDamage)
        {
            BestRoundDamage = total;
            BestRound = round;
        }
    }
}
