# ROADMAP TESTEUR — NYMORA
**Version : 1.0 — 2026-05-08**
**Source : audit code complet (Network + Hub + Combat) + croisement avec ROADMAP_NYMORA.md**
**Cible : éliminer toute désynchronisation entre 2 instances ParrelSync avant de continuer le projet**

---

## 0. COMMENT UTILISER CE DOCUMENT

### 0.1 Objectif
Lister **tous les scénarios de test** à exécuter en double instance (ParrelSync) pour confirmer ou infirmer chaque bug suspect identifié à l'audit, et garantir qu'aucune divergence d'état ne subsiste entre client A et client B.

### 0.2 Conventions de catégorie
- `[BUG]` : divergence ou comportement incorrect prouvé à la lecture du code
- `[RACE]` : ordre d'exécution non garanti, peut diverger
- `[RISQUE-SYNC]` : un état modifié localement sans broadcast réseau, ou broadcast partiel
- `[FRAGILE]` : code qui marche aujourd'hui mais sans garde-fou, prêt à casser au moindre changement
- `[À-TESTER]` : pas de bug évident à la lecture, mais zone à valider en jeu
- `[AUTORITÉ-DOUTEUSE]` : pas clair si master ou client local a la décision finale

### 0.3 Priorités
- **P0 = bloquant Alpha** — divergence visible en jeu, rejoue ou crash, à fixer avant tout autre développement
- **P1 = haute** — faux résultats (mauvais MMR, mauvais winner, état incohérent), à fixer dans la semaine
- **P2 = moyenne** — UX dégradée mais sans triche ni divergence d'état logique
- **P3 = basse** — polish, edge cases rarement déclenchés

### 0.4 Méthodologie ParrelSync
1. Lancer le projet original (Editor) = **Instance A**
2. Lancer le clone ParrelSync = **Instance B**
3. Pour chaque test :
   - Vider la console Unity dans les deux instances
   - Lancer dans l'ordre indiqué (qui fait quoi quand)
   - Comparer console A et console B après l'action
   - Comparer le rendu visuel (HP bars, position, statuts, jauges de passif)
   - Cocher la case si OK ; sinon noter dans le journal de bug

### 0.5 Outils recommandés
- Logger un **dump d'état** au début et à la fin de chaque tour (HP/PA/PM/position/jauge passif/effets statut). Comparable entre A et B → repère immédiat de divergence.
- Activer `[Photon] Verbose log` pendant les tests réseau pour voir l'ordre RPC.
- Utiliser une console externe (`tail -f` du log Unity sur Win) pour voir A et B simultanément.

---

## 1. SYNTHÈSE DES BUGS CRITIQUES IDENTIFIÉS

> Liste consolidée par priorité. Détails et scénarios de test dans les sections 3 à 6.

### 1.1 P0 — Bugs bloquants Alpha à fixer en priorité absolue

| # | Bug | Localisation | Symptôme | Section |
|---|-----|--------------|----------|---------|
| ~~P0-1~~ | ~~**Aléatoire non-seedé en combat** (Silence ban / Camouflage shift / MasseCritique proc / Évasif dodge)~~ [FIXÉ 2026-05-08] | `CombatRng.cs` (nouveau) ; refacto `PassiveManager.cs`, `SpellResolver.cs`, `CombatInitializer.cs` | ~~Sorts bannis différents, dodge appliqué chez A pas chez B, dégâts divergents~~ | §4.1 |
| ~~P0-2~~ | ~~**Jauge de passif non synchronisée** (Ghostra/Soulrender/Necram)~~ [PARTIELLEMENT FIXÉ 2026-05-08 — filet en place ; cause racine couverte par P0-1, à confirmer playtest] | `PassiveManager.cs` (helper `LogGaugeMutation` + `GetGaugeChecksum`) ; `OracleCombatNetBridge.cs` (RPC `RpcVerifyPassiveGauges` post-EndTurn) | ~~Une instance débloque le sort signature, pas l'autre. Quand A le lance, B ne le trouve pas dans son deck → RPC échoue~~ | §4.2 |
| ~~P0-3~~ | ~~**Effets de statut appliqués localement sans validation** (Venin auto-marque, Brûlure, Saignement, Shield)~~ [PARTIELLEMENT FIXÉ 2026-05-08 — filet en place ; cause racine couverte par P0-1, à confirmer playtest] | `TacticalCharacter.cs` (helper `LogStatusMutation` + `GetStatusChecksum` + centralisation Add/Remove/Tick/Expire/Absorb/Consume) ; `OracleCombatNetBridge.cs` (RPC `RpcVerifyCombatState` étendu : jauges + statuts post-EndTurn) | ~~Apply/Consume Venin en ordre RPC inversé → dégâts = 0 chez B. Shield expire chez A pas chez B → dégâts divergent~~ | §4.3 |
| ~~P0-4~~ | ~~**HubPlayer destruction locale au retour Hub**~~ [FIXÉ 2026-05-08] | `HubNetworkSpawner.cs` (`OnSceneLoaded` branches unifiées) | ~~`Destroy(_myPlayer)` au lieu de `PhotonNetwork.Destroy()` → avatar fantôme persiste chez l'adversaire après combat~~ Garde `InRoom + IsMine` ajoutée, broadcast `PhotonNetwork.Destroy` quand on est encore en room. | §3.2 |
| ~~P0-5~~ | ~~**Master quitte en plein combat = inversion d'équipes**~~ [FIXÉ 2026-05-08] | `OracleCombatNetBridge.cs` (champs `_localTeamId`/`_slot0ActorNumber`/`_slot1ActorNumber` + `FreezeLocalTeamForMatch`) ; `CombatInitializer.cs` (appel freeze post-`IsArenaReady`) | ~~Master déconnecte → non-master devient master → `GetLocalTeamId()` retourne maintenant 1 au lieu de 2 → contrôle des persos inversé, fin de combat avec mauvais winner~~ | §4.4 |
| ~~P0-6~~ | ~~**Race condition sur LoadLevel master vs non-master au matchmaking**~~ [FIXÉ 2026-05-08] | `OracleNetworkHub.cs` (sync activée en permanence dans `OnConnectedToMaster`) ; `HubMatchmaker.cs` (toggles `StartSearch1v1` / `CancelSearch` supprimés) | ~~Master charge Ranked1v1 avant que `AutomaticallySyncScene` ne soit propagé → le client reste bloqué en Hub~~ `AutomaticallySyncScene = true` désormais set en permanence dès `OnConnectedToMaster` (élimine la race par construction). | §3.1 |
| ~~P0-7~~ | ~~**Seed d'arène non garanti côté non-master**~~ [FIXÉ 2026-05-08 — fallback déterministe via `DeterministicHash(roomName)` au timeout, plus de `Generate()` random local ; log warning structuré pour observabilité] | `ArenaGenerator.cs` (`NetworkGenerateRoutine` 158-220) ; `CombatInitializer.cs` (`DeterministicHash` promue `internal static`) | ~~Si timeout 10s expire, fallback `Generate()` avec seed random → arènes complètement différentes côté A et B en Ranked1v1~~ | §4.5 |
| ~~P0-8~~ | ~~**`OnPlayerLeftRoom` peut donner la victoire au mauvais joueur après master switch**~~ [FIXÉ 2026-05-08 — même cause racine que P0-5] | `OracleCombatNetBridge.cs` (la valeur figée de `GetLocalTeamId()` rend `OnPlayerLeftRoom` correct par construction) | ~~Master quitte → migration → l'ex-non-master appelle `OnNetworkForfeit(GetLocalTeamId())` qui retourne maintenant 1 (au lieu de 2) → s'auto-déclare gagnant à tort~~ | §4.4 |

### 1.2 P1 — Hautes priorités à fixer dans la semaine

| # | Bug | Localisation | Symptôme | Section |
|---|-----|--------------|----------|---------|
| P1-1 | **Double sync de la classe (CustomProperties + RPC bufferisé)** | `HubManager.cs:81`, `HubPlayerAvatar.cs:248` | Race entre les deux chemins → label affiche classe X, animations classe Y | §3.2 |
| P1-2 | **CustomProperties pushées après spawn — race au join Hub** | `HubNetworkSpawner.cs:129-131` | Joueur distant apparaît avec `classId=-1` quelques frames, label `Joueur` générique | §3.2 |
| P1-3 | **Pas d'AuthValues / UserId stable** | `OracleNetworkHub.cs` (absent) | Reconnect = nouvel ActorNumber → reconnexion 60s côté combat ne raccroche jamais l'ancien joueur ; chat sender attribué à un nouveau pseudo | §3.1 |
| P1-4 | **MMR adverse fallback 1000** silencieux | `CombatInitializer.cs:344-358` | Si CustomProperties pas propagées avant fin de match → calcul Elo basé sur 1000 (faux) | §4.6 |
| P1-5 | **`PlayerTtl` 60s + `inactivityPollInterval` 1s** | `HubMatchmaker.cs:144-145`, `OracleCombatNetBridge.cs:25` | Détection déconnexion lente : jusqu'à 60s avant que l'UI timer apparaisse | §4.4 |
| P1-6 | **Cooldown des sorts décrémenté localement** | `TacticalCharacter.cs:586-589` | Si un OnTurnStart RPC arrive en lag, cooldown peut diverger d'un tour entre A et B | §4.7 |
| P1-7 | **Dégâts calculés indépendamment chez chaque client (pas de checksum)** | `SpellResolver.cs:114-135` | Une divergence d'état antérieure cascade silencieusement jusqu'à un crash ou un mauvais winner | §4.8 |
| P1-8 | **Sender chat non déterministe (`Joueur#{ActorNumber}`)** | `ChatSystem.cs:105-114` | Click sur pseudo `Joueur#3` chez B → `PlayerContextMenu.ResolvePlayer` cherche par NickName et ne trouve pas → erreur | §3.3 |
| P1-9 | **Throttling absent sur `PushAccountStatsToPhoton`** | `HubManager.cs:104-105` | Fin de match : MMR + clan XP + class change → 3 `SetCustomProperties` en 10ms → l'un peut écraser l'autre | §3.2 |
| P1-10 | **Décès simultané = winner divergent** | `TurnManager.cs:165-194`, `TacticalCharacter.cs:628-632` (Thorns) | A déclare victoire équipe 1, B déclare victoire équipe 2 → MMR/XP crédités à tort | §4.9 |

### 1.3 P2 — Bugs UX, fragilités

