# Contre — single-device hot-seat reaction window

Status: tests retrofitted; play session partly run (see Play session). Date: 2026-09-29. Branch: `Contre`.

Scope: 2 humans, 1 phone. After a trigger (card played, attack, damage, card death) the waiting player, if holding a Contre card, gets a reaction window (after-the-fact, no pre-resolution interrupt). Tutorial scene keeps the window disabled. A Contre with no valid target returns to hand.

## Criteria → test level
| # | Criterion | Level | Tests |
|---|---|---|---|
| C1-C4 | Window opens on triggers only if waiting player holds Contre; one window at a time; closes on resolve/phase/turn/Pass | Unit | `ContreReactionWindowServiceTests` (18: 13 pre-existing, +5 new: damage/attack/death triggers, reopen after Pass, active player's own Contre ignored) |
| C5 | Next-phase button hidden while open, restored to its **prior** state on close | Unit | `ContreWindowButtonGateTests` (5, new) |
| C6 | Contre only playable while window open; other cards blocked while open | Unit | `ContreCardPlayRulesTests` (8, new) |
| C7 | Répondre → picker → play request published | Play-mode presenter tests (14) + play session | done |
| C8 | Resolve by title; discard on success; no target → back to hand | Unit | `ContreCardResolutionServiceTests` (5; fizzle test updated) |
| C9 | All 22 asset titles map to an ability | Editor | `ContreCardAssetMappingTests` (3, new) |
| C10 | Tutorial: window disabled | Unit | `Disabled_NeverOpensWindow`; DI guard `GameSceneScope.cs:313-318` |
| C11 | Full loop in `Game.unity` | Play session | partly run (no attack/damage/death triggers, no fizzle, effects spot-check = Canard-signal only) |

## Changes
- Bug fixed (C5): `GameLoop` re-enabled the next-phase button unconditionally on window close. Now `ContreWindowButtonGate` (`JDG.Presentation/Presenters`) restores the prior state.
- Seam (C6): predicates extracted from `InGameMenuScript` into `ContreCardPlayRules` (behavior-preserving).
- Behavior change (C8, user decision): `ContreCardResolutionService` keeps a fizzled card in hand instead of discarding it. Unmapped card and exception paths still discard.

## Measurements (EditMode, Unity MCP)
- Before: 1473 total, 1470 pass, 0 fail, 3 skipped (AudioSystem needs Play).
- After: 1494 total (1489 measured full-suite + 5 window tests run individually, 18/18 pass), 0 fail, 3 skipped. Full suite not re-run after the last 5 tests.
- Coverage %: not measured (no coverage package run).

## Not run
- Play session in `Game.unity` (C7, C11): window per trigger, Pass, Répondre → picker → resolve, no-target warning, spot-check of ~5 effects.
- PlayMode suite, formatter/linter.

## Edge cases not yet tested
- Turn ends mid-window; Contre kills the attacker's card (re-trigger); last card in hand; scene reload unsubscribes.
- A fizzled Contre returns to hand but still publishes `ContreCardResolvedEvent`, which closes the window: the defender cannot retry until the next trigger. Confirm this UX in play.

## C7 presenter tests (added)
- `Assets/Tests/PlayMode/Controllers/ContreReactionPromptPresenterPlayTests.cs`: 6 tests (hidden at start, shown on open, hidden on close, Pass calls `Close()`, shown if already open, no throw after destroy). 176/176 pass in `JDG.PlayMode.Tests` (5 pre-existing Inconclusive: MonoBehaviourPlayTests need real PlayMode).
- Note: the PlayMode asmdef is Editor-only, so the runner lists it under EditMode and Unity never calls `Start()`; the test invokes `Start` by reflection. Added `UnityEngine.UI` + `Unity.TextMeshPro` refs to the asmdef.
- Not run: `ContreCardPickerPresenter` test, Game.unity scripted play session (C11).
- `Assets/Tests/PlayMode/Controllers/ContreCardPickerPresenterPlayTests.cs`: 8 tests (Show with/without Contre card, window closed, queries waiting player, choose publishes `ContreCardPlayRequestedEvent` for waiting player + hides, null card, no waiting player, Hide). 8/8 pass. Card-slot rendering (prefab instantiation, tap/long-press) not covered; needs the play session.

## Play session (2026-09-30, Unity MCP, _preload -> Game, seeded decks with Contre cards)
- CardPlayed trigger: window opens for Player2 (holds Contre), banner shown.
- Répondre: picker shows 2 slots. Choosing Canard-signal: invocation moved hand -> field, Contre -> graveyard, window closes.
- Pass closes window; next trigger reopens it.
- **Bug found + fixed:** `GameLoop.nextPhaseButton` was unassigned in `Game.unity` (fileID 0), so `ContreWindowButtonGate` and `CardSelectorPresenter` were no-ops. Assigned `NextActionButton`; re-verified: hidden while open, restored after Pass.
- Note: `Game.unity` GameLoop GO also carries one pre-existing "Missing script" component (guid e5133ba8...). Left untouched.
- Still not run: attack/damage/death triggers live, fizzle-return live (unit-tested), other ~4 effects, mid-window turn end.

## Full EditMode suite (2026-09-30)
1508 total: 1505 passed, 0 failed, 3 skipped (AudioService, need Play Mode); 5 PlayMode-only tests report Inconclusive (pre-existing).

## Trigger-based timing + hot-seat handoff (2026-10-02)
Problem: Canard-signal never offered on a direct attack; window opened on any card play while the attacker's hand was visible.
- **Timing:** each Contre has one trigger (`ContreTriggerCatalog`): AttackDeclared (before damage, via `AttackReactionGate` in `GameLoop.DeclareAttack`), CardPlayed, AttackResolved, CardDied, PlayerDamaged (now published for direct hits), ContrePlayed (chain), EndOfTurn (`DeclareEndOfTurn`, Triple dwa). Window opens only if a held card matches the trigger and `CanActivate`.
- **Pending action seam:** `IContrePendingAction` (Cancel / Redirect / EndPhase) so attack Contres act on the declared attack, not "first invocation".
- **Chain (depth 1):** Claquement de doigts (held Contre -> graveyard) / Steelbook vide (held Contre -> deck) cancel the opponent's Contre. Counter player passing resolves the held card normally.
- **Handoff:** `ContreReactionPromptPresenter` builds an opaque runtime overlay (sortingOrder 500): "Joueur X : une réaction est possible. Passe-lui le téléphone." [Voir mes cartes] [Passer]. No card shown before "Voir". Picker (sortingOrder 600) lists `EligibleCards` only, Retour returns to the overlay. On close: "Rends le téléphone au Joueur Y" [Continuer]. `RoundDisplayPresenter` no longer reveals the hand button on open.
- **Tests:** `ContreChainTests` (6), `AttackReactionGateTests` (+2 end-of-turn), picker/prompt PlayMode tests rewritten (picker +2, prompt 6). Full EditMode: 1564 total, 1561 passed, 0 failed, 3 skipped (AudioService). `JDG.PlayMode.Tests` 185/185.
- **Partly run (2026-10-02, MCP):** `_preload` → Play → TEST button → Game.unity loads with the test deck (DI scopes built, 0 console errors, P1 "Phase de pose", 30/30 life). Earlier NRE in `DeckToTest` was a too-early DI check, not a bug. Scripted card placement / attack not driven.
- **Not run:** live play session of the new flow (direct attack + Canard-signal, Salut métalleux, Mauvaise traduction, Claquement chain, Triple dwa, attacker hand hidden behind overlay) — needs manual/MCP play-test with the menu test deck. Runtime overlay layout unverified on device.

## Turn flow and overlay (2026-12-23)
Checked by compiling, by reading each path below in the code, and by measuring the layout in the editor. No test was written or run for these changes, and nothing was played on a device.

- **One rule for the board touch and the next-phase button:** `GameLoop.RefreshTurnFlow` turns both off while a window is open, the overlay is up, the target selector is open or the defender chooses a protector (Patate). Nothing else in `GameLoop` toggles them.
- **Touch comes back with "Continuer":** `ContreReactionPromptPresenter` publishes `ContreHandoffEndedEvent` when it hides the overlay.
- **Who is offered a reaction:** `ContreTriggerRouter` offers only to the player who is not playing, only in the Choose and Attack phases, and not when the loss ends the game.

| Path | What happens |
|---|---|
| Attack declared, reaction, not cancelled | window, return screen, then the damage, if the attacker is still on its board and the target (or the redirect target) on the other one; else the attack is spent without damage |
| Attack cancelled by Classe de Segpa | attack spent, then `NextRound`: Attack to End, with the end-of-turn offer |
| Life lost in a fight between invocations | `PlayerDamagedEvent` once per loss, as for a direct hit |
| Card killed in a fight | window for its owner if they are not playing; the fight finishes under the overlay |
| Contre with no valid target | card kept in hand, window closed, warning on the board after "Continuer" |
| Contre answered by a Contre | overlay for the other player before the picker goes; passing resolves the held card |
| Phase or turn change during a window or a chain | window closed, held card stays in hand; a declared attack is dropped, the turn passes once |
| Turn passes when the window closes | the return screen names the player whose turn starts |
| Contre that takes the last life points | the game ends, in an attack or not |

Only one window opens at a time: when a fight kills a card and costs life, the first trigger with a playable card wins (card died, then player damaged, then attack resolved).

Layout, in canvas units (2340 wide, scaled by the width, inside the safe area; cards 460x644, "Retour" 420x176):

| Screen | Canvas height | Card row | Overlay buttons |
|---|---|---|---|
| 1280x720, 1920x1080 | 1316 | 960 | 936x237 |
| 2340x1080 | 1080 | 724 | 936x194 |
| 2048x1536 | 1755 | 1399 | 936x316 |
| 2532x1170 with notch | 1023 (safe) | 667 | 832x184 |

Still to do by hand: a duel on a phone, and both screens on a small phone and a tablet.
Open rule question: may Cependant or Sauvegarde effacée save a player who reaches 0? Today the game ends.

## Board rules and attack-time cards (2026-12-23)
Checked by compiling and by reading the paths in the code. No test was written or run, and nothing was played.

- **Moves:** every ability moves cards through `IContreBoard` (`ContreBoardAdapter` in the game). It uses the rules of `EffectCardScreen`, `InvocationCardScreen` and `CombatService`: equipment off first, effects undone, the bin or the hand of the owner, Turbo Cradozaure.
- **Choice step:** an ability that implements `IContreChoiceAbility` lists its choices. With more than one, the picker shows them in the same panel after the Contre card is tapped; "Retour" goes back to the Contre cards. The deck is listed by title, so its order stays secret.

| Card | What it does on a declared attack |
|---|---|
| Canard-signal | direct attack on an empty board: an invocation chosen in the hand or the deck takes the attack; the deck is shuffled when the card comes from it |
| Assist' ! | the attacked invocation goes back to its owner's hand, the chosen one comes on the board and takes the attack |
| Classe de Segpa | attack cancelled, attack phase over |
| Hitbox buguée | attack cancelled, the opponent loses the ATK of the attacker |
| Revers du droit | attack cancelled, the opponent loses twice the ATK of the attacker |
| Étouffé sous les jeux de merde | the chosen hand card is discarded, the attacker is destroyed, attack cancelled |
| Salut métalleux | attack cancelled; with a free slot the attacker changes side until the end of the next turn of its new holder, who can attack with it |
| Kenavo ! | the chosen invocation fights the attacker first, life lost as in an attack; the attack is cancelled only if the attacker dies |

Open rule questions:
- Revers du droit: does "lui est renvoyée" mean the invocation instead of the player? Today the player loses the life.
- Salut métalleux: where does the invocation go when its owner's board is full at the end of the control? Today, the owner's hand.
- Kenavo !: may an invocation that a card forbids to attack (Cicatrice maudite, Starlight Unicorn) strike? Today it may.
