# Contre — reaction window for two players on one phone

Updated 2026-12-30, branch `agent/v2.2`. The first part says how the game works now. The last part, "History", is the record of September and October 2026.

**How it was checked:** until 2026-12-23 by reading the code and by compiling it. On 2026-12-28, after the merge of `agent/v2.1.3`, by automated tests run in batch mode: each of the 22 cards is played in a headless game with the real board, and the flows of `Game.unity` are played through the overlay and the picker (see "Automated tests"). Nothing was played by hand, in the editor or on a phone.

**Scope:** two humans, one phone. When the player whose turn it is does something, the other player gets a window if they hold a Contre card that can answer it. The tutorial opens one window, the one of its script: the player puts L'Elfette down, and the opponent, played by the game, answers with Le cancer on the same screens (`TutoContreReactionPromptPresenter`: nobody to give the phone to, no touch is taken, no return screen). Every other trigger is refused there by the `accepts` filter that `GameSceneScope` gives to `ContreReactionWindowService`: a Contre card in the random hand of either side opens nothing.

## The flow

1. Something happens. Three things wait for the answer before they go on, through `AttackReactionGate`: a declared attack, a card about to be played, the end of the turn. Three others are offered once they happened, through `ContreTriggerRouter`: a fight whose defender was destroyed, the death of an invocation, life lost.
2. `ContreEligibility` keeps the Contre cards of the hand whose trigger matches (`ContreTriggerCatalog`) and that have something to act on. No such card: no window, the game goes on at once.
3. An opaque screen asks to pass the phone and says what is answered (attack, card played, death, life lost, invocation destroyed, Contre, end of turn): "Voir mes cartes" or "Passer".
4. The picker shows the cards that can be played. When the card leaves a choice, a second step shows the cards to choose from; "Retour" goes back.
5. The other player may answer the Contre card with Claquement de doigts or Steelbook vide.
6. What happened under the window (death, life lost, fight won) is offered in its turn, on the same screen.
7. The return screen gives the phone back ("Continuer"), and what was waiting goes on, or stops.

These screens do not take a tap in the first 0.4 s after they appear or change: the second tap of a double tap would land on the next screen.

### A card about to be played

The invocation, effect, equipment and field components announce the card through `ContrePlayDeclaration` once it can be put down (phase Choose, free slot, and the target or the side chosen), while it is still in the hand.

| Answer | What happens |
|---|---|
| None, or "Passer", or the Contre was itself cancelled | the card is put down and acts as before |
| Crotte de nez | same, after the loss of life |
| Le cancer, Clochette, Mauvaise traduction, Injonction, Slime | the card is not put down, does nothing, and does not count as played this turn |
| The phase, the turn or the game ended meanwhile | the card stays in the hand |

`CardPlayedEvent` is published only for a card that was really put down. A card that cannot be put down is refused with its usual warning, and no window opens.

### Turn flow

- **One rule for the board touch and the next-phase button:** `GameLoop.RefreshTurnFlow` turns both off while a window is open, the overlay is up, the target selector is open or the defender chooses a protector (Patate). Nothing else in `GameLoop` toggles them.
- **Android Back does nothing under the overlay:** the pause menu would open behind it.
- **Touch comes back with "Continuer":** `ContreReactionPromptPresenter` publishes `ContreHandoffEndedEvent` when it hides the overlay.
- **Who is offered a reaction:** `ContreTriggerRouter` offers only to the player who is not playing, only in the Choose and Attack phases, and not when the loss ends the game.

| Path | What happens |
|---|---|
| Attack declared, reaction, not cancelled | window, return screen, then the damage, if the attacker is still on its board and the target (or the redirect target) on the other one; else the attack is spent without damage |
| Attack cancelled by Classe de Segpa | attack spent, then `NextRound`: Attack to End, with the end-of-turn offer |
| Life lost in a fight between invocations | `PlayerDamagedEvent` once per loss, as for a direct hit |
| Life taken by Bolossage gratuit, Musique de Mega Drive or Torture Ninja | `PlayerDamagedEvent` once, for the life really lost; the window opens while the card is put down, and the card is on its board when the other player answers |
| Card killed in a fight | window for its owner if they are not playing; the fight finishes under the overlay, and what it brings (life lost, attack resolved) is offered when the window closes |
| The duel ends under a reaction screen | the screen leaves at once, the result is seen |
| Contre with no valid target | card kept in hand, window closed, warning on the board after "Continuer" |
| Contre answered by a Contre | overlay for the other player before the picker goes; passing resolves the held card; a cancelled card shows no "no effect" warning (since 2026-12-28) |
| Phase or turn change during a window or a chain | window closed, the triggers that waited are dropped, held card stays in hand; a declared attack is dropped, the turn passes once |
| Turn passes when the window closes | the return screen names the player whose turn starts |
| Contre that takes the last life points | the game ends, in an attack or not; a card that was being played stays in the hand (since 2026-12-28: `CardPlacementService.CanPlace` refuses a card once a player has no life left) |
| Effect card that takes the last life points (Bolossage gratuit, Musique de Mega Drive, Torture Ninja) | no window; the game ends once the card is on its board (`GameLoop` listens to `CardPlayedEvent`) |
| Last life points paid in a choice window (7.5 to destroy a field card) | the game ends at the next card played or the next press on the next-phase button |

