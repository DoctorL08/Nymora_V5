using UnityEngine;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// IA adversaire générique — Phase 4.3.
///
/// Supporte 3 classes (Soulrender, Ghostra, Necram) × 3 niveaux de difficulté (Easy, Normal, Hard).
///
/// FACILE   : sort aléatoire parmi le deck, cible aléatoire. Pas de logique de heal.
/// NORMAL   : soin d'urgence sous le seuil HP → attaque optimisée → déplacement vers cible.
/// EXPERT   : idem + conscience du passif (palier), logique de classe spécifique
///            (Necram : Apply→Consume venin ; Soulrender : bias Brûlure ; Ghostra : bonus dorsal).
///
/// SETUP :
///   1. Assigner la classe via SetClassId() (appelé par CombatInitializer).
///   2. Assigner le niveau via SetDifficulty() (appelé par CombatInitializer).
///   3. Créer les 9 AIDeckConfig.asset dans Assets/_Game/Resources/AIDecks/
///      (voir commentaire dans AIDeckConfig.cs pour le nommage et les recommandations).
/// </summary>
[RequireComponent(typeof(TacticalCharacter))]
public class OpponentAI : MonoBehaviour
{
    // =========================================================
    // PARAMÈTRES INSPECTOR (legacy — conservés pour compatibilité)
    // =========================================================
    [Header("Délais IA (legacy — remplacés par le profil de difficulté)")]
    [Tooltip("Pause avant d'agir (simule une réflexion). Ignoré si un profil de difficulté est actif.")]
    public float thinkDelay   = 0.6f;
    [Tooltip("Délai entre le déplacement et le lancer de sort. Ignoré si un profil de difficulté est actif.")]
    public float actionDelay  = 0.4f;
    [Tooltip("Délai avant d'appeler Fin de tour.")]
    public float endTurnDelay = 0.5f;
    [Tooltip("Seuil de PV (%) en dessous duquel l'IA se soigne en priorité. Ignoré si un profil de difficulté est actif.")]
    [Range(0f, 1f)]
    public float healThreshold = 0.40f;

    // =========================================================
    // DIFFICULTÉ — Phase 4.3
    // =========================================================
    [Header("IA — Difficulté (Phase 4.3)")]
    [Tooltip("Niveau de difficulté de l'IA. Modifie les délais, les seuils et la stratégie.")]
    [SerializeField] private AIDifficulty difficulty = AIDifficulty.Normal;

    [Tooltip("Classe de l'IA. Utilisée pour charger le deck adapté et activer la logique de classe.")]
    [SerializeField] private NymoraClassId classId = NymoraClassId.Soulrender;

    private AIDifficultyProfile _profile;
    private List<SpellData>     _availableDeck;

    // ── Setters publics pour CombatInitializer ────────────────
    public void SetDifficulty(AIDifficulty d) { difficulty = d; }
    public void SetClassId(NymoraClassId id)   { classId   = id; }

    // =========================================================
    // RÉFÉRENCES INTERNES
    // =========================================================
    private TacticalCharacter _self;
    private SpellCaster       _caster;
    private PassiveManager    _passiveManager;
    private bool              _myTurn;

    // =========================================================
    // LIFECYCLE
    // =========================================================
    void Awake()
    {
        _self           = GetComponent<TacticalCharacter>();
        _caster         = GetComponent<SpellCaster>();
        _passiveManager = GetComponent<PassiveManager>();
    }

    void Start()
    {
        if (IsNetworkDuel()) return;

        // Initialiser le profil et le deck
        _profile       = AIDifficultyProfiles.Get(difficulty);
        _availableDeck = LoadDeckForClass(classId, difficulty);

        if (TurnManager.Instance != null)
        {
            TurnManager.Instance.OnTurnStart += OnTurnStart;
            TurnManager.Instance.OnCombatEnd += OnCombatEnd;
        }
    }

    void OnDestroy()
    {
        if (TurnManager.Instance != null)
        {
            TurnManager.Instance.OnTurnStart -= OnTurnStart;
            TurnManager.Instance.OnCombatEnd -= OnCombatEnd;
        }
    }

    // =========================================================
    // CHARGEMENT DU DECK
    // =========================================================

