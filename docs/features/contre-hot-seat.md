# Contre — reaction window for two players on one phone

Updated 2026-12-31, branch `agent/v2.2`. The first part says how the game works now. The last part, "History", is the record of September and October 2026.

**How it was checked:** until 2026-12-23 by reading the code and by compiling it. On 2026-12-28, after the merge of `agent/v2.1.3`, by automated tests run in batch mode: each of the 22 cards is played in a headless game with the real board, and the flows of `Game.unity` are played through the overlay and the picker (see "Automated tests"). Nothing was played by hand, in the editor or on a phone.

**Scope:** two humans, one phone. When the player whose turn it is does something, the other player gets a window if they hold a Contre card that can answer it. What a Contre card does to the other player is answered the same way, in the turn of either. The tutorial opens one window, the one of its script: the player puts L'Elfette down, and the opponent, played by the game, answers with Le cancer on the same screens (`TutoContreReactionPromptPresenter`: nobody to give the phone to, no touch is taken, no return screen). Every other trigger is refused there by the `accepts` filter that `GameSceneScope` gives to `ContreReactionWindowService`: a Contre card in the random hand of either side opens nothing.

## The flow

1. Something happens. Three things wait for the answer before they go on, through `AttackReactionGate`: a declared attack, a card about to be played, the end of the turn. Four others are offered once they happened, through `ContreTriggerRouter`: a fight whose defender was destroyed, the death of an invocation, life lost, an invocation put on the board by another card (special summon).
2. `ContreEligibility` keeps the Contre cards of the hand whose trigger matches (`ContreTriggerCatalog`) and that have something to act on. No such card: no window, the game goes on at once.
3. An opaque screen asks to pass the phone, unless the player asked already holds it, and says what is answered (attack, card played, special summon with the name of the invocation, death, life lost, last life points lost, invocation destroyed, Contre, end of turn): "Voir mes cartes" or "Passer".
4. The picker shows the cards that can be played. When the card leaves a choice, a second step shows the cards to choose from; "Retour" goes back. Kenavo ! has a third step, the card attacked, when there is more than one.
5. The other player may answer the Contre card with Claquement de doigts, Steelbook vide, Slime or Injonction du tribunal (a shiny card only). That answer can be answered in turn, to any depth, the players alternating (settled by the owner on 2026-12-30). The cards resolve from the last one played back to the first; a cancelled card does nothing. A played card leaves the hand while it waits, and so does the card of the hand chosen for it (the discard of Étouffé or Injonction, the invocation of Assist' !): they can be neither discarded nor played. The chosen card comes back to the hand when the Contre card does not act.
6. What happened under the window is offered in its turn, on the same screens: what the fight that opened it brought (death, life lost, fight won), and what the Contre card did to the other player (the same three, and a special summon).
7. The return screen gives the phone back ("Continuer"). A reaction of the player whose turn it is comes then, without a phone to pass, and the screen that ends it says "à toi de jouer" instead of asking for the phone.
8. After the last window, what was waiting (the attack, the card being played, the end of the turn) goes on, or stops. `ContreReactionWindowClosedEvent.IsAnotherNext` tells it to wait longer.

These screens do not take a tap in the first 0.4 s after they appear or change: the second tap of a double tap would land on the next screen. The message that says a card stays in the hand, opened by "Continuer", does the same.

### A card about to be played

The invocation, effect, equipment and field components announce the card through `ContrePlayDeclaration` once it can be put down (phase Choose, free slot, and the target or the side chosen), while it is still in the hand.

| Answer | What happens |
|---|---|
| None, or "Passer", or the Contre was itself cancelled | the card is put down and acts as before |
| Crotte de nez | same, after the loss of life |
| Le cancer, Clochette, Mauvaise traduction, Injonction, Slime | the card is not put down, does nothing, and does not count as played this turn |
| The phase, the turn or the game ended meanwhile | the card stays in the hand |
| The condition or the cost of an effect card or of an invocation can no longer be met (Feuille, once Claquement de doigts was the last card to discard; Dictateur Sympa, once no invocation of 3 stars is left) | the card stays in the hand, nothing is paid (since 2026-12-31). A message tells its player so after "Continuer", never under the return screen (`ContrePlayDeclaration.TellItStaysInTheHand`) |

`CardPlayedEvent` is published only for a card that was really put down. A card that cannot be put down is refused with its usual warning, and no window opens.

### Turn flow

- **One rule for the board touch and the next-phase button:** `GameLoop.RefreshTurnFlow` turns both off while a window is open, the overlay is up, the target selector is open or the defender chooses a protector (Patate, in an attack). Nothing else in `GameLoop` toggles them.
- **The cards that cannot stay leave last** (the authors, relayed by a fan forum): the end of a turn is Le triple dwa, then the end of Youtube Money and Filtre dégueulasse FMV, the departure of Papy Grenier, the question of Convocation au lycée and its answer, the return of an invocation held by Salut métalleux, and only then, for both boards, `ITurnService.SendAwayWhatCannotStay`.
- **The duel ends on an empty pile after the last window of the turn** (rule sheet, official FAQ 2018): `GameLoop.EndTheTurnOnceAnswered` asks `ITurnService.WinnerOnceThePileIsEmpty` once Le triple dwa and the questions of the end of the turn are over. A card that Steelbook vide puts back on that pile delays the end.
- **Android Back does nothing under the overlay:** the pause menu would open behind it.
- **Touch comes back with "Continuer":** `ContreReactionPromptPresenter` publishes `ContreHandoffEndedEvent` when it hides the overlay.
- **Who is offered a reaction:** `ContreTriggerRouter` offers what the active player does to the other one, in the Choose and Attack phases. What a Contre card does to the player who did not play it is offered to that player, whoever's turn it is and to any depth (settled by the owner on 2026-12-30/31). `ContreReactionWindowService` tells the two apart: while a window is open, the player it asks acts only through a Contre card.

| Path | What happens |
|---|---|
| Attack declared, reaction, not cancelled | window, return screen, then the damage, if the attacker is still on its board and the target (or the redirect target) on the other one; else the attack is spent without damage. When the invocation that came to take the attack has left (Le cancer), the attack goes on where it was declared: against the player after Canard-signal, nowhere after Assist' ! (the attacked invocation is back in the hand: the attack is spent) |
| Contre that hits the player whose turn it is (life, death, special summon), with a Contre card in their hand that fits | return screen, then their window; the attack, the card being played or the end of the turn waits for it |
| Kenavo ! on Patate, several invocations able to protect her | the phone goes to her player, who must choose ("Passer" is not there), then Kenavo ! resolves; a phase change meanwhile puts Kenavo ! back in the hand |
| Attack cancelled by Classe de Segpa | attack spent, then `NextRound`: Attack to End, with the end-of-turn offer |
| Life lost in a fight between invocations | `PlayerDamagedEvent` once per loss, as for a direct hit |
| Last life points lost, in an act of the opponent, by a player who has Sauvegarde effacée in hand (in their own turn: by a Contre card) | the window opens before the duel ends, and before the death of the same fight is offered (`IsLastChance`; `GameLoop.HandlePlayerDeath` waits for it and for the answers to the card). Life above 0 at the close: the duel goes on, and what waited is offered. Else the duel ends at once |
| Last life points lost, without Sauvegarde effacée | no window, even with Cependant ! in the hand; the duel ends at once |
| Life taken by Bolossage gratuit, Musique de Mega Drive or Torture Ninja | `PlayerDamagedEvent` once, for the life really lost; the window opens while the card is put down, and the card is on its board when the other player answers |
| Card killed in a fight | window for its owner if they are not playing; the fight finishes under the overlay, and what it brings (life lost, attack resolved) is offered when the window closes |
| The duel ends under a reaction screen | the screen leaves at once, the result is seen |
| Contre with no valid target | card kept in hand, window closed, warning on the board after "Continuer" |
| Contre answered by a Contre | overlay for the other player before the picker goes; passing resolves the cards that wait, the last one first; a cancelled card shows no "no effect" warning (since 2026-12-28) |
| Phase or turn change during a window or a chain | window closed, the triggers that waited are dropped, the cards that wait go back to the hands; a declared attack is dropped, the turn passes once |
| Turn passes when the window closes | the return screen names the player whose turn starts |
| Contre that takes the last life points | the game ends, in an attack or not; a card that was being played stays in the hand (since 2026-12-28: `CardPlacementService.CanPlace` refuses a card once a player has no life left) |
| Effect card that takes the last life points (Bolossage gratuit, Musique de Mega Drive, Torture Ninja) | as any loss of the last life points; without a card that saves, the game ends once the card is on its board (`GameLoop` listens to `CardPlayedEvent`) |
| Last life points paid in a choice window (7.5 to destroy a field card) | the game ends at the next card played or the next press on the next-phase button |

## The 22 cards

Every card was checked by comparing its text with the code, and since 2026-12-28 by a test named after it in `ContreCardsTests`, which plays it on its trigger and asserts the effect below (`EveryContreCardHasATestNamedAfterIt` fails when a card has none). None was played by hand.

| Card | Trigger | Effect as coded | Choice | Checked by |
|---|---|---|---|---|
| Canard-signal | attack declared | direct attack on an empty board: an invocation of the hand or the deck takes the attack; the deck is shuffled when the card comes from it | one invocation | reading, test |
| Assist' ! | attack declared | the attacked invocation goes back to its owner's hand, its equipment to the hand of the player it belongs to (the authors, relayed by a fan forum in 2017), the chosen one comes on the board and takes the attack | one invocation of the hand | reading, test |
| Classe de Segpa | attack declared | attack cancelled, attack phase over | no | reading, test |
| Hitbox buguée | attack declared | attack cancelled, the opponent loses the ATK of the attacker | no | reading, test |
| Revers du droit | attack declared | attack cancelled; the attacker receives an attack of twice its own ATK: destroyed when that is at least its DEF, and its player then loses the difference. It works on an invocation that no invocation can attack or destroy (Jean-Louis La Chaussette, Hypno-boobs): it is the effect of a Contre card. Turbo Cradozaure saves as usual (settled by the owner on 2026-12-30) | no | reading, test |
| Étouffé sous les jeux de merde | attack declared | a hand card is discarded, the attacker is destroyed, attack cancelled | the discard | reading, test |
| Salut métalleux | attack declared, with a free slot on the board of its player (settled by the owner on 2026-12-31) | attack cancelled; the attacker changes side until the end of the next turn of its new holder, who can attack with it. It keeps what it is by itself (the stars it earned or halved, what the effect cards of the turn did to them); the field card, the other invocations and the hand counted are those of its new side | no | reading, test |
| Kenavo ! | attack declared | one invocation makes a normal attack first. It must be allowed to attack: any block counts (Cicatrice maudite, Starlight Unicorn, Écran de fin nul, Maniabilité pourrie except for Mecha-Granolax), not the attacks already made. Its targets are those of a normal attack, the player included where the rules allow it. The suspended attack is cancelled only if its attacker leaves the board (settled by the owner on 2026-12-30). On Patate, her player chooses which invocation protects her (settled by the owner on 2026-12-30/31) | the fighter, then the target; the protector, by the other player | reading, test |
| Le cancer | card played (invocation); special summon by another card, a Contre card included, in the turn of either (settled by the owner on 2026-12-30/31) | the invocation being played, or just put on the board, goes to its owner's yellow bin | no | reading, test |
| Clochette de 10 grammes | card played (invocation with a bonus effect: one that acts when the card arrives or while it is on the board, even a drawback; a condition to invoke the card or to keep it on the board is not one, settled by the owner on 2026-12-30) | the invocation being played goes to its owner's yellow bin | no | reading, test |
| Crotte de nez | card played (any, once an invocation was summoned this turn or is being played) | the opponent loses 3 life per invocation put on their board this turn, special summons and the one being played included (official FAQ 2018); the card is played all the same | no | reading, test |
| Mauvaise traduction | card played (effect) | the effect card does not act and goes to the yellow bin | no | reading, test |
| Slime | card played (any); Contre played | the card does not act, stays in the hand (a Contre card goes back to it), and cannot be played before the next turn: "Poser la carte" shows a warning, a Contre card is not offered. Studio de scénaristes Canadien must then be destroyed five times again (official FAQ 2018) | no | reading, test |
| Injonction du tribunal | card played (shiny, any type); shiny Contre played | a hand card is discarded, the shiny card does not act and goes to the yellow bin | the discard, never the card its player is putting down | reading, test |
| Danse de la victoire | attack resolved, defender destroyed, attacker still on its board | that attacker attacks every other invocation of its board at the same time, with the ATK it has then: every fight is resolved even if it dies in one, and the player of that board loses the difference of each, as in a normal attack (settled by the owner on 2026-12-30) | no | reading, test |
| Écran de fin nul | attack resolved, defender destroyed, attacker still on its board | that attacker never attacks again in the duel, even after it left the board | no | reading, test |
| Repop | card died | the invocation that just died comes back on the board, if it is still in the yellow bin and a slot is free; in its player's own turn, it has no attack left if it had attacked | no | reading, test |
| Cependant ! | life lost, when some is left: it cannot be played on a hit that brings its player to 0 or below (changed by the owner on 2026-12-30) | twice the life just lost is added | no | reading, test |
| Sauvegarde effacée | life lost, the last life points included: the only card that can save the duel (changed by the owner on 2026-12-30) | the life just lost is given back; every card the opponent played this turn and still on a board goes to its owner's yellow bin, equipment first, the invocations that another card put on their board this turn included (settled by the owner on 2026-12-31) | no | reading, test |
| Claquement de doigts | Contre played | the answered Contre does not act and goes to the yellow bin | no | reading, test |
| Steelbook vide | Contre played | the answered Contre does not act and goes back to its owner's deck, which is shuffled | no | reading, test |
| Le triple dwa | end of any turn (settled by the owner on 2026-12-31): the other player is asked first, then the one whose turn ends | up to three of your invocations sent to the yellow bin this turn, and still in it, come back on the free slots | which ones, only when there are more than can come back | reading, test |

The life just lost is what the player really had: with 2 left, a hit of 5 costs 2.

Papy Grenier sent to the yellow bin by a Contre card still gives La Mort: the question is asked when the turn is over, as his text says ("Le tour fini"), not under the reaction screens (settled by the owner on 2026-12-30). Killed in a fight, he asks at once, as before.

**Blague interdite** (effect card) forbids all of them for one turn, to both players, and cannot be answered itself: from the moment it is put down until the turn ends no window opens, the end of that turn included, even if the card is destroyed meanwhile. `ContreEligibility` asks `IContreBoard.AreContreCardsForbidden`.

Cards move through `IContreBoard` (`ContreBoardAdapter` in the game), with the rules of the other cards: equipment off first, effects undone, the bin or the hand of the owner. A Turbo Cradozaure already in place saves an invocation from being destroyed. The deck is shown by title, so its order stays secret.

## Limits

- **One window at a time.** What happened while a window was open is offered when it closes, played or passed, if a card can then answer it. When a fight kills a card and costs life, the order is: card died, life lost, attack resolved. An effect that kills several invocations gives one window per death while a Repop is in the hand.
- **What a Contre card costs its own player is never offered:** the invocation discarded for Étouffé sous les jeux de merde or Injonction du tribunal, and the death and the life its player loses in the strike of Kenavo !, open no window. The texts of Repop, Cependant ! and Sauvegarde effacée ask for an act of the opponent.
- **Nothing more in the tutorial:** its window accepts the trigger of its script only.
- **Special summons.** An invocation put on the board by another card (Plume de phénix, Sheik Point, Le voisin, Cliché Raciste, Fourchette, Poignée de porte, and the Contre cards Repop, Canard-signal, Assist' ! and Le triple dwa) is offered to Le cancer only. It counts for Crotte de nez (official FAQ 2018) and for Sauvegarde effacée (settled by the owner on 2026-12-31). It has no bonus effect as long as it stays on a board (`InGameInvocationCard.HasBonusEffect`): only its conditions to stay, and the single turn of Papy Grenier, still apply. A change of side (Salut métalleux, an effect card that takes control) is not a summon, and gives no bonus effect back.
- **In your own turn you only answer a Contre card of the opponent**, never what else happens to you (your invocation that dies in its own attack). Le triple dwa is the exception: it is offered at the end of your own turn too, without passing the phone.
- **Life paid for an effect card** (`EffectCardScreen`) is a cost of the player who plays it, not damage: it offers neither Cependant ! nor Sauvegarde effacée.
- **Danse de la victoire with Sandrine.** When she is the victorious one, she takes with her only the allies that destroyed her.
## Open rule questions

The rule sheet and the card texts do not settle these. The current behaviour is the one written here.

1. **Canard-signal or Assist' ! answered by Le cancer:** does the attack go on? Today, it hits the player after Canard-signal, since nothing stands in its way any more, and is lost after Assist' !, since the invocation it aimed at is back in the hand.
2. **An invocation that has attacked, is destroyed, then comes back in the same turn by a special summon (Repop):** may it attack again in this turn? Today, no, whether its attack was cancelled or had hit; one that had not attacked yet may.

Settled by the owner on 2026-12-30/31:

- **Sauvegarde effacée:** a Turbo Cradozaure put down on an earlier turn saves its invocation.
- **Salut métalleux:** when the board of the owner is full at the end of the control, the invocation goes to the owner's hand.
- **Danse de la victoire:** when the invocation is beaten by several of its allies, its player loses each difference.
- **Le cancer, Cependant ! and Sauvegarde effacée in your own turn:** allowed, on what a Contre card of the opponent does (the invocation it puts on the board, the life it takes, the last life points included for Sauvegarde effacée). The same goes for the cards that answer a death or a fight won: Repop, Danse de la victoire, Écran de fin nul.

## Edge cases

The first five were listed as untested in September. None has been tested since; the state comes from reading the code.

| Case | State |
|---|---|
| The turn ends while a window is open | handled: the window closes, a held Contre stays in the hand, a declared attack is dropped, a card being played stays in the hand |
| The Contre kills a card | handled: the other player, when the card is theirs, may answer once the window closes (since 2026-12-31); its own player may not |
| The Contre is the last card of the hand | handled: an effect card that needs a card of that hand stays in the hand of its player (since 2026-12-31): the one that looks at the opponent's hand, or Feuille and Croisement des effluves when the last card to discard was the Contre |
| The scene is left with a window open | handled: the services of the scene stop listening, the gate included since 2026-12-23 |
| A Contre with no valid target closes the window | unchanged: the card goes back to the hand, and the player waits for the next trigger. To confirm in play |
| The Contre is discarded with the invocation that dies (Bloue touche) | handled (since 2026-12-31): the cards of one discard leave the hand together, so it is not offered. A Contre no longer in the hand is never played: its player passes |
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

Run on the merge of `agent/v2.1.3` into `agent/v2.2`, in batch mode (`jdg-unity-tests`). Whole suites: EditMode 2081 tests, 2073 passed, 0 failed, 8 skipped; PlayMode 391 of 391. These counts are from before the rulings of 2026-12-30 and 31, which changed and added tests.

| Tests | What they play |
|---|---|
| `ContreCardsTests` (EditMode) | each of the 22 cards on its trigger, in a headless game with the real services and `ContreBoardAdapter`; the chain; the last life points; a window closed by a change of phase or of turn; a Contre left without a target |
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