## The 22 cards

Every card was checked by comparing its text with the code, and since 2026-12-28 by a test named after it in `ContreCardsTests`, which plays it on its trigger and asserts the effect below (`EveryContreCardHasATestNamedAfterIt` fails when a card has none). None was played by hand.

| Card | Trigger | Effect as coded | Choice | Checked by |
|---|---|---|---|---|
| Canard-signal | attack declared | direct attack on an empty board: an invocation of the hand or the deck takes the attack; the deck is shuffled when the card comes from it | one invocation | reading, test |
| Assist' ! | attack declared | the attacked invocation goes back to its owner's hand, the chosen one comes on the board and takes the attack | one invocation of the hand | reading, test |
| Classe de Segpa | attack declared | attack cancelled, attack phase over | no | reading, test |
| Hitbox buguée | attack declared | attack cancelled, the opponent loses the ATK of the attacker | no | reading, test |
| Revers du droit | attack declared | attack cancelled, the opponent loses twice the ATK of the attacker | no | reading, test |
| Étouffé sous les jeux de merde | attack declared | a hand card is discarded, the attacker is destroyed, attack cancelled | the discard | reading, test |
| Salut métalleux | attack declared | attack cancelled; with a free slot the attacker changes side until the end of the next turn of its new holder, who can attack with it | no | reading, test |
| Kenavo ! | attack declared | one invocation, not one locked by Écran de fin nul, fights the attacker first, life lost as in an attack; the attack is cancelled only if the attacker dies | the fighter | reading, test |
| Le cancer | card played (invocation) | the invocation being played goes to its owner's yellow bin | no | reading, test |
| Clochette de 10 grammes | card played (invocation that has an ability) | the invocation being played goes to its owner's yellow bin | no | reading, test |
| Crotte de nez | card played (any, once an invocation was summoned this turn or is being played) | the opponent loses 3 life per invocation played this turn, the one being played included; the card is played all the same | no | reading, test |
| Mauvaise traduction | card played (effect) | the effect card does not act and goes to the yellow bin | no | reading, test |
| Slime | card played (any) | the card does not act, stays in the hand, and cannot be played before the next turn: "Poser la carte" shows a warning | no | reading, test |
| Injonction du tribunal | card played (shiny, any type) | a hand card is discarded, the shiny card does not act and goes to the yellow bin | the discard | reading, test |
| Danse de la victoire | attack resolved, defender destroyed, attacker still on its board | that attacker fights each other invocation of its board, in board order, until it dies; nobody loses life | no | reading, test |
| Écran de fin nul | attack resolved, defender destroyed, attacker still on its board | that attacker never attacks again in the duel, even after it left the board | no | reading, test |
| Repop | card died | the invocation that just died comes back on the board, if it is still in the yellow bin and a slot is free | no | reading, test |
| Cependant ! | life lost | twice the life just lost is added | no | reading, test |
| Sauvegarde effacée | life lost | the life just lost is given back; every card the opponent played this turn and still on a board goes to its owner's yellow bin, equipment first | no | reading, test |
| Claquement de doigts | Contre played | the answered Contre does not act and goes to the yellow bin | no | reading, test |
| Steelbook vide | Contre played | the answered Contre does not act and goes back to its owner's deck, which is shuffled | no | reading, test |
| Le triple dwa | end of the opponent's turn | up to three of your invocations sent to the yellow bin this turn, and still in it, come back on the free slots | which ones, only when there are more than can come back | reading, test |

Cards move through `IContreBoard` (`ContreBoardAdapter` in the game), with the rules of the other cards: equipment off first, effects undone, the bin or the hand of the owner. A Turbo Cradozaure already in place saves an invocation from being destroyed. The deck is shown by title, so its order stays secret.

## Limits