| # | Bug | Localisation | Symptôme | Section |
|---|-----|--------------|----------|---------|
| P2-1 | Race ChatBubble pas créée au join | `HubChatBubbleBridge.cs:24-30`, `HubPlayerAvatar.cs:84-85` | Premiers messages reçus n'ont pas de bulle au-dessus de l'avatar | §3.3 |
| P2-2 | `HubInputState.WasClickConsumedThisFrame()` strict equal frame | `HubInputState.cs:12-24`, `HubCharacterController.cs:147` | Selon ordre d'exécution Update, un clic avatar peut déclencher en plus un déplacement | §3.2 |
| P2-3 | Leaderboard pas de OnPlayerPropertiesUpdate hook si en background | `LeaderboardUI.cs:654-677` | MMR change pendant qu'il est masqué → revient sans trigger refresh complet | §3.4 |
| P2-4 | Double avatar position sync (PhotonTransformView + HubPlayerAvatar) | `HubPlayerAvatar.cs:18-19, 99-101` | Jitter possible sur l'avatar distant si les deux écrivent transform | §3.2 |
| P2-5 | ChallengePopup singleton non protégé contre double Show rapide | `ChallengeSystem.cs:295-298` | Deux défis en 50ms → la popup peut rester fermée | §3.5 |
| P2-6 | DisconnectionTimerUI silencieux si null | `OracleCombatNetBridge.cs:316` | Si UI manquante, le forfait s'enclenche sans aucune indication | §4.4 |
| P2-7 | `JoinRandomRoom` puis `CreateRoom` (race deux rooms parallèles) | `OracleNetworkHub.cs:100-102` | Deux ParrelSync au même instant → chacun crée sa propre room → matchmaking infini | §3.1 |
| P2-8 | Sort lancé pendant fin de tour automatique (timer 0) | `TurnManager.cs:154-159`, `SpellCaster.cs:106-148` | Animation et résolution chevauchent EndTurn → ressources dépensées 0 ou 2 fois | §4.7 |

### 1.4 P3 — Polish

| # | Item | Section |
|---|------|---------|
| P3-1 | Pas d'icônes graphiques de rang (couleurs uniquement) | §6 (déjà documenté) |
| P3-2 | Pas de barre de progression XP visuelle (texte uniquement) | §6 |
| P3-3 | Layouts modal Profil et carrousel — vérifier rendu sur résolutions exotiques | §6 |
| P3-4 | Frames idle Necram fallback statique | §6 |

---

## 2. INVENTAIRE RÉSEAU

> Référence pour traquer une régression sur tel code Photon, tel RPC, telle CustomProperty.

### 2.1 Codes RaiseEvent utilisés

| Code | Constante | Émetteur | Receivers | Payload |
|------|-----------|----------|-----------|---------|
| 100 | `EVT_GLOBAL` (ChatSystem) | Tout joueur | `ReceiverGroup.Others` | `[byte chan, string sender, string recip, string text, long ts]` |
| 101 | `EVT_PRIVATE` (ChatSystem) | Tout joueur | `TargetActors = {destinataire}` | idem |
| 102 | `EVT_COMBAT` (ChatSystem) | Tout joueur en combat | `ReceiverGroup.Others` | idem |
| 110 | `EVT_CHALLENGE_REQUEST` (ChallengeSystem) | Challenger | `TargetActors = {target}` | `[string challengerName, string roomName]` |
| 111 | `EVT_CHALLENGE_RESPONSE` (ChallengeSystem) | Receveur | `TargetActors = {challenger}` | `[string responderName, bool accepted, string roomName]` |

**Note** : Tous < 200 (zone réservée Photon). OK.

### 2.2 RPC `[PunRPC]` recensés

#### Combat (OracleCombatNetBridge)

| RPC | Cible | Payload | Émetteur | Notes |
|-----|-------|---------|----------|-------|
| `RpcMasterValidatePlacement` | MasterClient | `(slot, gridX, gridY)` | Non-master | Valide puis broadcast |
| `RpcApplyPlacement` | All | `(slot, gridX, gridY)` | Master | Place le perso sur tous les clients |
| `RpcMasterValidateMove` | MasterClient | `(slot, x, y)` | Non-master | Valide puis broadcast |
| `RpcApplyMove` | All | `(slot, x, y)` | Master | Applique le déplacement |
| `RpcMasterValidateCastSpell` | MasterClient | `(slot, spellName, x, y)` | Non-master | Valide puis broadcast |
| `RpcApplyCastSpell` | All | `(slot, spellName, x, y)` | Master | Lance le sort sur tous les clients |
| `RpcMasterValidateEndTurn` | MasterClient | `(slot)` | Non-master | Valide puis broadcast |
| `RpcApplyEndTurn` | All | `(slot)` | Master | `TurnManager.EndTurn()` |
| `RpcRequestForfeit` | MasterClient | `(winnerTeamId)` | Non-master | Master corrige et broadcast |
| `RpcForceForfeit` | All | `(winnerTeamId)` | Master | `OnNetworkForfeit()` |
| `RpcApplyChat` | All | `(senderName, message)` | Tout joueur | Ajoute au log combat |

#### Hub

| RPC | Cible | Payload | Émetteur | Notes |
|-----|-------|---------|----------|-------|
| `RpcSetHubClassId` | AllBuffered | `(int classIdInt)` | Tout joueur (à OnClassChanged) | **Doublon avec CustomProperty `classId` → race** |

### 2.3 Custom Properties

#### Player.CustomProperties

| Clé | Type | Écrit par | Lu par | Quand |
|-----|------|-----------|--------|-------|
| `mmr` | int | `HubManager.PushAccountStatsToPhoton()`, `CombatInitializer.PublishLocalMMRToPhoton()` | LeaderboardUI, PlayerContextMenu, ChatUI, `CombatInitializer.ReadOpponentMMRFromPhoton()` | OnMMRChanged + start of combat |
| `wins` | int | HubManager | LeaderboardUI, PlayerContextMenu | OnAccountStats |
| `totalGames` | int | HubManager | LeaderboardUI | idem |
| `classId` | int | HubManager + HubMatchmaker.TryStartCombat (redondance) | LeaderboardUI, PlayerContextMenu, HubPlayerAvatar | OnClassChanged + match found |
| `clanTag` | string | HubManager | LeaderboardUI, PlayerContextMenu, HubPlayerLabel | OnClanChanged |
| `clanName` | string | HubManager | LeaderboardUI, PlayerContextMenu | idem |
| `clanLevel` | int | HubManager | LeaderboardUI, PlayerContextMenu | idem |

#### Room.CustomProperties

| Clé | Type | Écrit par | Lu par |
|-----|------|-----------|--------|
| `arena_seed_<sceneName>` | int | `ArenaGenerator.NetworkGenerateRoutine` (master uniquement) | tous via WaitForRoomThenGenerate |

**Pas de Custom Properties pour : HP, PA, PM, position, jauge de passif, effets de statut, cooldowns.** Tous calculés localement → P0-2, P0-3, P1-6, P1-7.

### 2.4 Vérifications `PhotonNetwork.IsMasterClient`

#### Combat
- `OracleCombatNetBridge.cs:78` (GetLocalTeamId)
- `OracleCombatNetBridge.cs:91` (GetLocalControlledCharacter)
- `OracleCombatNetBridge.cs:117, 136, 153` (TrySubmit*)
- `OracleCombatNetBridge.cs:164-167, 185-189, 212-215` (RpcMasterValidate*)
- `OracleCombatNetBridge.cs:379, 388, 404` (Forfait)
- `OracleCombatNetBridge.cs:514` (Placement)
- `CombatInitializer.cs:614, 1020`

#### Hub
- `OracleNetworkHub.cs:148-152` (LoadLevel)
- `HubMatchmaker.cs:175` (TryStartCombat → LoadLevel)

### 2.5 Scènes & transitions réseau

| Trigger | LoadLevel | Qui décide | AutomaticallySyncScene |
|---------|-----------|-------------|------------------------|
| Match 1v1 trouvé | "Ranked1v1" | Master uniquement | `true` (mis localement par `StartSearch1v1`) |
| Forfait / fin de combat | "Hub" | Local par client | `false` après retour |
| Training | "Training" | Local | `false` |

---

## 3. TESTS — COUCHE RÉSEAU GLOBALE

### 3.1 Bootstrap & Connexion