    /// <summary>
    /// Charge le deck depuis un AIDeckConfig.asset en Resources, ou fallback sur tous les sorts owned.
    /// </summary>
    private List<SpellData> LoadDeckForClass(NymoraClassId cid, AIDifficulty diff)
    {
        string path   = $"AIDecks/AIDeck_{cid}_{diff}";
        var    config = Resources.Load<AIDeckConfig>(path);
        if (config != null && config.spells != null && config.spells.Count > 0)
        {
            Debug.Log($"[OpponentAI] Deck chargé : {path} ({config.spells.Count} sorts).");
            return new List<SpellData>(config.spells);
        }

        Debug.LogWarning($"[OpponentAI] Deck non trouvé pour {cid}/{diff} (path Resources/{path}). Fallback : sorts owned.");
        return GetAllOwnedSpells();
    }

    /// <summary>Retourne tous les sorts du deck actif du personnage IA.</summary>
    private List<SpellData> GetAllOwnedSpells()
    {
        if (_self.ActiveSpells == null) return new List<SpellData>();
        return new List<SpellData>(_self.ActiveSpells);
    }

    // =========================================================
    // CALLBACKS TURN MANAGER
    // =========================================================
    private void OnTurnStart(TacticalCharacter character)
    {
        if (character != _self) return;
        if (_myTurn) return;

        // Ré-initialiser le profil si SetDifficulty a été appelé après Start
        if (_profile == null || _profile.difficulty != difficulty)
        {
            _profile       = AIDifficultyProfiles.Get(difficulty);
            _availableDeck = LoadDeckForClass(classId, difficulty);
        }

        _myTurn = true;
        StartCoroutine(PlayTurn());
    }

    private void OnCombatEnd(int winnerTeamId)
    {
        StopAllCoroutines();
        _myTurn = false;
    }

    // =========================================================
    // DÉROULEMENT DU TOUR
    // =========================================================
    private IEnumerator PlayTurn()
    {
        float think  = _profile != null ? _profile.thinkDelaySeconds  : thinkDelay;
        float action = _profile != null ? _profile.actionDelaySeconds : actionDelay;

        yield return new WaitForSeconds(think);

        TacticalCharacter target = FindPlayerCharacter();
        if (target == null) { EndMyTurn(); yield break; }

        // Déléguer selon la difficulté
        switch (_profile != null ? _profile.difficulty : difficulty)
        {
            case AIDifficulty.Easy:
                yield return StartCoroutine(PlayTurnEasy(target, action));
                break;
            case AIDifficulty.Hard:
                yield return StartCoroutine(PlayTurnHard(target, action));
                break;
            default:
                yield return StartCoroutine(PlayTurnNormal(target, action));
                break;
        }

        yield return new WaitForSeconds(endTurnDelay);
        EndMyTurn();
    }

    // ─────────────────────────────────────────────────────────
    // STRATÉGIE FACILE — sort random castable, cible aléatoire
    // ─────────────────────────────────────────────────────────
    private IEnumerator PlayTurnEasy(TacticalCharacter target, float actionDelaySec)
    {
        if (_self.CurrentPA <= 0) yield break;

        var deck    = GetActiveDeck();
        var castable = new List<SpellData>();
        foreach (var spell in deck)
        {
            if (spell == null) continue;
            if (!_self.CanCastSpell(spell)) continue;
            if (PickCastTarget(spell, target) != null) castable.Add(spell);
        }

        if (castable.Count == 0)
        {
            // Aucun sort castable : se déplacer vers la cible si PM disponibles
            if (!IsAdjacentTo(target) && _self.CurrentPM > 0)
                yield return StartCoroutine(MoveToward(target));
            yield break;
        }

        // Choisir un sort au hasard
        var chosen   = castable[UnityEngine.Random.Range(0, castable.Count)];
        var castCell = PickCastTarget(chosen, target);
        if (castCell != null)
        {
            yield return StartCoroutine(CastSpellAt(chosen, castCell));
            yield return new WaitForSeconds(actionDelaySec);
        }
    }