- **One window at a time.** What happened while a window was open is offered when it closes, played or passed, if a card can then answer it. When a fight kills a card and costs life, the order is: card died, life lost, attack resolved. An effect that kills several invocations gives one window per death while a Repop is in the hand.
- **What a Contre card does is never offered:** the invocation discarded for Étouffé sous les jeux de merde or Injonction du tribunal, and the death and the life lost in the strike of Kenavo !, open no window. The texts of Repop, Cependant ! and Sauvegarde effacée ask for an act of the opponent.
- **Special summons.** An invocation put on the board by another card opens no "card played" window, and does not count for Crotte de nez or Sauvegarde effacée.
- **The chain has depth 1.** Claquement de doigts and Steelbook vide cannot be answered.
- **Only the player who is not playing reacts**, in the Choose and Attack phases and at the end of the turn. Le triple dwa cannot be played at the end of your own turn.
- **Life paid for an effect card** (`EffectCardScreen`) is a cost of the player who plays it, not damage: it offers neither Cependant ! nor Sauvegarde effacée.
- **Danse de la victoire with Sandrine.** If the fight involves Sandrine and an invocation taken from the other player, the card Sandrine takes with her goes to the bin of the side it is on, not of its owner.

## Open rule questions

The rule sheet and the card texts do not settle these. The current behaviour is the one written here.

1. **Danse de la victoire:** do the fights between allies cost life? Today, no.
2. **Le cancer:** its text names special summons too. Should a special summon made by another card open a window? Today, no.
3. **Le triple dwa:** may it be played at the end of your own turn? Today, no.
4. **Clochette de 10 grammes:** does an ability that is only a drawback count as a "bonus effect"? Today, any ability counts.
5. **Sauvegarde effacée:** does a Turbo Cradozaure put down on an earlier turn save its invocation? Today, yes.
6. **Cependant ! and Sauvegarde effacée:** may they save a player who reaches 0? Today, the game ends.
7. **Revers du droit:** does "lui est renvoyée" mean the invocation instead of the player? Today, the player loses the life.
8. **Salut métalleux:** where does the invocation go when its owner's board is full at the end of the control? Today, the owner's hand.
9. **Kenavo !:** may an invocation that a card forbids to attack (Cicatrice maudite, Starlight Unicorn) strike? Today, yes, except one locked for the duel by Écran de fin nul.

## Edge cases

The first five were listed as untested in September. None has been tested since; the state comes from reading the code.

| Case | State |
|---|---|
| The turn ends while a window is open | handled: the window closes, a held Contre stays in the hand, a declared attack is dropped, a card being played stays in the hand |
| The Contre kills a card | handled: no second window, whoever owns the card |
| The Contre is the last card of the hand | handled: the effect card that looks at the opponent's hand stops there when that hand is now empty; before 2026-12-23 it would have asked for a card forever |
| The scene is left with a window open | handled: the services of the scene stop listening, the gate included since 2026-12-23 |
| A Contre with no valid target closes the window | unchanged: the card goes back to the hand, and the player waits for the next trigger. To confirm in play |
| The card that died left the yellow bin by itself (Jean-Marc Soul) | handled: Repop finds nothing and goes back to the hand |
| An attacker with two attacks gets Écran de fin nul | handled: the attack button of the open menu is turned off |

## Layout of the two screens

Measured in the editor.

Layout, in canvas units (2340 wide, scaled by the width, inside the safe area; cards 460x644, "Retour" 420x176):

| Screen | Canvas height | Card row | Overlay buttons |
|---|---|---|---|
| 1280x720, 1920x1080 | 1316 | 960 | 936x237 |
| 2340x1080 | 1080 | 724 | 936x194 |
| 2048x1536 | 1755 | 1399 | 936x316 |
| 2532x1170 with notch | 1023 (safe) | 667 | 832x184 |

## Still to do by hand

- A full duel on a phone with at least five different Contre cards.
- Both reaction screens on a small phone and on a tablet.

## Automated tests (2026-12-28)

Run on the merge of `agent/v2.1.3` into `agent/v2.2`, in batch mode (`jdg-unity-tests`). Whole suites: EditMode 2081 tests, 2073 passed, 0 failed, 8 skipped; PlayMode 391 of 391.

