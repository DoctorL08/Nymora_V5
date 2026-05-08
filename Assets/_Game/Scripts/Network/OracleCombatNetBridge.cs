using UnityEngine;
using Photon.Pun;
using Photon.Realtime;

/// <summary>
/// Pont gameplay ↔ Photon : validation MasterClient + exécution identique sur tous les clients.
/// Convention 1v1 : slot 0 = <see cref="CombatInitializer.player"/> (équipe A), slot 1 = <see cref="CombatInitializer.opponent"/> (équipe B) — identique sur toutes les instances.
/// Le <b>MasterClient</b> contrôle le slot 0, l’autre joueur le slot 1. Le perso sous contrôle local = <see cref="GetLocalControlledCharacter"/>.
/// À placer sur le <b>même</b> GameObject que <see cref="OracleNetworkHub"/> (un seul <see cref="PhotonView"/>).
/// </summary>
[RequireComponent(typeof(PhotonView))]
[DisallowMultipleComponent]
public class OracleCombatNetBridge : MonoBehaviourPunCallbacks
{
    public static OracleCombatNetBridge Instance { get; private set; }

    [Header("Conditions")]
    [Tooltip("Nombre minimum de joueurs dans la room pour router les commandes en réseau (2 = 1v1).")]
    public int minPlayersForNetworkCombat = 2;

    [Header("Déconnexion (Phase 1.3)")]
    [Tooltip("Délai avant forfait automatique quand l'adversaire est inactif (secondes).")]
    public float forfeitTimerSeconds = 60f;
    [Tooltip("Fréquence du check d'inactivité de l'adversaire (secondes).")]
    public float inactivityPollInterval = 1f;

    [Header("Debug")]
    public bool logRpc = true;

    PhotonView _pv;
    Player     _trackedInactive;   // adversaire en attente de reconnexion (null si tout va bien)
    float      _nextPollAt;

    // P0-5 / P0-8 — Team ID figée pour la durée du combat. La lecture dynamique de
    // PhotonNetwork.IsMasterClient ne peut PAS servir à déterminer "quelle équipe je joue" :
    // si le master se déconnecte en plein combat, Photon élit l'autre client comme nouveau
    // master, et la valeur bascule. Conséquence : avant fix, GetLocalTeamId() retournait
    // soudainement 1 au lieu de 2 chez l'ex-non-master → contrôle des persos inversé,
    // OnPlayerLeftRoom donnait la victoire au mauvais joueur, etc.
    //
    // 0 = pas encore figé. Figé une seule fois via FreezeLocalTeamForMatch() au début du
    // combat (appelé par CombatInitializer après IsArenaReady, donc les 2 joueurs sont en
    // room et le mapping master→slot 0 est encore valide).
    //
    // Le mapping ActorNumber ↔ slot (utilisé dans SenderMayControlSlot et RpcRequestForfeit)
    // est lui aussi figé via _slot0ActorNumber pour rester cohérent en cas de master switch.
    int _localTeamId          = 0;
    int _slot0ActorNumber     = 0;   // ActorNumber du joueur initialement master (slot 0)
    int _slot1ActorNumber     = 0;   // ActorNumber de l'autre joueur (slot 1)

    /// <summary>Vrai si Photon indique une partie multi locale (room + assez de joueurs).</summary>
    public bool ShouldSendCommandsOverNetwork =>
        PhotonNetwork.InRoom &&
        PhotonNetwork.CurrentRoom != null &&
        PhotonNetwork.CurrentRoom.PlayerCount >= minPlayersForNetworkCombat;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
        _pv = GetComponent<PhotonView>();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // =========================================================
    // Résolution slot ↔ personnage (même référence monde sur tous les clients)
    // =========================================================

    /// <summary>Toujours : 0 = équipe A (<c>CombatInitializer.player</c>), 1 = équipe B (<c>opponent</c>).</summary>
    public TacticalCharacter GetCharacterForCombatSlot(int combatSlot)
    {
        var ci = CombatInitializer.Instance;
        if (ci == null) return null;
        return combatSlot == 0 ? ci.player : ci.opponent;
    }

    /// <summary>Slot du personnage : équipe A = 0, équipe B = 1.</summary>
    public int GetCombatSlotForCharacter(TacticalCharacter ch)
    {
        var ci = CombatInitializer.Instance;
        if (ci == null || ch == null) return -1;
        if (ch == ci.player) return 0;
        if (ch == ci.opponent) return 1;
        return -1;
    }