    // ─────────────────────────────────────────────────────────
    // STRATÉGIE NORMALE — heal d'urgence → attaque optimisée → déplacement
    // ─────────────────────────────────────────────────────────
    private IEnumerator PlayTurnNormal(TacticalCharacter target, float actionDelaySec)
    {
        float threshold = _profile != null ? _profile.healThreshold : healThreshold;

        // 1. SOIN D'URGENCE
        float hpRatio = (_self.stats != null && _self.stats.maxHP > 0)
            ? (float)_self.CurrentHP / _self.stats.maxHP
            : 1f;

        if (hpRatio < threshold && _self.CurrentPA > 0)
        {
            var healSpell = FindSurvivalSpell();
            if (healSpell != null)
            {
                yield return StartCoroutine(CastSelfSpell(healSpell));
                yield return new WaitForSeconds(actionDelaySec);
            }
        }

        // 2. DEBUFF À DISTANCE (Tactic)
        if (!IsAdjacentTo(target) && _self.CurrentPA > 0 && !target.HasAnyDebuff())
        {
            var tacticSpell = FindCastableByCategory(SpellDeckCategory.Tactic, target);
            if (tacticSpell != null)
            {
                yield return StartCoroutine(CastSpellAt(tacticSpell, PickCastTarget(tacticSpell, target)));
                yield return new WaitForSeconds(actionDelaySec);
            }
        }

        // 3. DÉPLACEMENT vers la cible
        if (!IsAdjacentTo(target) && _self.CurrentPM > 0)
            yield return StartCoroutine(MoveToward(target));

        yield return new WaitForSeconds(actionDelaySec);

        // 4. ATTAQUE
        if (_self.CurrentPA > 0)
        {
            SpellData attackSpell = null;

            if (IsAdjacentTo(target))
            {
                // Adjacent : attaque avec bonus de condition si possible, sinon meilleure attaque
                if (target.HasAnyDebuff())
                    attackSpell = FindBestAttackWithCondition(target);
                attackSpell = attackSpell ?? FindCastableByCategory(SpellDeckCategory.Attack, target);
            }
            else
            {
                // À distance : attaque à portée
                attackSpell = FindCastableByCategory(SpellDeckCategory.Attack, target)
                           ?? FindAnyCastableAttack(target);
            }

            if (attackSpell != null)
            {
                var castCell = PickCastTarget(attackSpell, target);
                if (castCell != null)
                {
                    yield return StartCoroutine(CastSpellAt(attackSpell, castCell));
                    yield return new WaitForSeconds(actionDelaySec);
                }
            }
        }
    }

    // ─────────────────────────────────────────────────────────
    // STRATÉGIE DIFFICILE — Normal + conscience du passif et logique de classe
    // ─────────────────────────────────────────────────────────
    private IEnumerator PlayTurnHard(TacticalCharacter target, float actionDelaySec)
    {
        float threshold = _profile != null ? _profile.healThreshold : healThreshold;

        // 1. SOIN D'URGENCE (priorité absolue comme Normal)
        float hpRatio = (_self.stats != null && _self.stats.maxHP > 0)
            ? (float)_self.CurrentHP / _self.stats.maxHP
            : 1f;

        if (hpRatio < threshold && _self.CurrentPA > 0)
        {
            var healSpell = FindSurvivalSpell();
            if (healSpell != null)
            {
                yield return StartCoroutine(CastSelfSpell(healSpell));
                yield return new WaitForSeconds(actionDelaySec);
            }
        }

        // 2. SORT SIGNATURE si Enragé (palier 2)
        int currentPalier = _passiveManager != null ? _passiveManager.NymoPalier : 0;
        if (currentPalier == 2 && _self.CurrentPA > 0)
        {
            var signature = FindSignatureSpell(target);
            if (signature != null)
            {
                var sigCell = PickCastTarget(signature, target);
                if (sigCell != null)
                {
                    yield return StartCoroutine(CastSpellAt(signature, sigCell));
                    yield return new WaitForSeconds(actionDelaySec);
                }
            }
        }

        // 3. LOGIQUE DE CLASSE SPÉCIFIQUE
        SpellData classSpell = null;
        switch (classId)
        {
            case NymoraClassId.Necram:
                classSpell = ChooseNecramSpell(target);
                break;
            case NymoraClassId.Soulrender:
                classSpell = ChooseSoulrenderSpell(target);
                break;
            case NymoraClassId.Ghostra:
                classSpell = ChooseGhostraSpell(target);
                break;
        }

        if (classSpell != null && _self.CurrentPA > 0)
        {
            var classCell = PickCastTarget(classSpell, target);
            if (classCell != null)
            {
                // Repositionnement si nécessaire pour le bonus dorsal (Ghostra)
                if (classId == NymoraClassId.Ghostra && _profile.optimizesPositioning && _self.CurrentPM > 0)
                    yield return StartCoroutine(MoveToward(target));

                yield return new WaitForSeconds(actionDelaySec);
                yield return StartCoroutine(CastSpellAt(classSpell, PickCastTarget(classSpell, target) ?? classCell));
                yield return new WaitForSeconds(actionDelaySec);
            }
        }

        // 4. DÉPLACEMENT si pas déjà adjacent
        if (!IsAdjacentTo(target) && _self.CurrentPM > 0)
            yield return StartCoroutine(MoveToward(target));

        yield return new WaitForSeconds(actionDelaySec);

        // 5. ATTAQUE STANDARD en fallback
        if (_self.CurrentPA > 0)
        {
            var attackSpell = FindCastableByCategory(SpellDeckCategory.Attack, target)
                           ?? FindAnyCastableAttack(target);
            if (attackSpell != null)
            {
                var castCell = PickCastTarget(attackSpell, target);
                if (castCell != null)
                {
                    yield return StartCoroutine(CastSpellAt(attackSpell, castCell));
                    yield return new WaitForSeconds(actionDelaySec);
                }
            }
        }
    }