| Tests | What they play |
|---|---|
| `ContreCardsTests` (EditMode, 34) | each of the 22 cards on its trigger, in a headless game with the real services and `ContreBoardAdapter`; the chain; a window closed by a change of phase or of turn; a Contre left without a target |
| `ContreAbilityTests`, `ContreEligibilityTests`, `ContreIntegrationTests`, `ContreTriggerRouterTests` (EditMode) | the 28 tests that still described the game of October, rewritten for the rules above |
| `ContreReactionAcceptanceTests` (PlayMode, 19) | `Game.unity` through the overlay, the picker and the return screen: an attack declared (Classe de Segpa, "Passer", Canard-signal with "Retour"), life lost (Cependant !), life taken by an effect card and the last life taken by one, a card that died (Repop), the turn ending under a window, the end of a turn (Le triple dwa), Slime and Mauvaise traduction on a card being played, Claquement de doigts on Revers du droit with and without Patate, what is off under the overlay, two duels in a row |

The tests were themselves checked by changing the code and putting it back: every per-card test fails when the cards are made to do nothing, and six scene tests fail when `RefreshTurnFlow` holds nothing and a cancelled attack is carried out.

Two faults found by these tests and corrected the same day:

- a Contre cancelled by Claquement de doigts or Steelbook vide showed the warning "Ce contre n'a eu aucun effet", which also covered the choice of the protector (Patate);
- a card being played was put down after Crotte de nez had taken the last life points.

Not reached by a test:

- Repop after the death of Jean-Marc Soul is not offered (Jean-Marc Soul is back in the hand by then), so the warning of a Contre without target was only played in the headless game.
- The touch under the overlay is checked by the state of `InputManager`, not by a finger.
- The two screens on real devices and a duel by hand: see "Still to do by hand".

## History (2026-09-29 to 2026-10-02)

What follows describes the branch `Contre` at that time: its test counts, its play session and its line numbers are not the current ones. No longer true since 2026-12-23: the window opening after a card was played, the effects based on the "last" or the "strongest" card, and the picker listing the cards of the hand.