    /// <summary>
    /// P0-5 / P0-8 — Fige une fois pour toute le mapping local team / slot ↔ ActorNumber pour
    /// la durée du combat. Appelée par <see cref="CombatInitializer"/> dès que les deux joueurs
    /// sont en room (post-IsArenaReady). Idempotent : un second appel est ignoré.
    /// Hors duel réseau : team locale = 1 par convention, ActorNumbers laissés à 0.
    /// </summary>
    public void FreezeLocalTeamForMatch()
    {
        if (_localTeamId != 0) return;

        if (!IsNetworkDuelNow())
        {
            _localTeamId = 1;
            return;
        }

        bool isMaster = PhotonNetwork.IsMasterClient;
        _localTeamId  = isMaster ? 1 : 2;

        // Capturer ActorNumber master/non-master une fois — sert à SenderMayControlSlot et
        // RpcRequestForfeit après un éventuel master switch (plus de lecture sender.IsMasterClient).
        foreach (var p in PhotonNetwork.PlayerList)
        {
            if (p == null) continue;
            if (p.IsMasterClient) _slot0ActorNumber = p.ActorNumber;
            else                  _slot1ActorNumber = p.ActorNumber;
        }

        if (logRpc)
            Debug.Log($"[OracleCombatNet] Team figée : localTeam={_localTeamId} actor={PhotonNetwork.LocalPlayer?.ActorNumber} " +
                      $"slot0Actor={_slot0ActorNumber} slot1Actor={_slot1ActorNumber} isMasterAtFreeze={isMaster}.");
    }

    /// <summary>Variante interne de la condition réseau, utilisable même si <see cref="ShouldSendCommandsOverNetwork"/> bascule plus tard.</summary>
    bool IsNetworkDuelNow() =>
        PhotonNetwork.InRoom &&
        PhotonNetwork.CurrentRoom != null &&
        PhotonNetwork.CurrentRoom.PlayerCount >= minPlayersForNetworkCombat;

    void EnsureLocalTeamIdFrozen()
    {
        if (_localTeamId != 0) return;
        // Lazy fallback : si un appelant arrive avant FreezeLocalTeamForMatch (p. ex. UI pré-combat),
        // on freeze à la volée. Une fois figé, plus aucune mutation possible.
        FreezeLocalTeamForMatch();
    }

    /// <summary>
    /// Équipe contrôlée par cette machine en 1v1 en ligne (1 = hôte initial, 2 = client initial).
    /// Stable pour toute la durée du combat — ne change PAS si le master se déconnecte (P0-5/P0-8).
    /// </summary>
    public int GetLocalTeamId()
    {
        if (!ShouldSendCommandsOverNetwork && _localTeamId == 0) return 1;
        EnsureLocalTeamIdFrozen();
        return _localTeamId == 0 ? 1 : _localTeamId;
    }

    /// <summary>
    /// Personnage que THIS client déplace / utilise en combat (équipe 1 = <c>CombatInitializer.player</c>,
    /// équipe 2 = <c>opponent</c>). Stable post-master-switch grâce à <see cref="GetLocalTeamId"/> figé.
    /// Hors ligne 2 joueurs : <c>CombatInitializer.player</c> comme avant.
    /// </summary>
    public TacticalCharacter GetLocalControlledCharacter()
    {
        var ci = CombatInitializer.Instance;
        if (ci == null) return null;
        if (!ShouldSendCommandsOverNetwork && _localTeamId == 0)
            return ci.player;
        return GetLocalTeamId() == 1 ? ci.player : ci.opponent;
    }

    /// <summary>
    /// Vrai si <paramref name="sender"/> a le droit de muter le slot demandé. Utilise les
    /// ActorNumbers figés au début du combat — un éventuel master switch ne change donc pas
    /// l'attribution slot 0 / slot 1 (P0-5).
    /// </summary>
    bool SenderMayControlSlot(int combatSlot, Player sender)
    {
        if (sender == null) return false;
        if (_slot0ActorNumber == 0 || _slot1ActorNumber == 0)
        {
            // Pas encore figé (placement ultra précoce). Fallback historique sur IsMasterClient
            // dynamique : c'est encore correct tant qu'aucun master switch n'a eu lieu.
            if (combatSlot == 0) return sender.IsMasterClient;
            if (combatSlot == 1) return !sender.IsMasterClient;
            return false;
        }
        if (combatSlot == 0) return sender.ActorNumber == _slot0ActorNumber;
        if (combatSlot == 1) return sender.ActorNumber == _slot1ActorNumber;
        return false;
    }