#### TR-3.1.1 — Connexion simultanée 2 instances [P2-7]
- [ ] **A** : Lancer Boot_Network. Attendre `OnConnectedToMaster`.
- [ ] **B** : Lancer Boot_Network. Attendre `OnConnectedToMaster`.
- [ ] Cliquer `JoinOrCreateQuickMatchRoom()` sur A et B au même instant (< 100 ms d'écart).
- [ ] Attendu : A et B dans la **même** room, log `OnJoinedRoom` avec le même Name.
- [ ] Échec possible : 2 rooms parallèles `oracle_xxx` et `oracle_yyy`, A reste seul, B reste seul.

#### TR-3.1.2 — Reconnect après déconnexion [P1-3]
- [ ] **A et B** dans une même room (HUB_GLOBAL).
- [ ] **A** : `Alt+F4` (kill processus brutal, pas Leave propre).
- [ ] Attendre 2 s.
- [ ] **A** : Relancer Unity, attendre `ConnectUsingSettings` automatique.
- [ ] Attendu : A revient dans HUB_GLOBAL avec **le même `UserId`** et reprend son état.
- [ ] Échec actuel attendu : nouvel `ActorNumber`, B voit deux entrées "Joueur" dans la room.

#### TR-3.1.3 — Timeout connexion (réseau coupé) [RISQUE-001]
- [ ] Bloquer le port Photon via firewall (sortant 5055/5056).
- [ ] **A** : `ConnectUsingSettings()`.
- [ ] Attendre 15 s.
- [ ] Attendu : un message d'erreur ou un timeout proprement géré.
- [ ] Échec actuel : écran noir, aucun feedback.

#### TR-3.1.4 — NickName synchronisé après changement de compte [P1-3 / RISQUE-002]
- [ ] **A** : changer `AccountManager.CurrentAccount.displayName` → "Lorenzo".
- [ ] **A** : `Connect()`, rejoindre HUB_GLOBAL.
- [ ] **B** : vérifier `A.NickName == "Lorenzo"`.
- [ ] Attendu : NickName synchro.
- [ ] Échec : NickName resté à l'ancien.

#### TR-3.1.5 — `AutomaticallySyncScene` propagation [P0-6 / BUG-008]
- [ ] **A et B** : `StartSearch1v1()` chacun.
- [ ] Vérifier `PhotonNetwork.AutomaticallySyncScene == true` côté A.
- [ ] Vérifier `PhotonNetwork.AutomaticallySyncScene == true` côté B **avant** que master ne fasse `LoadLevel`.
- [ ] Attendu : true des deux côtés.
- [ ] Échec : le master tire LoadLevel avant que B n'ait eu le temps de l'activer → B reste en Hub.

#### TR-3.1.6 — `IsReadyForRoom` & `IsConnectedAndReady` race
- [ ] **A** : cliquer "Connect" puis IMMÉDIATEMENT "Join Match".
- [ ] Attendu : soit refus propre avec message ("Pas encore prêt"), soit retry automatique.
- [ ] Échec actuel : silence total, le bouton ne déclenche rien.

#### TR-3.1.7 — Boot_Network : LoadLevel master sans `AutomaticallySyncScene`
- [ ] Configurer `Boot_Network.unity` avec `automaticallySyncScene = false` (état par défaut).
- [ ] **A et B** rejoignent room.
- [ ] Master déclenche `LoadLevel(combatSceneName)`.
- [ ] Attendu : si `automaticallySyncScene = false`, B doit tout de même suivre via mécanisme alternatif **ou bien** la config doit refuser de partir.
- [ ] Échec : A en combat, B en Hub indéfiniment.

#### TR-3.1.8 — Reconnexion pendant `EmptyRoomTtl`
- [ ] **A** seul en room, **A** se déconnecte brutalement.
- [ ] Attendre 30 s (avant `EmptyRoomTtl=60s`).
- [ ] **A** se reconnecte → tente de rejoindre la room par son nom exact.
- [ ] Attendu : retrouve son slot, son ActorNumber préservé.
- [ ] Échec : rejoint comme nouveau joueur, état combat perdu.

#### TR-3.1.9 — Reconnexion après `EmptyRoomTtl` expiré
- [ ] Idem TR-3.1.8 mais attendre 70 s (TTL expiré).
- [ ] Attendu : Photon refuse, le client reçoit une erreur, redirection vers MainMenu.
- [ ] Échec : crash ou écran figé.

### 3.2 Hub — Sync joueurs / spawn / classe

#### TR-3.2.1 — Spawn synchrone basique [P1-2]
- [ ] **A** : ouvrir Hub, sélectionner classe Soulrender, attendre que l'avatar apparaisse.
- [ ] **B** : ouvrir Hub.
- [ ] Attendu chez A : avatar B visible immédiatement avec sa classe correcte (label + sprite).
- [ ] Attendu chez B : avatar A visible immédiatement comme Soulrender.
- [ ] Échec actuel : `classId = -1` quelques frames, label "Joueur" générique avant que CustomProperties ne propage.

#### TR-3.2.2 — Avatar disparaît au départ [P0-4]
- [ ] **A et B** dans Hub, visibles mutuellement.
- [ ] **A** : kill processus.
- [ ] Attendu chez B : avatar A disparaît en < 500 ms via `OnPlayerLeftRoom`.
- [ ] Échec : avatar fantôme reste figé.

#### TR-3.2.3 — Retour au Hub après combat [P0-4]
- [ ] **A et B** terminent un combat (victoire / forfait / abandon).
- [ ] Les deux retournent au Hub.
- [ ] Attendu chez A : avatar B visible, **non dupliqué**, à la position de spawn.
- [ ] Attendu chez B : symétrique.
- [ ] Échec : avatar fantôme dans le Hub car `Destroy(_myPlayer)` au lieu de `PhotonNetwork.Destroy()` à `HubNetworkSpawner.cs:68`.

#### TR-3.2.4 — Quitter Hub vers matchmaking [P0-4]
- [ ] **A et B** en HUB_GLOBAL.
- [ ] **B** : clique "Recherche 1v1" → `StartSearch1v1` → quitte HUB_GLOBAL.
- [ ] Attendu chez A : avatar B disparaît dans la frame.
- [ ] Échec : avatar B figé pendant 1-2 s avant disparition.

#### TR-3.2.5 — Double sync de classe (CustomProperties + RPC) [P1-1]
- [ ] **A** : changer rapidement de classe (Ghostra → Soulrender → Necram → Ghostra) en < 500 ms.
- [ ] **B** : observer l'avatar A.
- [ ] Attendu : convergence finale propre sur Ghostra (label, sprite, animations cohérents).
- [ ] Échec : label affiche Soulrender mais animations Ghostra, ou inverse, dû au race entre `RpcSetHubClassId` (AllBuffered) et `SetCustomProperties("classId")`.
- [ ] **Action recommandée** : supprimer le RPC bufferisé, n'utiliser que CustomProperties.

#### TR-3.2.6 — Throttling des CustomProperties [P1-9]
- [ ] **A** : terminer un combat Ranked → MMR change + clan XP gagné + class change déclenché.
- [ ] Vérifier dans Photon que les 3 `SetCustomProperties` sont batch ou throttle.
- [ ] Attendu : B reçoit toutes les valeurs cohérentes.
- [ ] Échec : un `SetCustomProperties` écrase l'autre, MMR à jour mais clanLevel pas à jour.

#### TR-3.2.7 — `HubInputState` clic-vs-déplacement [P2-2]
- [ ] **A** : clic rapide sur l'avatar de B (qui ouvre `PlayerContextMenu`).
- [ ] Vérifier que **aucun déplacement** vers la case sous l'avatar n'est déclenché.
- [ ] Vérifier `_consumedFrame == Time.frameCount` au moment où `HubCharacterController.Update` lit l'état.
- [ ] Échec possible si l'ordre Update Unity place HubCharacterController avant HubPlayerAvatar.

#### TR-3.2.8 — `JoinOrCreateRoom` HUB_GLOBAL race
- [ ] **A et B** dans Hub.
- [ ] Couper réseau pour les deux à la même seconde, puis le rétablir.
- [ ] Attendu : les deux rejoignent **la même** instance HUB_GLOBAL.
- [ ] Échec : 2 rooms HUB_GLOBAL fantômes.

#### TR-3.2.9 — Double sync position (PhotonTransformView + HubPlayerAvatar) [P2-4]
- [ ] **A** : se déplacer rapidement dans le Hub.
- [ ] **B** : observer l'avatar A.
- [ ] Attendu : déplacement fluide, pas de jitter.
- [ ] Échec : tremblements à la position cible (deux systèmes écrivent transform).

#### TR-3.2.10 — `PhotonNetwork.Instantiate` HubPlayer absent
- [ ] Renommer temporairement le prefab `HubPlayer` ou supprimer son meta.
- [ ] **A** : ouvrir Hub.
- [ ] Attendu : log d'erreur clair "Avatar prefab manquant".
- [ ] Échec : Hub silencieusement vide, aucune erreur visible.

### 3.3 Chat & Bulles

#### TR-3.3.1 — Chat Global A → B [P1-8]
- [ ] **A** : envoyer "Hello" en Global.
- [ ] **B** : recevoir le message en < 500 ms, sender = pseudo de A.
- [ ] Vérifier que la **bulle** apparaît au-dessus de l'avatar A (durée 4 s + fade 0.6 s).
- [ ] Échec si :
  - Sender = `Joueur#3` au lieu du vrai pseudo (cas non-loggué).
  - Bulle absente (HubChatBubble pas créé à temps, voir TR-3.3.4).

#### TR-3.3.2 — Chat Privé
- [ ] **A** : clic sur lien pseudo "B" dans un message Global → ouvre `PlayerContextMenu`.
- [ ] Cliquer "Message privé" → onglet Privé créé avec sous-tab "B".
- [ ] **A** : envoyer "Hi B".
- [ ] **B** : recevoir uniquement dans onglet Privé/A, badge unread = 1.
- [ ] Vérifier qu'aucun autre joueur dans HUB_GLOBAL ne reçoit (TargetActors).

#### TR-3.3.3 — Resolve sender unique [P1-8]
- [ ] **A et B** non loggués (pas de `displayName`, `NickName` vide).
- [ ] **A** : envoyer message Global.
- [ ] **B** : sender affiché = `Joueur#<ActorNumber A>`.
- [ ] **B** : clic sur ce sender → `PlayerContextMenu.Open("Joueur#3")`.
- [ ] Attendu : `ResolvePlayer` retrouve A par fallback ActorNumber.
- [ ] Échec : "joueur introuvable".

#### TR-3.3.4 — Race ChatBubble au join Hub [P2-1]
- [ ] **A** : déjà dans Hub depuis 5 s.
- [ ] **B** : ouvrir Hub.
- [ ] Au moment où la scène B finit de charger, **A envoie message Global IMMÉDIATEMENT** (< 200 ms après).
- [ ] Attendu chez B : bulle apparaît au-dessus de l'avatar A.
- [ ] Échec : pas de bulle (HubChatBubble pas encore attaché).

#### TR-3.3.5 — Chat Combat
- [ ] **A et B** en Ranked1v1.
- [ ] **A** : envoyer message via ChatUI Combat.
- [ ] **B** : recevoir en onglet Combat (mode Fixed du ChatUI).
- [ ] Vérifier que les **logs combat** (sorts/dégâts) arrivent bien dans onglet Système (V0).

#### TR-3.3.6 — Chat Clan local-only
- [ ] **A** dans clan [LEG].
- [ ] **B** dans clan [LEG] aussi (test futur — pour l'instant les clans sont locaux).
- [ ] **A** envoie message en onglet Clan.
- [ ] Attendu V0 : message visible chez A uniquement (`isLocalOnly = true`).
- [ ] **À fixer V1** : le clan chat est aujourd'hui mock local — à brancher sur Photon avec une convention de filtrage par `clanTag`.

#### TR-3.3.7 — Notifications Système
- [ ] **A** : gagner un match avec promotion de rang.
- [ ] Attendu : notification Système "Promotion : nouveau rang ..." dans le ChatUI.
- [ ] **A** : créer un clan.
- [ ] Attendu : notification Système "Clan créé : [TAG] Nom".

#### TR-3.3.8 — Persistance fenêtre chat
- [ ] **A** : déplacer + redimensionner + collapse + ajuster opacité du ChatUI.
- [ ] Quitter Unity, relancer.
- [ ] Attendu : tous les paramètres restaurés (PlayerPrefs `Nymora.Window.ChatHub.*`).

#### TR-3.3.9 — Onglet Global agrégé
- [ ] **A** reçoit messages dans Global, Privé, Clan, Système.
- [ ] L'onglet Global doit montrer tout fusionné avec préfixes `[MP]`, `[Combat]`, `[Clan]`, `[Sys]`.

#### TR-3.3.10 — Réseau indisponible — fallback local
- [ ] Désactiver Photon (`PhotonNetwork.Disconnect`).
- [ ] **A** : envoyer message Global.
- [ ] Attendu : notification Système "Réseau indisponible — message Global envoyé en local uniquement".

### 3.4 Leaderboard

#### TR-3.4.1 — Affichage Global tri MMR desc
- [ ] **A** (MMR 1500), **B** (MMR 2000), **C** (MMR 1200) dans HUB_GLOBAL.
- [ ] **A** ouvre Leaderboard, onglet Global.
- [ ] Attendu : ligne 1 = B, ligne 2 = A, ligne 3 = C.
- [ ] Vérifier ligne A surlignée (joueur local, fond `(0.20,0.18,0.10)` + outline doré + pseudo doré).

#### TR-3.4.2 — Filtrage par classe
- [ ] **A** Soulrender, **B** Ghostra, **C** Soulrender.
- [ ] Onglet Soulrender → A et C visibles, B absent.
- [ ] Onglet vide (Necram) → message "Aucun joueur dans cet onglet."

#### TR-3.4.3 — Onglet Clans
- [ ] **A** et **B** dans clan [LEG] (lvl 2), **C** dans [WAR] (lvl 1).
- [ ] Attendu : 2 lignes, [LEG] devant [WAR] (clanLevel desc), `Membres : 2` pour [LEG].

#### TR-3.4.4 — Refresh live changement de classe [P2-3]
- [ ] **A** ouvre Leaderboard, onglet Soulrender.
- [ ] **B** change classe Ghostra → Soulrender.
- [ ] Attendu chez A : B apparaît dans l'onglet Soulrender immédiatement (callback `OnPlayerPropertiesUpdate`).

#### TR-3.4.5 — Refresh live départ/arrivée
- [ ] **A** ouvre Leaderboard.
- [ ] **C** quitte Hub.
- [ ] Attendu : ligne C disparaît.
- [ ] **D** rejoint Hub.
- [ ] Attendu : ligne D apparaît.

#### TR-3.4.6 — Click ligne joueur ouvre PlayerContextMenu
- [ ] Click sur la ligne A → `PlayerContextMenu` de A avec MMR + Niveau + Clan réels (post-5.9).
- [ ] Click sur sa propre ligne → niveau réel via `ClassProgressionManager`.

#### TR-3.4.7 — Pas en room
- [ ] Forcer `PhotonNetwork.LeaveRoom` puis ouvrir Leaderboard.
- [ ] Attendu : message "Vous devez être en ligne pour voir le classement." centré.

#### TR-3.4.8 — Stress
- [ ] Ouvrir/fermer le modal 20 fois en 5 s.
- [ ] Attendu : aucune NRE, aucun warning Photon.

### 3.5 Défis

#### TR-3.5.1 — Envoi/réception
- [ ] **A** clic avatar B → "Lancer un défi".
- [ ] **A** : notification "Défi envoyé".
- [ ] **B** : `ChallengePopup` apparaît avec "Joueur A t'a défié".
- [ ] Vérifier que les autres joueurs en HUB_GLOBAL ne reçoivent **pas** la popup (TargetActors).

#### TR-3.5.2 — Acceptation
- [ ] **B** : clic Accepter.
- [ ] **A et B** : notifs symétriques "Défi accepté".
- [ ] V0 : log placeholder côté launch.
- [ ] **À tester V1** : launch effectif d'une room Ranked1v1.

#### TR-3.5.3 — Refus
- [ ] **B** : clic Refuser.
- [ ] **A et B** : notifs "Défi refusé".

#### TR-3.5.4 — Joueur introuvable
- [ ] **A** envoie défi à C, mais C quitte la room avant que la popup s'affiche.
- [ ] Attendu : message "Joueur introuvable" côté A, pas de crash.

#### TR-3.5.5 — Double Show rapide [P2-5]
- [ ] **B** envoie défi à A, A refuse.
- [ ] **B** renvoie défi à A en < 50 ms.
- [ ] Attendu : popup visible.
- [ ] Échec : popup reste fermée.

#### TR-3.5.6 — Joueur in-combat
- [ ] **À tester quand V1 livré** : Si **C** est en combat, le bouton "Lancer un défi" doit être désactivé.
- [ ] V0 actuel : pas de blocage, à corriger.

#### TR-3.5.7 — 3e joueur arrive pendant un défi
- [ ] HUB_GLOBAL accepte n joueurs (`MaxPlayers = 0`), donc OK.
- [ ] **C** arrive en HUB_GLOBAL pendant que A défie B.
- [ ] Attendu : C ne reçoit aucune popup (TargetActors), uniquement A et B impliqués.

### 3.6 Matchmaking 1v1

#### TR-3.6.1 — Queue + match found
- [ ] **A** : `StartSearch1v1`.
- [ ] **B** (T+200 ms) : `StartSearch1v1`.
- [ ] Attendu sur A et B : `OnPlayerCountUpdated(2,2)` puis `OnMatchFound`.
- [ ] Attendu : `LoadLevel("Ranked1v1")` côté master (uniquement) → suivi automatique côté client via `AutomaticallySyncScene`.

#### TR-3.6.2 — Annulation
- [ ] **A** : `StartSearch1v1`, attendre 1 s.
- [ ] **A** : `CancelSearch`.
- [ ] Attendu : `IsSearching = false`, `OnSearchCancelled` invoqué, `AutomaticallySyncScene = false`, retour HUB_GLOBAL avec re-spawn avatar.

#### TR-3.6.3 — Joueur quitte avant LoadLevel [P0-4]
- [ ] **A et B** : `StartSearch1v1`.
- [ ] `OnMatchFound` déclenché.
- [ ] **A** : `OnApplicationQuit` (kill avant que master fasse LoadLevel).
- [ ] Attendu : B reçoit `OnPlayerLeftRoom`, retourne proprement au Hub.
- [ ] Échec : B charge Ranked1v1 seul, freeze.

#### TR-3.6.4 — Master quitte juste avant LoadLevel [P0-6]
- [ ] **A** master, **B** client.
- [ ] `OnMatchFound` déclenché.
- [ ] **A** kill processus 50 ms avant `PhotonNetwork.LoadLevel`.
- [ ] Attendu : migration, B retourne au Hub.
- [ ] Échec : B charge Ranked1v1 mais sans master pour valider, combat mort-né.

#### TR-3.6.5 — Race `JoinRandomOrCreateRoom`
- [ ] 4 instances ParrelSync : A, B, C, D, tous lancent `StartSearch1v1` au même instant.
- [ ] Attendu : 2 rooms 1v1 (A+B et C+D).
- [ ] Échec : 4 rooms parallèles.

### 3.7 Clan sync

#### TR-3.7.1 — Création clan
- [ ] **A** crée clan "Legends" [LEG].
- [ ] Vérifier `CustomProperties.clanTag = "LEG"`, `clanName = "Legends"`, `clanLevel = 1`.
- [ ] **B** voit l'avatar A avec `[LEG]` dans `HubPlayerLabel`.
- [ ] **B** voit `[LEG] A — Lvl 1` dans le Leaderboard onglet Clans.

#### TR-3.7.2 — Quitter clan
- [ ] **A** clic "Quitter le clan".
- [ ] Attendu : `clanTag = ""`, label sans tag, leaderboard sans ligne clan.

#### TR-3.7.3 — Validation inputs
- [ ] Tag avec espace, symbole, 1 char → erreur dans le chat Hub.
- [ ] Nom 2 chars → erreur.

#### TR-3.7.4 — Persistance
- [ ] Quitter Unity, relancer.
- [ ] Attendu : clan rechargé depuis `PlayerAccountData.clanJson`.

#### TR-3.7.5 — Level up
- [ ] Forcer `ClanManager.AddXPToClan(500)` via console.
- [ ] Attendu : message chat doré "Votre clan vient d'atteindre le niveau 2".

---

## 4. TESTS — COMBAT MULTIJOUEUR (Ranked1v1)

> **PRIORITÉ ABSOLUE** : c'est ici que la majorité des bugs P0 sont concentrés. Tester chaque section avant de continuer le projet.

### 4.1 Aléatoire non-seedé [P0-1]

#### TC-4.1.1 — Silence : sort banni divergent
- [ ] **A** Soulrender 6+ sorts attaque, **B** Soulrender (cible).
- [ ] **A** lance Silence sur B.
- [ ] Vérifier dans le log A et B : nom du sort banni.
- [ ] Attendu : même sort banni des deux côtés.
- [ ] Échec attendu : `Random.Range` local → sorts différents.

#### TC-4.1.2 — Camouflage shift position
- [ ] **A** Ghostra, fin de tour sans cast → passif Camouflage shift vers case libre.
- [ ] Vérifier position de A chez A et chez B.
- [ ] Attendu : même cell.
- [ ] Échec : case différente.

#### TC-4.1.3 — Masse Critique proc
- [ ] **A** avec passif Masse Critique (procChance par exemple 0.4).
- [ ] **A** lance 10 sorts d'affilée sur **B**.
- [ ] Comparer les dégâts affichés (FloatingDamage) tour par tour.
- [ ] Attendu : chaque sort produit le même dégât chez A et B.
- [ ] Échec : un sort × 1.4 chez A, dégât normal chez B.

#### TC-4.1.4 — Évasif dodge
- [ ] **A** avec passif Évasif (procChance), **B** lance 10 sorts à distance.
- [ ] Comparer dégâts reçus chez A et chez B.
- [ ] Attendu : identiques.

#### TC-4.1.5 — Placement IA Training (hors scope ranked)
- [ ] Mode Training. Vérifier que le placement IA est cohérent run après run (peu importe sync car solo).
- [ ] Cas Ranked : pas concerné, c'est un humain qui place.

**Action recommandée** :
- Soit `UnityEngine.Random.InitState(arenaSeed)` au début de chaque tour (déterministe par tour).
- Soit passer un `System.Random` master-only en paramètre des effets stochastiques avec broadcast du résultat.

### 4.2 Jauge passif non synchronisée [P0-2]

> **État 2026-05-08** : filet de sécurité posé (helper `LogGaugeMutation` + checksum `RpcVerifyPassiveGauges` post-EndTurn). Cause racine (RNG non-seedé) couverte par P0-1. Tests TC-4.2.* à exécuter pour valider empiriquement. **Toute divergence** sera maintenant surfacée dans la console par un message `[PassiveManager] DESYNC jauge passif - slot=X local=Y master=Z`. En l'absence de ce log → P0-2 fermé. Necram (TC-4.2.3) dépend de P0-3 (statuts Venin) à confirmer après ce fix.

#### TC-4.2.1 — Ghostra dorsal
- [ ] **A** Ghostra (jauge 0/8). **A** lance 3 attaques dorsales sur **B**.
- [ ] Comparer `_ghostraJauges` chez A et chez B.
- [ ] Attendu : 3/8 puis 6/8 puis évolution cohérente.
- [ ] Échec : divergence dès qu'un dégât diverge (cf. P0-1).

#### TC-4.2.2 — Soulrender accum dégâts
- [ ] **A** Soulrender. **A** inflige 100 dégâts à **B**.
- [ ] `_soulrenderDamageAccum += 100`. Jauge gagnée = 100/60 = 1.
- [ ] Vérifier message "[Soulrender] +1 jauge" dans console A **et** console B.
- [ ] Échec : si le 100 → 95 chez B (dodge proc), accum diverge.

#### TC-4.2.3 — Necram Toxine auto-marque
- [ ] **A** Necram. **A** hit **B** 3 fois (1ère catégorie attaque).
- [ ] Vérifier que **B** reçoit Venin (1 stack par hit) chez A et chez B.
- [ ] Vérifier que la jauge Necram augmente côté A.
- [ ] Attendu : `AddRuntimeSpell(Virus Fatal)` au palier Enragé chez A et chez B.
- [ ] Échec : Virus Fatal en main chez A pas chez B → quand A le lance, B échoue (`FindSpellInDeck` retourne null).

#### TC-4.2.4 — Changement palier visuel
- [ ] Atteindre palier Enragé.
- [ ] Vérifier que **CharacterCircle** change de couleur/scale/particules chez A et chez B.
- [ ] Si A est en Enragé chez A mais en Éveillé chez B → P0-2 confirmé.

**Action recommandée** : ajouter `passive_gauge_slot{0,1}` aux Custom Properties room ou broadcast un RPC `RpcSyncGauge(slot, value)` après chaque modification.

### 4.3 Effets de statut [P0-3]

> **État 2026-05-08** : filet de sécurité posé (helper `LogStatusMutation` sur tous les chemins Add/Remove/Tick/Expire/Absorb/Consume + `GetStatusChecksum` déterministe trié par enum/value/duration). RPC `RpcVerifyPassiveGauges` étendu en `RpcVerifyCombatState` qui broadcast 4 ints : `gauge0/1` (P0-2) + `status0/1` (P0-3) après chaque `RpcApplyEndTurn`. Cause racine (RNG non-seedé + ordre RPC) couverte par P0-1 + Photon Reliable, structure `List<StatusEffect>` déjà déterministe. Tests TC-4.3.* à exécuter pour valider empiriquement. **Toute divergence** sera surfacée par un message `[StatusEffect] DESYNC statuts - slot=X local=Y master=Z` ; les logs `[StatusEffect] target=slotN action=... type=... value=... duration=... src=...` permettent de localiser le tour exact où la divergence s'est introduite.

#### TC-4.3.1 — Apply Venin
- [ ] **A** Necram. **A** lance Inoculation (Apply Venin) sur **B** au tour T1.
- [ ] Vérifier `B.HasStatus(Venin) == true` chez A **et** chez B avant le tour T2.

#### TC-4.3.2 — Apply puis Consume Venin (RPC ordre)
- [ ] **A** lance Apply au T1, **A** lance Consume au T2 (rapide).
- [ ] Si lag de 200 ms côté B, le Consume RPC peut arriver avant ou après l'Apply.
- [ ] Attendu : dégâts identiques (Apply traité avant Consume, ordre garanti par Photon en mode Reliable).
- [ ] Échec : 0 dégâts chez B car Consume traité avant Apply.

#### TC-4.3.3 — Brûlure tick au démarrage du tour
- [ ] **B** sous Brûlure 5 (3 tours).
- [ ] À chaque OnTurnStart de B, vérifier dégâts tick chez A et chez B.

#### TC-4.3.4 — Saignement multi-stack
- [ ] **B** reçoit 3× Saignement.
- [ ] À OnTurnStart, vérifier somme des ticks.

#### TC-4.3.5 — Shield absorption
- [ ] **B** a Shield 50, **A** lance sort de 80 dégâts.
- [ ] Vérifier : Shield consommé 50, HP de B réduit de 30.
- [ ] **Critique** : vérifier que la valeur Shield restante est identique chez A et chez B.

#### TC-4.3.6 — Shield expiration
- [ ] **B** a Shield 50 (2 tours).
- [ ] Attendre 2 tours (ticks).
- [ ] Vérifier expiration synchrone chez A et chez B.

#### TC-4.3.7 — Trauma -2 PA
- [ ] **B** sous Trauma au tour T1.
- [ ] Au T2 (tour de B), vérifier `MaxPA - 2`.

#### TC-4.3.8 — Paralysie (Nightseer, futur)
- [ ] À tester quand Nightseer livré (Phase 3.1).

#### TC-4.3.9 — Thorns counter post-mort
- [ ] **A** attaque **B** qui a Thorns. **B** meurt mais Thorns riposte → A peut mourir.
- [ ] Vérifier que `OnDeath` ne se déclenche pas 2 fois.
- [ ] Cas extrême : double mort → vérifier section 4.9.

### 4.4 Déconnexion / Reconnexion [P0-5, P0-8]

#### TC-4.4.1 — Master quitte en plein combat [P0-5, P0-8]
- [ ] **A** master, **B** client. Combat tour 3.
- [ ] **A** : `Disconnect()`.
- [ ] Vérifier `OnMasterClientSwitched` chez B → B devient master.
- [ ] **CRITIQUE** : vérifier `GetLocalTeamId()` chez B retourne **encore 2** et non 1.
- [ ] Vérifier que B n'envoie pas un `OnNetworkForfeit(GetLocalTeamId())` en mauvais sens.
- [ ] Échec actuel : B se voit attribuer la victoire à tort.
- [ ] **Action** : `GetLocalTeamId` doit retourner un ID stable (figé en début de combat).

#### TC-4.4.2 — Détection inactivité
- [ ] **A** : couper réseau brutal pendant combat (firewall).
- [ ] **B** : `inactivityPollInterval = 1s` → détection en 1-30 s.
- [ ] Attendu : `DisconnectionTimerUI.Show` apparaît chez B avec compte à rebours 60 s.
- [ ] **À tester** : si détection > 30 s, expérience UX dégradée → réduire `inactivityPollInterval` à 0.5 s.

#### TC-4.4.3 — Reconnexion pendant timer
- [ ] Idem 4.4.2, **A** rétablit réseau à T+30 s.
- [ ] Attendu : `Player.IsInactive` repasse false → `DisconnectionTimerUI.Hide()` côté B → combat reprend.

#### TC-4.4.4 — Forfait après timeout
- [ ] **A** disconnect, attendre 60 s.
- [ ] Attendu : `OnDisconnectionTimeout` → `OnNetworkForfeit(GetLocalTeamId())` chez B → victoire B.
- [ ] Vérifier MMR/XP/Nymos crédités correctement.

#### TC-4.4.5 — Forfait pendant phase placement
- [ ] **A** master quitte pendant placement (avant que les 2 perso soient placés).
- [ ] Attendu : B retourne au Hub avec un message "Adversaire parti".
- [ ] Échec : B figé en attente du placement.

#### TC-4.4.6 — Reconnexion au tour 5 (gros écart d'état) [RISQUE-SYNC-004]
- [ ] **A** disconnect au tour 1, reconnect au tour 5 dans la fenêtre `PlayerTtl=60s`.
- [ ] Attendu : A reçoit l'état complet (HP, PA, PM, position, statuts, jauges) et reprend.
- [ ] Échec actuel : pas de mécanisme de resync, A rejoue les RPC depuis le début → état stale → divergence garantie.
- [ ] **Action** : implémenter un snapshot d'état (CustomProperty room ou RPC du master) au début de chaque tour.

#### TC-4.4.7 — `PlayerTtl=60s` long [P1-5]
- [ ] Vérifier qu'aucun comportement bloquant n'apparaît durant les 60 s d'attente côté B.
- [ ] **À discuter** : 60 s est généreux. Une valeur plus courte (10-15 s) avec un mécanisme de re-join plus solide pourrait être préférable.

#### TC-4.4.8 — `DisconnectionTimerUI` null silencieux [P2-6]
- [ ] Forcer `DisconnectionTimerUI = null` (test artificiel ou suppression du GameObject).
- [ ] **A** disconnect.
- [ ] Vérifier qu'un fallback (log + notif Système) avertit B.

### 4.5 Seed d'arène & placement [P0-7]

> **État 2026-05-08** : fix livré (cf. ROADMAP_NYMORA §"Fix P0-7"). Master pose désormais `DeterministicHash(roomName)` (FNV-1a, identique au seed CombatRng P0-1) sauf si `arenaConfig.seed >= 0`. Au timeout 10 s, fallback **déterministe** `Generate(DeterministicHash(roomName))` au lieu de `Random.Range` local → arène garantie identique sur les deux clients même si la CustomProperty Photon est perdue. Tests TC-4.5.1, TC-4.5.2, TC-4.5.6 à exécuter pour valider empiriquement (et confirmer la cohérence A/B des logs `Seed final={N} source=...`).

#### TC-4.5.1 — Sync seed Ranked1v1
- [ ] **A et B** rejoignent Ranked1v1 via matchmaking.
- [ ] **A** master génère seed via `DeterministicHash(roomName)` (par défaut) ou `arenaConfig.seed` (si forcé inspector).
- [ ] **B** reçoit `arena_seed_<sceneName>` via Custom Property.
- [ ] Attendu : mêmes obstacles aux mêmes positions chez A et B.
- [ ] **CRITIQUE** : tester avec lag élevé / latence simulée pour forcer le timeout 10 s. Le fix P0-7 fait que B doit alors fallback sur `Generate(DeterministicHash(roomName))` → arène toujours identique à A. Vérifier le `Debug.LogWarning` "[ArenaGenerator] Timeout ... fallback déterministe ...".
- [ ] Échec (post-fix) : si l'arène diverge entre A et B même avec le fallback déterministe, vérifier que `DeterministicHash` est appelée avec exactement la même chaîne `room.Name` des deux côtés.

#### TC-4.5.2 — Logging seed final
- [ ] Vérifier le log `[ArenaGenerator] Seed final={N} source={MasterBroadcast|TimeoutFallback} room={N} master={B} key={K}` chez A et chez B.
- [ ] Comparer le seed `N` entre les deux clients : doit être identique.
- [ ] **Action** : si différent → diagnostic clair (probable régression `DeterministicHash` ou room.Name désync).

#### TC-4.5.3 — Placement initial
- [ ] **A** place son perso en (3,4), **B** place en (8,4).
- [ ] Vérifier que les deux placements apparaissent chez A et chez B.
- [ ] Vérifier validation : zones spawn respectées (master rejette si hors zone).

#### TC-4.5.4 — Placement simultané
- [ ] **A et B** cliquent leur case au même instant.
- [ ] Attendu : les deux RPC `RpcMasterValidatePlacement` arrivent au master, validés un par un, broadcast.
- [ ] Vérifier que les deux placements sont visibles partout.

#### TC-4.5.5 — Placement sur case occupée
- [ ] Forcer **B** à proposer une case déjà occupée par A.
- [ ] Attendu : master rejette, B affiche un message d'erreur.

#### TC-4.5.6 — Hash room name déterministe
- [ ] Vérifier que `DeterministicHash(roomName)` retourne la même valeur sur Win/Mac/Linux (pas de différence d'implémentation).
- [ ] **À tester** : `string.GetHashCode()` n'est PAS déterministe entre processus en .NET Core. Vérifier que `DeterministicHash` est custom (FNV ou autre).

### 4.6 MMR / XP / Nymos [P1-4]

#### TC-4.6.1 — Publication MMR avant combat
- [ ] **A** : MMR 1500. Lancer Ranked1v1.
- [ ] Vérifier `A.CustomProperties["mmr"] == 1500` côté A et côté B avant le 1er tour.

#### TC-4.6.2 — Lecture MMR adverse [P1-4]
- [ ] Forcer un cas où `A.CustomProperties["mmr"]` n'est pas encore propagé au moment où **B** appelle `ReadOpponentMMRFromPhoton`.
- [ ] Attendu : log warning + fallback.
- [ ] Échec actuel : retourne silencieusement 1000 → calcul Elo faux.
- [ ] **Action** : ajouter timeout d'attente avec retry, ou rejeter le calcul si valeur indisponible.

#### TC-4.6.3 — XP attribué local seulement
- [ ] **A** gagne. Vérifier XP +50 (+ bonus durée) chez A.
- [ ] Vérifier XP +15 (défaite) ou +5 (forfait) chez B.
- [ ] Vérifier que personne n'a +0 (oubli) ou +65 (double).

#### TC-4.6.4 — Décès simultané = égalité [P1-10]
- [ ] **A et B** se tuent au même tour avec le même sort à distance.
- [ ] Attendu : `OnCombatEnd(-1)` (égalité) chez A et chez B.
- [ ] Vérifier que MMR n'est pas modifié (pas de gain ni perte).
- [ ] Échec : A se déclare gagnant et crédite +20 MMR, B aussi → les deux gagnent à tort.
- [ ] **Action** : la victoire doit être déterminée par le master uniquement et broadcast via RPC.

#### TC-4.6.5 — Forfait Nymo
- [ ] Le forfaiteur reçoit +5 Ñ, l'adversaire reçoit le gain victoire normal.
- [ ] Cas Training : aucun changement de Nymos.

#### TC-4.6.6 — Achievements bonus
- [ ] Débloquer un achievement Phase 5.3 → vérifier log `[AchievementRewardListener] +N Ñ` + solde mis à jour.

#### TC-4.6.7 — Mode Training silence total
- [ ] Lancer Training, vérifier console silencieuse côté `[Phase5.1]` `[Phase5.2]` `[Phase5.3]` `[Phase5.4]`.

### 4.7 Tours, timer, EndTurn [P1-6, P2-8]

#### TC-4.7.1 — EndTurn idempotent
- [ ] Spam clic 5x sur EndTurn.
- [ ] Attendu : un seul `EndTurn` exécuté (`turnActive = false` immédiat).

#### TC-4.7.2 — Timer expire en plein cast [P2-8]
- [ ] Timer du tour à 0.5 s. Joueur lance un sort à animation 1.5 s.
- [ ] Attendu : le sort se résout complètement avant que le tour ne change.
- [ ] Échec : EndTurn déclenché par timeout pendant la coroutine cast → ressources et dégâts dans le mauvais ordre.

#### TC-4.7.3 — EndTurn manuel pendant cast
- [ ] Joueur lance un sort, puis clique EndTurn pendant l'animation.
- [ ] Attendu : EndTurn refusé (sort en cours).

#### TC-4.7.4 — Cooldown decrement [P1-6]
- [ ] Sort A cooldown 2. Lancer au tour T0.
- [ ] Au T1 : cooldown 1, sort indisponible.
- [ ] Au T2 : cooldown 0, sort disponible.
- [ ] Vérifier que la disponibilité est identique chez A et chez B.

#### TC-4.7.5 — Cooldown lag réseau
- [ ] Simuler un lag de 500 ms sur le `RpcApplyEndTurn`.
- [ ] Vérifier que cooldown converge même si OnTurnStart arrive en retard.

### 4.8 Dégâts & checksum [P1-7]

#### TC-4.8.1 — Comparer dégâts par sort
- [ ] Lancer 20 sorts différents.
- [ ] Pour chaque sort, comparer les dégâts affichés en FloatingDamage chez A et chez B.
- [ ] Attendu : tous identiques.

#### TC-4.8.2 — Sort AoE multi-cibles ordre
- [ ] Sort AoE qui touche 3 cibles (impossible aujourd'hui, à tester quand Colossar livré).
- [ ] Vérifier ordre d'application déterministe (`AoECalculator.GetAffectedCells` retourne les cells dans le même ordre).

#### TC-4.8.3 — `FirstDamageLineProcessed`
- [ ] Tester un sort multi-cibles avec un caster sous `ReducedAttack`.
- [ ] Attendu : réduction appliquée à la 1ère ligne uniquement.
- [ ] Comparer chez A et chez B.

#### TC-4.8.4 — Conditions positionnelles (`FromBehind`, etc.)
- [ ] Forcer un cas où la position de l'attaquant diverge légèrement chez A et chez B (à cause d'un autre bug).
- [ ] Attendu : aucun (avec sync correcte).
- [ ] Échec : "FromBehind" déclenché chez A pas chez B.

#### TC-4.8.5 — Implémenter un checksum tour par tour [P1-7]
- [ ] Action recommandée : ajouter une routine de fin de tour qui hash `(HP_team1, HP_team2, PA_*, PM_*, gauge_*, statuts_*, position_*)` et broadcast via RPC.
- [ ] À l'arrivée du checksum chez l'autre client, comparer.
- [ ] Si différence → log d'erreur + dump complet d'état → on identifie tout de suite la divergence.

### 4.9 Décès simultané & fin de combat [P1-10]

#### TC-4.9.1 — Mort simultanée même action
- [ ] **A** lance sort qui tue B. Au même tour, **B** était déjà mort par Brûlure tick.
- [ ] Vérifier ordre OnDeath et `CheckVictoryCondition`.
- [ ] Attendu : un winner clair OU égalité (-1).

#### TC-4.9.2 — Mort simultanée par Thorns
- [ ] **A** attaque **B**. **B** a Thorns 100. **A** HP 50, Thorns inflige 100 → A meurt aussi.
- [ ] Vérifier que les deux clients voient le même résultat.

#### TC-4.9.3 — Décès pendant fin de combat
- [ ] Après OnCombatEnd, des `TakeDamage` retardés peuvent encore arriver via RPC.
- [ ] Vérifier que ces dégâts sont ignorés (`combatActive = false`).

#### TC-4.9.4 — Forfait pendant cast
- [ ] **A** lance sort (animation 1.2 s).
- [ ] **A** clique Abandonner après 0.3 s, confirme.
- [ ] Attendu : combat se termine, sort en cours est interrompu (pas de dégâts résiduels appliqués).
- [ ] Échec : sort se résout après le forfait → HP modifiés post-fin.

### 4.10 Edge cases combat avancés

#### TC-4.10.1 — 2 sorts cliqués rapidement
- [ ] Joueur a 20 PA. Sort A 8 PA, Sort B 8 PA.
- [ ] Cliquer A puis B en < 100 ms.
- [ ] Attendu : 1 sort lancé (le 2e refusé car preview occupée), ou les deux dans l'ordre.
- [ ] Vérifier que le résultat est identique chez A et chez B.

#### TC-4.10.2 — Sort dépend du nombre de cibles touchées
- [ ] À tester si un sort futur a une condition `IfNbTargets >= 2`.

#### TC-4.10.3 — Sort signature débloqué/perdu
- [ ] Atteindre Enragé, lancer sort signature, retomber Éveillé (consommation jauge).
- [ ] Vérifier que le sort signature est retiré du deck chez A et chez B.

#### TC-4.10.4 — Ressuscitation (pas implémenté V0)
- [ ] N/A pour l'instant.

#### TC-4.10.5 — Téléport / Push / Pull
- [ ] Vérifier que les déplacements forcés (sorts qui déplacent l'adversaire) sont synchronisés.
- [ ] Cas tordu : push qui sort de la grille → vérifier comportement.

---

## 5. TESTS — FEATURES NON-RÉSEAU

> Tests à exécuter en parallèle de la section 4 mais qui ne sont pas critiques côté multi-instance. Beaucoup sont déjà cochés dans `ROADMAP_NYMORA.md` mais regroupés ici par feature pour faciliter la régression.

### 5.1 MainMenu

- [ ] Boutons `Solo` (Training), `Multijoueur`, `Quitter` réagissent.
- [ ] Login panel : créer compte, se connecter, fallback compte invité.
- [ ] Vérifier que `AccountManager.CurrentAccount` est bien set après login.

### 5.2 Hub navigation

- [ ] Bouton **Profil** ouvre le modal (5 onglets : Vue / Stats / Succès / Cosmétiques / Clan).
- [ ] Bouton **Classement** ouvre le Leaderboard (7 onglets).
- [ ] Bouton **Boutique** : pas encore implémenté (Phase 5.11).
- [ ] Bouton **Paramètres** : `SettingsPanelUI`.
- [ ] Bouton **Deck** : `DeckBuilderUI`.
- [ ] Bouton **Arène** : modal arène (test ranked / training).
- [ ] Bouton **Recherche 1v1** : démarre matchmaking.

### 5.3 Modal Profil

- [ ] Onglet Vue : barre progression niveau classe préférée + 4 cards (MMR, Nymos, Succès, Clan).
- [ ] Onglet Stats : 5 lignes (matchs, V, D, ratio, forfaits) ou message si compte neuf.
- [ ] Onglet Succès : 6 achievements pastille verte/grise + progression.
- [ ] Onglet Cosmétiques : 3 sous-onglets (Titres / Auras / Damage Text) + bouton Équiper.
- [ ] Onglet Clan : panneau création OU panneau vue selon état.
- [ ] Live refresh : laisser ouvert pendant un changement (XP, MMR, Nymos, achievement, cosmétique) → onglet actif se rafraîchit.
- [ ] Pas de NRE sur les anciens sous-modaux (cf. refonte 5 onglets).

### 5.4 Carrousel de classes

- [ ] Navigation 3 classes (Soulrender / Ghostra / Necram) + Nightseer + Colossar (V0 vide).
- [ ] Sort signature affiché.
- [ ] Paliers du passif lisibles avec mention "Débloque la carte signature".
- [ ] Animation IDLE par classe + flèches rotation 4 directions.
- [ ] Spam flèches → pas de tween leak.
- [ ] EventSystem créé auto si absent.

### 5.5 DeckBuilder

- [ ] Ouverture via bouton Deck.
- [ ] Création d'un deck (nommage + 6 sorts max).
- [ ] 7e clic ignoré sans crash.
- [ ] Limite 5 decks/classe (tester en créer 6).
- [ ] Charger / Modifier / Sauvegarder / Supprimer.
- [ ] Isolation par classe (decks Soulrender invisibles depuis Ghostra).
- [ ] Persistance redémarrage Unity.
- [ ] Scroll molette zone droite OK.
- [ ] Tooltips hover 1s.
- [ ] **À tester** : sync online du deck custom en ParrelSync (P1, dette technique mentionnée 4.5.4).

### 5.6 Combat features (mode Training)

- [ ] CharacterCircle visible avec couleur de classe.
- [ ] Transition Base → Éveillé (pulse) → Enragé (large + particules).
- [ ] Bouton Abandonner + popup confirmation.
- [ ] Menu difficulté IA (Facile / Intermédiaire / Expert) auto-spawn.
- [ ] IA Expert pilote son passif (Necram Apply→Consume, Soulrender Brûlure, Ghostra dorsal).
- [ ] **À valider** : 9 `.asset AIDeckConfig` créés manuellement, sinon fallback `GetAllOwnedSpells()`.

### 5.7 PostMatchScreen (Phase 6, validée)

- [ ] Ranked1v1 : écran post-combat synchro côté gagnant et perdant.
- [ ] MMR animé (lerp 1.2 s) + delta coloré.
- [ ] XP + niveau + barre progression + level-up.
- [ ] Rang affiché, promotion mise en avant.
- [ ] Meilleur tour via `CombatStatsTracker`.
- [ ] Nymos affiché (Ranked uniquement).
- [ ] Forfait : header "VICTOIRE (forfait adverse)" / "DÉFAITE (abandon)".
- [ ] Égalité : header gris.
- [ ] Bouton Retour Hub fonctionnel (`LeaveRoom + LoadScene Hub`).
- [ ] Bouton Rejouer : Training reload direct, Ranked1v1 V0 = retour Hub.
- [ ] Mode Training : MMR/XP/Rang en gris italique "mode hors classement".
- [ ] **Reste V1** : rematch automatique en Ranked1v1, animation rank-up plus visible.

### 5.8 Phase 5.4 — Nymo

- [ ] Match Ranked → badge Hub Nymos affiche nouveau solde + log `[Phase5.4]`.
- [ ] Bonus durée : 10 tours → +30 base + 10 bonus = 40 (V) ou 20 (D).
- [ ] Forfait : 5 (forfaiteur), gain V normal (adversaire).
- [ ] Bonus achievements : log `[AchievementRewardListener]`.
- [ ] Mode Training silencieux.
- [ ] Persistance redémarrage Unity.
- [ ] Badge Hub positionnement (sous badge MMR, gap 8 px).
- [ ] Live refresh modal Profil.
- [ ] **À retuner après 5.11** : équilibrage gain/match.

### 5.9 Phase 5.5 — Clan

- [ ] Modal Profil → ligne Clan → sous-modal création.
- [ ] Saisir nom 3-24 + tag 2-5 alphanumérique → succès.
- [ ] Tag affiché `[TAG]` dans `HubPlayerLabel`.
- [ ] Section Profil : `[TAG] Nom — Lvl 1 ▶`.
- [ ] Inputs invalides → erreur dans le chat Hub.
- [ ] Bouton Quitter le clan rouge.
- [ ] Persistance.
- [ ] `AddXPToClan(500)` console → "niveau 2".

### 5.10 Phase 5.6 — Cosmétiques

- [ ] Onglet Titres : 6 titres, "Initié" équipé par défaut.
- [ ] Équiper "L'Inexorable" → italique 8pt sous le pseudo.
- [ ] Bascule Équiper / Équipé ✓.
- [ ] Onglet Auras : 5 couleurs, swatch 24×24. Équiper "Cramoisi" → CharacterCircle rouge en combat.
- [ ] Onglet Damage Text : 4 couleurs. Équiper "Cyan" → FloatingDamageText cyan.
- [ ] Refresh live.
- [ ] Persistance.
- [ ] `SpawnSignatureDamage` reste flash blanc → or → feu (override script).

### 5.11 Phase 5.7 — Chat (livré, partiellement validé en 5.8)

- [ ] Bulle Global au-dessus du joueur (Hub).
- [ ] Suppression ancien `HubHUD.BuildChatPanel`.
- [ ] Notifications HubHUD redirigées dans onglet Système.
- [ ] Suppression `CombatChatUI.cs` legacy + menu Editor.
- [ ] Panneau ChatUI flottant 5 onglets visibles.
- [ ] Onglet Global actif par défaut. Couleur dorée envoyeur, blanche receveur.
- [ ] Drag header. Resize poignée jaune. Collapse ▾. Opacité ⚙. Timestamps ◷.
- [ ] Badges unread.
- [ ] Historique input flèche haut/bas (cap 30).
- [ ] Pseudo cliquable → menu joueur (5.8).
- [ ] Onglet Système : rank-up, clan level-up, changement de clan.
- [ ] Combat ChatUI mode Fixed.
- [ ] Onglet Privé message placeholder si vide.
- [ ] Persistance position fenêtre PlayerPrefs.

### 5.12 Phase 5.8 — Menu joueur & Défis (livré 2026-05-08, validé)

- [x] (Re-tester en régression) Clic avatar distant → popup `PlayerContextMenu`.
- [x] Clic pseudo dans message Global → même popup.
- [x] Bouton Message privé → onglet Privé pseudo présélectionné.
- [x] Bouton Lancer un défi → `ChallengeSystem` + notif "Défi envoyé".
- [x] Receveur : `ChallengePopup` Accepter / Refuser + notifs symétriques.
- [x] Edge case "joueur introuvable".
- [x] Conflit clic-avatar / déplacement résolu via `HubInputState`.
- [x] Sender unique `Joueur#{ActorNumber}` quand non-loggué.
- [x] Onglet Global agrégé.
- [ ] **Reste V1** : launch effectif Ranked1v1 sur acceptation, blocage défi vers joueur in-combat.

### 5.13 Phase 5.9 — Leaderboard (livré 2026-05-08, non testé)

- Cf. § 3.4.

### 5.14 Phases en attente

- **Phase 3** : Nightseer + Colossar (sprites 0%, 0 sort, 0 animation).
- **Phase 5.10** : Paramètres avancés (audio, contrôles, langue).
- **Phase 5.11** : Boutique (achat cosmétiques avec Nymos).
- **Phase 5.12** : Tutoriel intégré.
- **Phase 7** : Audio (musique + SFX).
- **Phase 8** : Build & polish final.

---

## 6. DETTE TECHNIQUE & ACTIONS DE FOND

### 6.1 Dettes documentées dans ROADMAP_NYMORA

- [ ] `ReloadFromAccount()` non appelé après `LoginPanelUI` → DeckSaveManager + ClassProgressionManager + MMRManager + CosmeticManager + AchievementManager → décharger l'ancien compte au login.
- [ ] PlayerPrefs fallback partagé entre comptes (`nymora_decks_local`, `nymora_progression_local`) → migrer vers AccountManager.
- [ ] 9 `.asset AIDeckConfig` à créer manuellement.
- [ ] Frames idle Necram à régénérer.
- [ ] Icônes graphiques de rang (P3-1).
- [ ] Barre de progression XP visuelle (P3-2).

### 6.2 Dettes nouvelles identifiées par cet audit

- [x] **(P0-1)** ~~Implémenter un seed RNG global synchronisé en combat (`UnityEngine.Random.InitState(arenaSeed + roundNumber)` au début de chaque tour).~~ [FIXÉ 2026-05-08] — Implémentation Option C : `CombatRng` static (System.Random instance privée) seedé en début de match via `CombatInitializer.InitSequence` avec `DeterministicHash(roomName)` (idem ArenaGenerator) en réseau, `DateTime.UtcNow.Ticks` en Training. Sites refactorisés : `PassiveManager.cs:275,294,450` (Évasif/MasseCritique/Camouflage), `SpellResolver.cs:191` (Silence ban), `CombatInitializer.cs:541` (placement IA Training). Sites cosmétiques (FloatingDamage jitter, IA OpponentAI, PassivePool sélection, ArenaGenerator seed) intentionnellement non touchés.
- [x] **(P0-2)** ~~Broadcast jauge passif via Custom Property ou RPC après chaque modification.~~ [PARTIELLEMENT FIXÉ 2026-05-08] — Audit : la cause racine était l'aléatoire non-seedé qui faisait diverger les dégâts → les jauges Soulrender/Ghostra divergeaient en cascade. P0-1 ayant fixé le RNG (Option C), les jauges convergent maintenant tant que l'ordre RPC Photon est respecté (Reliable). Filet de sécurité ajouté en V0 : helper `LogGaugeMutation` (log structuré uniforme) + `GetGaugeChecksum()` + RPC `RpcVerifyPassiveGauges` broadcasté par master après `RpcApplyEndTurn` → log d'erreur si divergence (pas de re-sync auto). Necram dépend partiellement de P0-3 (statuts Venin), à revérifier après ce ticket. À durcir en Option B (master autoritatif sur la jauge) si playtest révèle une divergence résiduelle.
- [x] **(P0-3)** ~~Tous les effets de statut (Apply/Consume) doivent être appliqués via RPC `RpcApplyStatusEffect(slot, effectType, value, duration)` master-only.~~ [PARTIELLEMENT FIXÉ 2026-05-08] — Audit : tous les chemins (Apply via SpellResolver, auto-marque Toxine via PassiveManager, Tick/Expire dans ProcessTurn*Effects, Shield absorb/depleted dans TakeDamage, Consume Venin) sont déterministes via P0-1 (RNG seedé) + ordre RPC Photon Reliable + structure `List<StatusEffect>` (pas Dictionary). Filet posé en V0 : helper `LogStatusMutation(action, type, value, duration, src)` centralisé dans `TacticalCharacter` (action ∈ {Apply, Stack, Remove, Tick, Expire, Absorb, Consume, Cleanse}), `GetStatusChecksum()` trié déterministe (type→value→duration), RPC `RpcVerifyPassiveGauges` renommé en `RpcVerifyCombatState` avec payload étendu (gauge0, gauge1, status0, status1) broadcasté par master après chaque `RpcApplyEndTurn`. Pas de re-sync auto (logging only) — surfacer le bug, pas le masquer. À durcir en Option B (RPC master-only sur chaque Apply/Consume) si playtest révèle divergence résiduelle.
- [x] **(P0-4)** ~~Remplacer `Destroy(_myPlayer)` par `PhotonNetwork.Destroy(_myPlayer)` à `HubNetworkSpawner.cs:68`.~~ [FIXÉ 2026-05-08] — Branches `OnSceneLoaded` unifiées en une logique unique : si `_myPlayer != null` ET `IsConnected` ET `InRoom` ET `IsMine` → `PhotonNetwork.Destroy(_myPlayer)` (broadcast à l'adversaire) ; sinon fallback `Destroy()` local. Ajout du check `InRoom` (préalablement absent) pour éviter une exception Photon si on est dans la fenêtre déconnecté/transition. Sites adjacents (`OnDestroy`, `DestroyPlayerBeforeLeave`, `OnLeftRoom`) déjà corrects, non touchés.
- [x] **(P0-5)** ~~`GetLocalTeamId()` doit être figé en début de combat, ne pas changer sur master switch.~~ [FIXÉ 2026-05-08] — Implémentation Option A : champ `_localTeamId` figé une seule fois via `OracleCombatNetBridge.FreezeLocalTeamForMatch()` (appelée par `CombatInitializer` après `WaitUntil(arenaGenerator.IsArenaReady)`). Mapping ActorNumber↔slot également figé via `_slot0ActorNumber`/`_slot1ActorNumber` pour rester cohérent dans `SenderMayControlSlot` et `RpcRequestForfeit` post-master-switch. `OnMasterClientSwitched` log explicite "Team locale figée préservée = N" sans mutation. Sites de team migrés : `GetLocalTeamId`, `GetLocalControlledCharacter`, `SenderMayControlSlot`, `RpcRequestForfeit`, `CombatInitializer.RunPlacement` l. 522, `CombatInitializer.OnCellClickedDuringPlacement` l. 622. Sites d'autorité (RpcMasterValidate*, TrySubmit* routage, broadcast checksum) intentionnellement laissés dynamiques pour que le nouveau master prenne le relais.
- [x] **(P0-6)** ~~Activer `AutomaticallySyncScene = true` en propriété de room avant `LoadLevel`, pas seulement en local.~~ [FIXÉ 2026-05-08] — Implémentation Option A : `PhotonNetwork.AutomaticallySyncScene = true` set en permanence dans `OracleNetworkHub.OnConnectedToMaster` (idempotent, log unique au premier set, rejoué automatiquement à chaque reconnexion). Toggles supprimés de `HubMatchmaker.StartSearch1v1` (race source) et `HubMatchmaker.CancelSearch` (toggle off recréait la race). Le champ inspector `automaticallySyncScene` est conservé en mode legacy pour `Awake` initial avant connexion mais n'a plus aucun effet en flow nominal. Aucun side-effect : ni HUB_GLOBAL ni le retour Hub n'invoquent `PhotonNetwork.LoadLevel` (`SceneManager.LoadScene` local pour le retour). Site legacy `OracleNetworkHub.OnJoinedRoom` ligne 152 (Boot_Network) inchangé : son guard `automaticallySyncScene` (champ inspector) le maintient dormant.
- [x] **(P0-7)** ~~Si timeout seed arène, ne PAS fallback `Generate()` random — bloquer la scène avec message d'erreur et forcer le retour Hub.~~ [FIXÉ 2026-05-08] — Implémentation Option C (alternative à la stratégie initiale "bloquer + retour Hub" jugée trop agressive en V0) : fallback déterministe via `CombatInitializer.DeterministicHash(roomName)` (FNV-1a, idem seed CombatRng P0-1) au lieu de `Random.Range` local. Le master pose désormais lui aussi `DeterministicHash(roomName)` (au lieu de `Random.Range`) sauf si `arenaConfig.seed >= 0` (override config pour tests reproductibles). Au timeout 10 s, le non-master appelle `Generate(DeterministicHash(roomName))` → identique au seed master sans dépendre de la propagation Photon. `Debug.LogError` rétrogradé en `Debug.LogWarning` (signal anormal mais pas catastrophique) + log seed final structuré `[ArenaGenerator] Seed final={N} source={MasterBroadcast|TimeoutFallback} room={N} master={B} key={K}` pour observabilité. `DeterministicHash` promue `internal static` dans `CombatInitializer` (réutilisable par ArenaGenerator même assembly). Mode Training (`synchronizeWithRoom = false`) intact (toujours `Random.Range` ou `arenaConfig.seed` en local, sans incidence solo).
- [x] **(P0-8)** ~~Idem P0-5.~~ [FIXÉ 2026-05-08] — Résolu par construction par le fix P0-5 : `OnPlayerLeftRoom` appelle désormais `OnNetworkForfeit(GetLocalTeamId())` avec une valeur figée stable post-master-switch. Le client survivant s'auto-déclare correctement winner de SA team d'origine, plus celle (faussement) attribuée par `IsMasterClient` dynamique post-bascule.
- [ ] **(P1-1)** Supprimer `RpcSetHubClassId` ; n'utiliser que CustomProperty `classId`.
- [ ] **(P1-2)** `await` confirmation des CustomProperties avant `SpawnPlayer`.
- [ ] **(P1-3)** Setter `AuthValues.UserId = AccountManager.CurrentAccount.id` avant `ConnectUsingSettings`.
- [ ] **(P1-4)** Attendre la propagation du MMR adverse avec timeout + log warning ; rejeter le calcul si absent.
- [ ] **(P1-5)** Réduire `inactivityPollInterval` à 0.5 s.
- [ ] **(P1-6)** Cooldowns décrémentés via RPC `RpcTickCooldowns(slot)` master-only à chaque OnTurnStart.
- [ ] **(P1-7)** Ajouter un checksum d'état tour par tour (HP/PA/PM/positions/jauges/statuts) avec broadcast et comparaison.
- [ ] **(P1-8)** Stabiliser `LocalUsername()` pour qu'il soit déterministe (NickName + ActorNumber comme suffixe stable).
- [ ] **(P1-9)** Throttler `PushAccountStatsToPhoton` à 1 appel / 200 ms et batcher les changements.
- [ ] **(P1-10)** Décès simultané : laisser le master décider du winner et broadcast via RPC, pas calcul local.

### 6.3 Améliorations recommandées (non bloquantes)

- [ ] Logger systématiquement les seed utilisés en combat (arène + RNG par tour).
- [ ] Ajouter un panneau debug interne (F2) qui affiche : seed, IsMasterClient, ActorNumber, état joueur, état adversaire, dernier RPC reçu.
- [ ] Implémenter un mode replay basé sur la liste des RPC pour rejouer un combat exactement.
- [ ] Migration potentielle vers Photon Fusion (autorité serveur native) si la couche de patches devient trop lourde.

---

## 7. PROTOCOLE DE VALIDATION FINAL AVANT REPRISE DU DÉVELOPPEMENT

> Avant de continuer Phase 3 (Nightseer/Colossar), Phase 5.10+ ou Phase 7 (Audio), exécuter ce bloc et cocher chaque ligne.

### 7.1 Bootstrap réseau

- [ ] TR-3.1.1 → TR-3.1.9 tous passés (sauf P3 différable).

### 7.2 Hub

- [ ] TR-3.2.1 → TR-3.2.10 tous passés.
- [ ] TR-3.3.1 → TR-3.3.10 tous passés.
- [ ] TR-3.4.1 → TR-3.4.8 tous passés.
- [ ] TR-3.5.1 → TR-3.5.7 tous passés (V0 acceptable, V1 différable).
- [ ] TR-3.6.1 → TR-3.6.5 tous passés.
- [ ] TR-3.7.1 → TR-3.7.5 tous passés.

### 7.3 Combat

- [ ] **TC-4.1.1 → TC-4.1.4 (P0-1)** TOUS passés.
- [ ] **TC-4.2.1 → TC-4.2.4 (P0-2)** TOUS passés.
- [ ] **TC-4.3.1 → TC-4.3.9 (P0-3)** TOUS passés.
- [ ] **TC-4.4.1 → TC-4.4.8 (P0-5, P0-8, P1-5)** TOUS passés.
- [ ] **TC-4.5.1 → TC-4.5.6 (P0-7)** TOUS passés.
- [ ] TC-4.6.1 → TC-4.6.7 tous passés.
- [ ] TC-4.7.1 → TC-4.7.5 tous passés.
- [ ] TC-4.8.1 → TC-4.8.5 tous passés.
- [ ] TC-4.9.1 → TC-4.9.4 tous passés.
- [ ] TC-4.10.1 → TC-4.10.5 tous passés (sauf items futurs).

### 7.4 Critère de sortie

> **Aucune divergence visible** sur 50 matchs ParrelSync consécutifs (Soulrender vs Ghostra vs Necram, mix de classes, durées variées de 5 à 25 tours, déconnexion volontaire et brutale, master volontairement quitté).

> **Aucun warning** Photon dans la console Unity hors ceux explicitement attendus.

> **Aucun NullReferenceException** quelle que soit la séquence d'actions.

---

## 8. JOURNAL DE TEST

> À remplir au fur et à mesure des sessions de test. Format suggéré :

```
[YYYY-MM-DD] — Session N — Tester : <nom>
Tests exécutés : TR-3.1.1, TR-3.2.5, TC-4.1.1
Bugs reproduits :
- TR-3.2.5 : confirmé, label affiche Soulrender mais animations Ghostra pendant 200ms après changement rapide. Logs joints.
- TC-4.1.1 : confirmé, 4 sorts différents bannis sur 10 essais.
Bugs non reproduits (faux positifs) : —
Bugs nouveaux découverts : —
Suite à donner : ouvrir tickets P0-1 et P1-1 pour fix immédiat.
```

---

**FIN DE LA ROADMAP TESTEUR.**