### Criteria → test level
| # | Criterion | Level | Tests |
|---|---|---|---|
| C1-C4 | Window opens on triggers only if waiting player holds Contre; one window at a time; closes on resolve/phase/turn/Pass | Unit | `ContreReactionWindowServiceTests` (18: 13 pre-existing, +5 new: damage/attack/death triggers, reopen after Pass, active player's own Contre ignored) |
| C5 | Next-phase button hidden while open, restored to its **prior** state on close | Unit | `ContreWindowButtonGateTests` (5, new) |
| C6 | Contre only playable while window open; other cards blocked while open | Unit | `ContreCardPlayRulesTests` (8, new) |
| C7 | Répondre → picker → play request published | Play-mode presenter tests (14) + play session | done |
| C8 | Resolve by title; discard on success; no target → back to hand | Unit | `ContreCardResolutionServiceTests` (5; fizzle test updated) |
| C9 | All 22 asset titles map to an ability | Editor | `ContreCardAssetMappingTests` (3, new) |
| C10 | Tutorial: only L'Elfette opens a window, answered by Le cancer without a touch | Unit, PlayMode | `OnlyTheAcceptedTrigger_OpensAWindow_AndNoAnswerToIt`, `test_Tutorial_LElfette_IsSentToTheYellowBinByLeCancer_WithoutATouch_ThenTheVideoOfTheContreCards` |
| C11 | Full loop in `Game.unity` | Play session | partly run (no attack/damage/death triggers, no fizzle, effects spot-check = Canard-signal only) |

### Changes
- Bug fixed (C5): `GameLoop` re-enabled the next-phase button unconditionally on window close. Now `ContreWindowButtonGate` (`JDG.Presentation/Presenters`) restores the prior state.
- Seam (C6): predicates extracted from `InGameMenuScript` into `ContreCardPlayRules` (behavior-preserving).
- Behavior change (C8, user decision): `ContreCardResolutionService` keeps a fizzled card in hand instead of discarding it. Unmapped card and exception paths still discard.

### Measurements (EditMode, Unity MCP)
- Before: 1473 total, 1470 pass, 0 fail, 3 skipped (AudioSystem needs Play).
- After: 1494 total (1489 measured full-suite + 5 window tests run individually, 18/18 pass), 0 fail, 3 skipped. Full suite not re-run after the last 5 tests.
- Coverage %: not measured (no coverage package run).

### Not run
- Play session in `Game.unity` (C7, C11): window per trigger, Pass, Répondre → picker → resolve, no-target warning, spot-check of ~5 effects.
- PlayMode suite, formatter/linter.

### Edge cases not yet tested
- Turn ends mid-window; Contre kills the attacker's card (re-trigger); last card in hand; scene reload unsubscribes.
- A fizzled Contre returns to hand but still publishes `ContreCardResolvedEvent`, which closes the window: the defender cannot retry until the next trigger. Confirm this UX in play.

### C7 presenter tests (added)
- `Assets/Tests/PlayMode/Controllers/ContreReactionPromptPresenterPlayTests.cs`: 6 tests (hidden at start, shown on open, hidden on close, Pass calls `Close()`, shown if already open, no throw after destroy). 176/176 pass in `JDG.PlayMode.Tests` (5 pre-existing Inconclusive: MonoBehaviourPlayTests need real PlayMode).
- Note: the PlayMode asmdef is Editor-only, so the runner lists it under EditMode and Unity never calls `Start()`; the test invokes `Start` by reflection. Added `UnityEngine.UI` + `Unity.TextMeshPro` refs to the asmdef.
- Not run: `ContreCardPickerPresenter` test, Game.unity scripted play session (C11).
- `Assets/Tests/PlayMode/Controllers/ContreCardPickerPresenterPlayTests.cs`: 8 tests (Show with/without Contre card, window closed, queries waiting player, choose publishes `ContreCardPlayRequestedEvent` for waiting player + hides, null card, no waiting player, Hide). 8/8 pass. Card-slot rendering (prefab instantiation, tap/long-press) not covered; needs the play session.

### Play session (2026-09-30, Unity MCP, _preload -> Game, seeded decks with Contre cards)
- CardPlayed trigger: window opens for Player2 (holds Contre), banner shown.
- Répondre: picker shows 2 slots. Choosing Canard-signal: invocation moved hand -> field, Contre -> graveyard, window closes.
- Pass closes window; next trigger reopens it.
- **Bug found + fixed:** `GameLoop.nextPhaseButton` was unassigned in `Game.unity` (fileID 0), so `ContreWindowButtonGate` and `CardSelectorPresenter` were no-ops. Assigned `NextActionButton`; re-verified: hidden while open, restored after Pass.
- Note: `Game.unity` GameLoop GO also carries one pre-existing "Missing script" component (guid e5133ba8...). Left untouched.
- Still not run: attack/damage/death triggers live, fizzle-return live (unit-tested), other ~4 effects, mid-window turn end.

### Full EditMode suite (2026-09-30)
1508 total: 1505 passed, 0 failed, 3 skipped (AudioService, need Play Mode); 5 PlayMode-only tests report Inconclusive (pre-existing).

### Trigger-based timing + hot-seat handoff (2026-10-02)
Problem: Canard-signal never offered on a direct attack; window opened on any card play while the attacker's hand was visible.
- **Timing:** each Contre has one trigger (`ContreTriggerCatalog`): AttackDeclared (before damage, via `AttackReactionGate` in `GameLoop.DeclareAttack`), CardPlayed, AttackResolved, CardDied, PlayerDamaged (now published for direct hits), ContrePlayed (chain), EndOfTurn (`DeclareEndOfTurn`, Triple dwa). Window opens only if a held card matches the trigger and `CanActivate`.
- **Pending action seam:** `IContrePendingAction` (Cancel / Redirect / EndPhase) so attack Contres act on the declared attack, not "first invocation".
- **Chain (depth 1):** Claquement de doigts (held Contre -> graveyard) / Steelbook vide (held Contre -> deck) cancel the opponent's Contre. Counter player passing resolves the held card normally.
- **Handoff:** `ContreReactionPromptPresenter` builds an opaque runtime overlay (sortingOrder 500): "Joueur X : une réaction est possible. Passe-lui le téléphone." [Voir mes cartes] [Passer]. No card shown before "Voir". Picker (sortingOrder 600) lists `EligibleCards` only, Retour returns to the overlay. On close: "Rends le téléphone au Joueur Y" [Continuer]. `RoundDisplayPresenter` no longer reveals the hand button on open.
- **Tests:** `ContreChainTests` (6), `AttackReactionGateTests` (+2 end-of-turn), picker/prompt PlayMode tests rewritten (picker +2, prompt 6). Full EditMode: 1564 total, 1561 passed, 0 failed, 3 skipped (AudioService). `JDG.PlayMode.Tests` 185/185.
- **Partly run (2026-10-02, MCP):** `_preload` → Play → TEST button → Game.unity loads with the test deck (DI scopes built, 0 console errors, P1 "Phase de pose", 30/30 life). Earlier NRE in `DeckToTest` was a too-early DI check, not a bug. Scripted card placement / attack not driven.
- **Not run:** live play session of the new flow (direct attack + Canard-signal, Salut métalleux, Mauvaise traduction, Claquement chain, Triple dwa, attacker hand hidden behind overlay) — needs manual/MCP play-test with the menu test deck. Runtime overlay layout unverified on device.