    // =========================================================
    // LOGIQUE DE CLASSE — HARD
    // =========================================================

    /// <summary>
    /// Necram Hard : si pas de venin sur cible → ApplyVenin.
    /// Si venin présent → ConsumeVenin pour déclencher Toxine.
    /// </summary>
    private SpellData ChooseNecramSpell(TacticalCharacter target)
    {
        bool targetHasVenin = target.HasStatusEffect(StatusEffectType.Venin);

        if (!targetHasVenin)
        {
            // Trouver un sort ApplyVenin castable
            foreach (var spell in GetActiveDeck())
            {
                if (spell == null || !_self.CanCastSpell(spell)) continue;
                if (HasEffect(spell, SpellEffectType.ApplyVenin) && PickCastTarget(spell, target) != null)
                    return spell;
            }
        }
        else
        {
            // Trouver un sort ConsumeVenin castable
            foreach (var spell in GetActiveDeck())
            {
                if (spell == null || !_self.CanCastSpell(spell)) continue;
                if (HasEffect(spell, SpellEffectType.ConsumeVenin) && PickCastTarget(spell, target) != null)
                    return spell;
            }
        }

        return null;
    }

    /// <summary>Soulrender Hard : préférer les sorts qui empilent la Brûlure (Brulure effect).</summary>
    private SpellData ChooseSoulrenderSpell(TacticalCharacter target)
    {
        // Priorité : sort qui applique Brûlure
        foreach (var spell in GetActiveDeck())
        {
            if (spell == null || !_self.CanCastSpell(spell)) continue;
            if (HasEffect(spell, SpellEffectType.Brulure) && PickCastTarget(spell, target) != null)
                return spell;
        }

        // Sinon : sort Attack qui exploite un debuff existant sur la cible
        if (target.HasAnyDebuff())
            return FindBestAttackWithCondition(target);

        return null;
    }

    /// <summary>Ghostra Hard : préférer les sorts à bonus dorsal si possible.</summary>
    private SpellData ChooseGhostraSpell(TacticalCharacter target)
    {
        // Priorité : sort avec condition FromBehind (bonus dorsal)
        foreach (var spell in GetActiveDeck())
        {
            if (spell == null || !_self.CanCastSpell(spell)) continue;
            if (HasCondition(spell, SpellCondition.FromBehind) && PickCastTarget(spell, target) != null)
                return spell;
        }

        // Sinon : sort Teleport pour se repositionner derrière la cible
        foreach (var spell in GetActiveDeck())
        {
            if (spell == null || !_self.CanCastSpell(spell)) continue;
            if (HasEffect(spell, SpellEffectType.Teleport) && PickCastTarget(spell, target) != null)
                return spell;
        }

        return null;
    }