    // =========================================================
    // API appelée par l’input / HUD (retourne true si le réseau a pris en charge l’action)
    // =========================================================

    public bool TrySubmitMove(TacticalCharacter character, Cell targetCell)
    {
        if (!ShouldSendCommandsOverNetwork || targetCell == null) return false;
        var local = GetLocalControlledCharacter();
        if (local == null || character != local) return false;

        int slot = GetCombatSlotForCharacter(character);
        if (slot < 0) return false;
        int tx   = targetCell.GridX;
        int ty   = targetCell.GridY;

        if (PhotonNetwork.IsMasterClient)
            _pv.RPC(nameof(RpcApplyMove), RpcTarget.All, slot, tx, ty);
        else
            _pv.RPC(nameof(RpcMasterValidateMove), RpcTarget.MasterClient, slot, tx, ty);
        return true;
    }

    public bool TrySubmitCast(TacticalCharacter character, Cell targetCell, SpellData spell)
    {
        if (!ShouldSendCommandsOverNetwork || targetCell == null || spell == null) return false;
        var local = GetLocalControlledCharacter();
        if (local == null || character != local) return false;

        int slot = GetCombatSlotForCharacter(character);
        if (slot < 0) return false;
        int tx   = targetCell.GridX;
        int ty   = targetCell.GridY;
        string spellName = spell.spellName;

        if (PhotonNetwork.IsMasterClient)
            _pv.RPC(nameof(RpcApplyCastSpell), RpcTarget.All, slot, spellName, tx, ty);
        else
            _pv.RPC(nameof(RpcMasterValidateCastSpell), RpcTarget.MasterClient, slot, spellName, tx, ty);
        return true;
    }

    /// <summary>Appelé depuis le HUD « Fin de tour » quand c’est le tour du personnage local.</summary>
    public bool TrySubmitEndTurn(TacticalCharacter actingCharacter)
    {
        if (!ShouldSendCommandsOverNetwork) return false;
        var local = GetLocalControlledCharacter();
        if (local == null || actingCharacter != local) return false;

        int slot = GetCombatSlotForCharacter(actingCharacter);
        if (slot < 0) return false;

        if (PhotonNetwork.IsMasterClient)
            _pv.RPC(nameof(RpcApplyEndTurn), RpcTarget.All, slot);
        else
            _pv.RPC(nameof(RpcMasterValidateEndTurn), RpcTarget.MasterClient, slot);
        return true;
    }

    // =========================================================
    // RPC — validation (MasterClient uniquement)
    // =========================================================

    [PunRPC]
    void RpcMasterValidateMove(int combatSlot, int targetGridX, int targetGridY, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient) return;
        if (!SenderMayControlSlot(combatSlot, info.Sender))
        {
            if (logRpc) Debug.LogWarning($"[OracleCombatNet] Move rejetée : slot {combatSlot} pas autorisé pour actor {info.Sender.ActorNumber}");
            return;
        }

        var ch   = GetCharacterForCombatSlot(combatSlot);
        var cell = GridManager.Instance != null ? GridManager.Instance.GetCell(targetGridX, targetGridY) : null;
        if (ch == null || cell == null || !ch.CanMoveTo(cell))
        {
            if (logRpc) Debug.LogWarning("[OracleCombatNet] Move refusée côté master (état ou path invalide).");
            return;
        }