    /// <summary>
    /// Retourne le dernier sort Tactic du deck actif (par convention : sort signature de la classe).
    /// </summary>
    private SpellData FindSignatureSpell(TacticalCharacter target)
    {
        var deck = GetActiveDeck();
        for (int i = deck.Count - 1; i >= 0; i--)
        {
            var spell = deck[i];
            if (spell == null) continue;
            if (spell.deckCategory == SpellDeckCategory.Tactic && _self.CanCastSpell(spell))
            {
                if (PickCastTarget(spell, target) != null) return spell;
            }
        }
        return null;
    }

    // =========================================================
    // HELPERS — DECK ACTIF
    // =========================================================

    /// <summary>
    /// Retourne le deck actif : _availableDeck si peuplé, sinon les sorts owned du personnage.
    /// </summary>
    private List<SpellData> GetActiveDeck()
    {
        if (_availableDeck != null && _availableDeck.Count > 0) return _availableDeck;
        return GetAllOwnedSpells();
    }

    // =========================================================
    // HELPERS — SORT
    // =========================================================

    /// <summary>Premier sort de survie (Self/Boost) castable dans le deck.</summary>
    private SpellData FindSurvivalSpell()
    {
        foreach (var spell in GetActiveDeck())
        {
            if (spell == null) continue;
            if (spell.deckCategory != SpellDeckCategory.Survival) continue;
            if (!_self.CanCastSpell(spell)) continue;
            if (spell.zoneType == ZoneType.Self || spell.zoneType == ZoneType.Boost)
                return spell;
        }
        return null;
    }

    /// <summary>Premier sort d'une catégorie donnée castable sur la cible.</summary>
    private SpellData FindCastableByCategory(SpellDeckCategory cat, TacticalCharacter target)
    {
        foreach (var spell in GetActiveDeck())
        {
            if (spell == null || spell.deckCategory != cat) continue;
            if (!_self.CanCastSpell(spell)) continue;
            if (PickCastTarget(spell, target) != null) return spell;
        }
        return null;
    }

    /// <summary>Meilleur sort Attack dont un effet a une condition (ex. bonus debuff). Fallback sur FindCastableByCategory.</summary>
    private SpellData FindBestAttackWithCondition(TacticalCharacter target)
    {
        foreach (var spell in GetActiveDeck())
        {
            if (spell == null || spell.deckCategory != SpellDeckCategory.Attack) continue;
            if (!_self.CanCastSpell(spell)) continue;
            if (PickCastTarget(spell, target) == null) continue;
            // Préférer un sort avec condition conditionnelle (plus d'impact si debuffé)
            foreach (var fx in spell.effects)
                if (fx.condition != SpellCondition.Always) return spell;
        }
        return FindCastableByCategory(SpellDeckCategory.Attack, target);
    }

    /// <summary>Premier sort Attaque castable sur la cible (fallback générique).</summary>
    private SpellData FindAnyCastableAttack(TacticalCharacter target)
    {
        foreach (var spell in GetActiveDeck())
        {
            if (spell == null || spell.deckCategory == SpellDeckCategory.Survival) continue;
            if (!_self.CanCastSpell(spell)) continue;
            if (PickCastTarget(spell, target) != null) return spell;
        }
        return null;
    }

    // ─── Helpers d'inspection d'effets ───────────────────────

    private static bool HasEffect(SpellData spell, SpellEffectType effectType)
    {
        if (spell?.effects == null) return false;
        foreach (var fx in spell.effects)
            if (fx.type == effectType) return true;
        return false;
    }

    private static bool HasCondition(SpellData spell, SpellCondition cond)
    {
        if (spell?.effects == null) return false;
        foreach (var fx in spell.effects)
            if (fx.condition == cond) return true;
        return false;
    }

    // =========================================================
    // HELPERS — CAST
    // =========================================================

    /// <summary>Sélectionne et lance un sort Self (ou Boost) sans attente de cible externe.</summary>
    private IEnumerator CastSelfSpell(SpellData spell)
    {
        if (!_caster.SelectSpell(spell)) yield break;
        bool cast = _caster.TryCast(_self.CurrentCell);
        if (!cast) { _caster.CancelSpell(); yield break; }

        float timeout = 3f;
        while (_self.State == CharacterState.Casting && timeout > 0f)
        {
            timeout -= Time.deltaTime;
            yield return null;
        }
    }

    /// <summary>Sélectionne et lance un sort sur une case donnée.</summary>
    private IEnumerator CastSpellAt(SpellData spell, Cell targetCell)
    {
        if (targetCell == null || !_caster.SelectSpell(spell)) yield break;
        bool cast = _caster.TryCast(targetCell);
        if (!cast) { _caster.CancelSpell(); yield break; }

        float timeout = 3f;
        while (_self.State == CharacterState.Casting && timeout > 0f)
        {
            timeout -= Time.deltaTime;
            yield return null;
        }
    }

    // =========================================================
    // HELPERS — CIBLE DE SORT
    // =========================================================
    private Cell PickCastTarget(SpellData spell, TacticalCharacter target)
    {
        if (_self.CurrentCell == null) return null;

        // Sorts sur soi-même ou Boost
        if (spell.zoneType == ZoneType.Self || spell.zoneType == ZoneType.Boost)
            return _self.CurrentCell;

        // Essayer la case directe de la cible
        if (target?.CurrentCell != null && _caster.WouldAcceptCast(spell, target.CurrentCell))
            return target.CurrentCell;

        // Parcourir les cases à portée
        int  effectiveMax = spell.rangeMax + _self.GetBonusRange();
        Cell origin       = _self.CurrentCell;
        for (int dx = -effectiveMax; dx <= effectiveMax; dx++)
        for (int dy = -effectiveMax; dy <= effectiveMax; dy++)
        {
            int dist = Mathf.Abs(dx) + Mathf.Abs(dy);
            if (dist < spell.rangeMin || dist > effectiveMax) continue;
            var cell = GridManager.Instance.GetCell(origin.GridX + dx, origin.GridY + dy);
            if (cell == null) continue;
            if (_caster.WouldAcceptCast(spell, cell)) return cell;
        }
        return null;
    }

    // =========================================================
    // HELPERS — DÉPLACEMENT
    // =========================================================
    private IEnumerator MoveToward(TacticalCharacter target)
    {
        Cell moveCell = FindBestMoveCell(target);
        if (moveCell == null) yield break;

        _self.MoveToCell(moveCell);
        float timeout = 8f;
        while (_self.State == CharacterState.Moving && timeout > 0f)
        {
            timeout -= Time.deltaTime;
            yield return null;
        }
    }

    private Cell FindBestMoveCell(TacticalCharacter target)
    {
        if (_self.CurrentCell == null || target?.CurrentCell == null) return null;

        var reachable = new Pathfinding().GetReachableCells(_self.CurrentCell, _self.CurrentPM);
        if (reachable == null || reachable.Count == 0) return null;

        Cell best     = null;
        int  bestDist = int.MaxValue;
        foreach (var cell in reachable)
        {
            if (cell.IsOccupied && cell != _self.CurrentCell) continue;
            int d = ManhattanDist(cell, target.CurrentCell);
            if (d < bestDist) { bestDist = d; best = cell; }
        }

        return best == _self.CurrentCell ? null : best;
    }

    // =========================================================
    // HELPERS — POSITION
    // =========================================================
    private bool IsAdjacentTo(TacticalCharacter target)
    {
        if (_self.CurrentCell == null || target?.CurrentCell == null) return false;
        return ManhattanDist(_self.CurrentCell, target.CurrentCell) == 1;
    }

    private static int ManhattanDist(Cell a, Cell b)
        => Mathf.Abs(a.GridX - b.GridX) + Mathf.Abs(a.GridY - b.GridY);

    // =========================================================
    // HELPERS — GÉNÉRAUX
    // =========================================================
    private TacticalCharacter FindPlayerCharacter()
    {
        var ci = CombatInitializer.Instance;
        if (ci != null && ci.player != null && ci.player.IsAlive)
            return ci.player;

        foreach (var tc in FindObjectsByType<TacticalCharacter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (tc != _self && tc.IsAlive) return tc;
        return null;
    }

    private void EndMyTurn()
    {
        _myTurn = false;
        if (TurnManager.Instance != null && TurnManager.Instance.IsCombatActive)
            TurnManager.Instance.EndTurn();
    }

    private static bool IsNetworkDuel()
    {
        if (OracleCombatNetBridge.Instance == null) return false;
        return OracleCombatNetBridge.Instance.ShouldSendCommandsOverNetwork;
    }
}