        _pv.RPC(nameof(RpcApplyMove), RpcTarget.All, combatSlot, targetGridX, targetGridY);
    }

    [PunRPC]
    void RpcMasterValidateCastSpell(int combatSlot, string spellName, int targetGridX, int targetGridY, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient) return;
        if (!SenderMayControlSlot(combatSlot, info.Sender)) return;

        var ch   = GetCharacterForCombatSlot(combatSlot);
        var cell = GridManager.Instance != null ? GridManager.Instance.GetCell(targetGridX, targetGridY) : null;
        var spell = FindSpellInDeck(ch, spellName);

        if (ch == null || cell == null || spell == null)
        {
            if (logRpc) Debug.LogWarning("[OracleCombatNet] Cast refusé côté master (données).");
            return;
        }

        var sc = ch.GetComponent<SpellCaster>();
        if (sc == null || !sc.WouldAcceptCast(spell, cell))
        {
            if (logRpc) Debug.LogWarning("[OracleCombatNet] Cast refusé côté master (WouldAcceptCast).");
            return;
        }

        _pv.RPC(nameof(RpcApplyCastSpell), RpcTarget.All, combatSlot, spellName, targetGridX, targetGridY);
    }

    [PunRPC]
    void RpcMasterValidateEndTurn(int combatSlot, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient) return;
        if (!SenderMayControlSlot(combatSlot, info.Sender)) return;

        var ch = GetCharacterForCombatSlot(combatSlot);
        if (TurnManager.Instance == null || ch == null || TurnManager.Instance.CurrentCharacter != ch)
        {
            if (logRpc) Debug.LogWarning("[OracleCombatNet] EndTurn refusé (pas le bon tour).");
            return;
        }

        _pv.RPC(nameof(RpcApplyEndTurn), RpcTarget.All, combatSlot);
    }

    // =========================================================
    // RPC — application (tous les clients)
    // =========================================================

    [PunRPC]
    void RpcApplyMove(int combatSlot, int targetGridX, int targetGridY)
    {
        var ch   = GetCharacterForCombatSlot(combatSlot);
        var cell = GridManager.Instance != null ? GridManager.Instance.GetCell(targetGridX, targetGridY) : null;
        if (ch == null || cell == null)
        {
            if (logRpc) Debug.LogWarning("[OracleCombatNet] RpcApplyMove : personnage ou cellule null.");
            return;
        }
        if (logRpc) Debug.Log($"[OracleCombatNet] ApplyMove slot={combatSlot} → ({targetGridX},{targetGridY})");
        ch.MoveToCell(cell);
    }

    [PunRPC]
    void RpcApplyCastSpell(int combatSlot, string spellName, int targetGridX, int targetGridY)
    {
        var ch   = GetCharacterForCombatSlot(combatSlot);
        var cell = GridManager.Instance != null ? GridManager.Instance.GetCell(targetGridX, targetGridY) : null;
        var spell = FindSpellInDeck(ch, spellName);
        if (ch == null || cell == null || spell == null)
        {
            if (logRpc) Debug.LogWarning("[OracleCombatNet] RpcApplyCastSpell : données invalides.");
            return;
        }

        var sc = ch.GetComponent<SpellCaster>();
        if (sc == null) return;

        sc.CancelSpell();
        if (!sc.SelectSpell(spell))
        {
            if (logRpc) Debug.LogWarning("[OracleCombatNet] Apply cast : SelectSpell a échoué (état divergent ?).");
            return;
        }
        if (logRpc) Debug.Log($"[OracleCombatNet] ApplyCast slot={combatSlot} spell={spellName} @({targetGridX},{targetGridY})");
        sc.TryCast(cell);
    }

    [PunRPC]
    void RpcApplyEndTurn(int combatSlot)
    {
        var ch = GetCharacterForCombatSlot(combatSlot);
        if (TurnManager.Instance == null || ch == null) return;
        if (TurnManager.Instance.CurrentCharacter != ch)
        {
            if (logRpc) Debug.LogWarning("[OracleCombatNet] ApplyEndTurn ignoré (tour déjà avancé ?).");
            return;
        }
        if (logRpc) Debug.Log($"[OracleCombatNet] ApplyEndTurn slot={combatSlot}");
        TurnManager.Instance.EndTurn();

        // P0-2 / P0-3 — Filet de sécurité : le master broadcast un checksum (jauges passifs + statuts actifs)
        // pour que chaque client détecte une divergence. Pas de re-sync auto (logging only) :
        // on veut surfacer le bug sans masquer la cause racine.
        if (PhotonNetwork.IsMasterClient)
            BroadcastCombatStateChecksum();
    }

    void BroadcastCombatStateChecksum()
    {
        int gauge0  = ComputeGaugeChecksumFor(0);
        int gauge1  = ComputeGaugeChecksumFor(1);
        int status0 = ComputeStatusChecksumFor(0);
        int status1 = ComputeStatusChecksumFor(1);
        _pv.RPC(nameof(RpcVerifyCombatState), RpcTarget.Others, gauge0, gauge1, status0, status1);
    }

    int ComputeGaugeChecksumFor(int slot)
    {
        var ch = GetCharacterForCombatSlot(slot);
        if (ch == null) return 0;
        var pm = ch.GetComponent<PassiveManager>();
        return pm != null ? pm.GetGaugeChecksum() : 0;
    }

    int ComputeStatusChecksumFor(int slot)
    {
        var ch = GetCharacterForCombatSlot(slot);
        return ch != null ? ch.GetStatusChecksum() : 0;
    }

    [PunRPC]
    void RpcVerifyCombatState(int gauge0Master, int gauge1Master, int status0Master, int status1Master, PhotonMessageInfo info)
    {
        if (info.Sender != null && !info.Sender.IsMasterClient) return; // n'accepter que du master

        int gauge0Local  = ComputeGaugeChecksumFor(0);
        int gauge1Local  = ComputeGaugeChecksumFor(1);
        int status0Local = ComputeStatusChecksumFor(0);
        int status1Local = ComputeStatusChecksumFor(1);

        if (gauge0Local != gauge0Master)
            Debug.LogError($"[PassiveManager] DESYNC jauge passif - slot=0 local={gauge0Local} master={gauge0Master}");
        if (gauge1Local != gauge1Master)
            Debug.LogError($"[PassiveManager] DESYNC jauge passif - slot=1 local={gauge1Local} master={gauge1Master}");
        if (status0Local != status0Master)
            Debug.LogError($"[StatusEffect] DESYNC statuts - slot=0 local={status0Local} master={status0Master}");
        if (status1Local != status1Master)
            Debug.LogError($"[StatusEffect] DESYNC statuts - slot=1 local={status1Local} master={status1Master}");
    }

    // =========================================================
    // Phase 1.3 — Gestion déconnexion / forfait / migration master
    // =========================================================

    void Update()
    {
        if (Time.time < _nextPollAt) return;
        _nextPollAt = Time.time + inactivityPollInterval;
        PollInactivityIfCombatActive();
    }

    /// <summary>
    /// Détecte si l'adversaire devient inactif (déconnexion réseau côté Photon, PlayerTtl actif)
    /// pendant un combat actif → affiche le compteur de forfait. Si l'adversaire revient
    /// (IsInactive repasse à false), le compteur est annulé.
    /// </summary>
    void PollInactivityIfCombatActive()
    {
        if (!ShouldSendCommandsOverNetwork) return;
        if (TurnManager.Instance == null || !TurnManager.Instance.IsCombatActive) return;

        Player nowInactive = null;
        foreach (var p in PhotonNetwork.PlayerListOthers)
        {
            if (p != null && p.IsInactive) { nowInactive = p; break; }
        }

        if (nowInactive != null && _trackedInactive == null)
        {
            _trackedInactive = nowInactive;
            string nick = string.IsNullOrEmpty(nowInactive.NickName) ? "Adversaire" : nowInactive.NickName;
            if (logRpc) Debug.Log($"[OracleCombatNet] {nick} (#{nowInactive.ActorNumber}) inactif — démarrage timer forfait {forfeitTimerSeconds}s.");
            DisconnectionTimerUI.Show(nick, forfeitTimerSeconds, OnDisconnectionTimeout);
        }
        else if (_trackedInactive != null && !_trackedInactive.IsInactive)
        {
            // Reconnexion détectée
            if (logRpc) Debug.Log($"[OracleCombatNet] {_trackedInactive.NickName} reconnecté — annulation timer forfait.");
            _trackedInactive = null;
            DisconnectionTimerUI.Hide();
        }
    }

    /// <summary>Callback du <see cref="DisconnectionTimerUI"/> quand le compteur atteint zéro.</summary>
    void OnDisconnectionTimeout()
    {
        if (CombatInitializer.Instance == null || TurnManager.Instance == null) return;
        if (!TurnManager.Instance.IsCombatActive) return;

        int winnerTeamId = GetLocalTeamId();
        if (logRpc) Debug.Log($"[OracleCombatNet] Timer forfait expiré — victoire équipe {winnerTeamId}.");
        _trackedInactive = null;
        // Forfait local-only : l'adversaire est définitivement absent (l'TTL Photon
        // expirera côté serveur de toute façon, déclenchant OnPlayerLeftRoom).
        CombatInitializer.Instance.OnNetworkForfeit(winnerTeamId);
    }

    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        base.OnPlayerLeftRoom(otherPlayer);
        if (otherPlayer == null) return;
        if (logRpc) Debug.Log($"[OracleCombatNet] OnPlayerLeftRoom : {otherPlayer.NickName} (#{otherPlayer.ActorNumber}) — Leave volontaire ou TTL expiré.");

        // Si on est en plein combat → forfait local-only (l'adversaire est définitivement parti).
        // Couvre deux cas :
        //   (a) Leave volontaire pendant le combat → forfait immédiat (pas de timer)
        //   (b) TTL Photon (60s) expiré pendant le timer UI → fin de combat
        if (TurnManager.Instance == null || !TurnManager.Instance.IsCombatActive) return;

        _trackedInactive = null;
        DisconnectionTimerUI.Hide();
        if (CombatInitializer.Instance != null)
            CombatInitializer.Instance.OnNetworkForfeit(GetLocalTeamId());
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        base.OnMasterClientSwitched(newMasterClient);
        if (newMasterClient == null) return;
        if (logRpc)
            Debug.Log($"[OracleCombatNet] OnMasterClientSwitched : nouveau master = {newMasterClient.NickName} (#{newMasterClient.ActorNumber}). " +
                      $"Team locale figée préservée = {_localTeamId} (slot0Actor={_slot0ActorNumber} slot1Actor={_slot1ActorNumber}).");
        // P0-5 / P0-8 — La team ID locale est figée au début du combat (FreezeLocalTeamForMatch)
        // et NE doit PAS être recalculée ici, sinon l'ex-non-master se croirait soudain équipe 1.
        //
        // Aucun rôle master-only n'est stocké côté combat (cf. audit Phase 1.3) :
        //   • les validations RpcMasterValidate* lisent IsMasterClient en temps réel,
        //   • le timer du tour de TurnManager tourne côté chaque client local,
        //   • OnDeath et CheckVictoryCondition sont locaux + idempotents.
        // Le nouveau master prend automatiquement le relais sur les RPC master-only.
    }

    /// <summary>
    /// Réservé Phase 4.2 (abandon volontaire) : un client demande au master de broadcaster
    /// un forfait synchrone à toute la room. La 1.3 utilise un forfait local-only car
    /// l'adversaire concerné est par définition déconnecté.
    /// </summary>
    public void TriggerForfeit(int winnerTeamId)
    {
        if (!ShouldSendCommandsOverNetwork) return;
        if (PhotonNetwork.IsMasterClient)
            _pv.RPC(nameof(RpcForceForfeit), RpcTarget.All, winnerTeamId);
        else
            _pv.RPC(nameof(RpcRequestForfeit), RpcTarget.MasterClient, winnerTeamId);
    }

    [PunRPC]
    void RpcRequestForfeit(int winnerTeamId, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient) return;
        if (info.Sender == null) return;
        // P0-5 — déterminer le slot du forfaitaire via les ActorNumbers figés en début de combat,
        // pas via IsMasterClient (qui peut avoir basculé entre-temps). Le seul forfait recevable
        // d'un autre joueur est SON propre abandon → vainqueur = équipe adverse.
        int loserSlot;
        if (_slot0ActorNumber != 0 && info.Sender.ActorNumber == _slot0ActorNumber)      loserSlot = 0;
        else if (_slot1ActorNumber != 0 && info.Sender.ActorNumber == _slot1ActorNumber) loserSlot = 1;
        else                                                                              loserSlot = info.Sender.IsMasterClient ? 0 : 1; // fallback pré-freeze
        int actualWinnerTeam = loserSlot == 0 ? 2 : 1;
        if (winnerTeamId != actualWinnerTeam)
        {
            if (logRpc) Debug.LogWarning($"[OracleCombatNet] RpcRequestForfeit : winnerTeam reçu={winnerTeamId} vs attendu={actualWinnerTeam} — corrigé.");
            winnerTeamId = actualWinnerTeam;
        }
        _pv.RPC(nameof(RpcForceForfeit), RpcTarget.All, winnerTeamId);
    }

    [PunRPC]
    void RpcForceForfeit(int winnerTeamId, PhotonMessageInfo info)
    {
        if (info.Sender != null && !info.Sender.IsMasterClient)
        {
            if (logRpc) Debug.LogWarning("[OracleCombatNet] RpcForceForfeit ignoré : sender non master.");
            return;
        }
        if (logRpc) Debug.Log($"[OracleCombatNet] RpcForceForfeit reçu : winnerTeamId={winnerTeamId}.");
        if (CombatInitializer.Instance != null)
            CombatInitializer.Instance.OnNetworkForfeit(winnerTeamId);
    }

    // =========================================================
    // Chat joueur
    // =========================================================

    /// <summary>Envoie un message de chat ; diffuse via RPC en ligne, sinon applique localement.</summary>
    public void TrySubmitChat(string senderName, string message)
    {
        if (string.IsNullOrEmpty(message)) return;

        if (!ShouldSendCommandsOverNetwork)
        {
            CombatLog.AppendChat(senderName, message);
            return;
        }

        _pv.RPC(nameof(RpcApplyChat), RpcTarget.All, senderName, message);
    }

    [PunRPC]
    void RpcApplyChat(string senderName, string message)
    {
        CombatLog.AppendChat(senderName, message);
    }

    static SpellData FindSpellInDeck(TacticalCharacter ch, string spellName)
    {
        if (ch == null || string.IsNullOrEmpty(spellName)) return null;
        foreach (var s in ch.ActiveSpells)
        {
            if (s != null && s.spellName == spellName) return s;
        }
        return null;
    }

    // =========================================================
    // Placement 1v1 (cases déploiement équipe A / B)
    // =========================================================

    /// <summary>Soumet un placement ; répliqué sur toutes les instances après validation MasterClient.</summary>
    public void SubmitPlacement(int combatSlot, int gridX, int gridY)
    {
        if (!ShouldSendCommandsOverNetwork) return;
        if (PhotonNetwork.IsMasterClient)
            ValidatePlacementAndBroadcast(combatSlot, gridX, gridY, PhotonNetwork.LocalPlayer);
        else
            _pv.RPC(nameof(RpcMasterValidatePlacement), RpcTarget.MasterClient, combatSlot, gridX, gridY);
    }

    [PunRPC]
    void RpcMasterValidatePlacement(int combatSlot, int gridX, int gridY, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient) return;
        if (!SenderMayControlSlot(combatSlot, info.Sender)) return;
        ValidatePlacementAndBroadcast(combatSlot, gridX, gridY, info.Sender);
    }

    void ValidatePlacementAndBroadcast(int combatSlot, int gridX, int gridY, Player _)
    {
        var ci = CombatInitializer.Instance;
        var ag = ci != null ? ci.arenaGenerator : null;
        if (ci == null || ag == null || GridManager.Instance == null)
        {
            if (logRpc) Debug.LogWarning("[OracleCombatNet] Placement : scène pas prête.");
            return;
        }
        if (ci.CurrentPhase != CombatInitializer.CombatPhase.Placement)
        {
            if (logRpc) Debug.LogWarning("[OracleCombatNet] Placement ignoré (phase != Placement).");
            return;
        }

        var cell = GridManager.Instance.GetCell(gridX, gridY);
        if (cell == null || cell.IsOccupied)
        {
            if (logRpc) Debug.LogWarning("[OracleCombatNet] Placement refusé (cellule).");
            return;
        }

        int teamNum = combatSlot == 0 ? 1 : 2;
        var spawns = ag.GetSpawnCells(teamNum);
        if (spawns == null || !spawns.Contains(cell))
        {
            if (logRpc) Debug.LogWarning($"[OracleCombatNet] Placement refusé (hors spawn équipe {teamNum}).");
            return;
        }

        _pv.RPC(nameof(RpcApplyPlacement), RpcTarget.All, combatSlot, gridX, gridY);
    }

    [PunRPC]
    void RpcApplyPlacement(int combatSlot, int gridX, int gridY)
    {
        var cell = GridManager.Instance != null ? GridManager.Instance.GetCell(gridX, gridY) : null;
        if (CombatInitializer.Instance == null || cell == null)
        {
            if (logRpc) Debug.LogWarning("[OracleCombatNet] RpcApplyPlacement ignoré.");
            return;
        }
        if (logRpc) Debug.Log($"[OracleCombatNet] ApplyPlacement slot={combatSlot} @({gridX},{gridY})");
        CombatInitializer.Instance.OnNetworkPlacementApplied(combatSlot, cell);
    }
}
