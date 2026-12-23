# Tutorial and the three old crash reports

Written 2026-12-23, branch `agent/v2.2`.

**How it was checked:** by reading the code and the data, by measuring the scenes in the Unity editor without Play Mode, and by compiling. No test was written or run, and nothing was played, in the editor or on a phone. Each verdict below comes from that reading. The replay on a phone is still to do (last section).

## Verdicts

| Report | Verdict | In short |
|---|---|---|
| A. Tutorial crash | **Fixed, by reading** for two ways to be stuck; the crash itself **cannot be reproduced** without a phone | a white panel hid the screen at the "famille Japon" line, and the video step waited forever when the video could not play |
| B. Crash on Back | **Cannot reproduce**, by reading | no path from the replayed card to Back; Back made safer |
| C. Detail that cannot be closed | **Reproduced by calculation, fixed** | "Retour" was hidden or out of the screen, depending on the phone |

The original words come from the Discord summary of 2026-07-19.

## Report A: tutorial crash

> "Tutorial crashes: the single most-reported bug, recurring across versions and devices: crash at the "famille Japon" explanation step, at the "Cliché Raciste" card/invocation step, and generally on Xiaomi devices. Still reported as broken as recently as 2026-01-06."

### What was found

1. **"Famille Japon" (line 26): a white screen.** The scenario asks for the picture `tuto1.png`. That file is in no commit of the repository, and the `TutoImage` object of the scene has no sprite, in release 2.1.1 as well. The step showed an opaque white panel of 2000 x 1000 units, above the dialogue box, until the next tap. A player can take it for a crash. *Fixed:* the panel stays hidden while it has no picture. The day a sprite is given to `TutoImage`, it shows again without a code change.
2. **The video (line 29): no way out.** Only the end of the video moved the dialogue on. A phone that cannot decode it stayed there forever. *Fixed:* an error of the player, or no end after the length of the video plus 5 seconds (14.6 seconds in all), moves the tutorial on. This fits the Xiaomi reports, but nothing proves it is their cause.
3. **The attack of Fisti on Cliché Raciste (line 32).** During their turn, the player could attack with Cliché Raciste (1 star) and lose it. The scripted attack then found no target. Release 2.1.1 used `First`, which throws there; the current code logs and goes on, but the text talks about a card that is gone. *Fixed:* only Tentacules can attack in the tutorial.

Checked and sound: 43 lines and 43 triggers; 29 sounds for 29 lines that have one, none missing; the video clip is assigned (1280 x 720, 9.6 seconds).

### The whole path

Player 1 is the scripted opponent, player 2 the person who plays.

| Lines | What moves the dialogue on | Who sends it | Cards needed |
|---|---|---|---|
| 0 to 12 | tap, or automatic | the player | 11: Fisti and Jean-Michel Bruitages, in the first five cards of player 1 |
| 13 | hand closed after a card was put down | `TutoInGameMenuScript.HideHand` | Cliché Raciste in the first cards of player 2; Tentacules at the bottom of the deck, brought by "OK" |
| 14 to 16 | next phase | `TutoPlayerGameLoop.NextRound` | none |
| 17 to 19 | next phase, lit once the attack is done | the same | Tentacules attacks Jean-Michel Bruitages (2.5 against 2.5: both leave) |
| 20 to 28 | tap, or automatic | the player | Le Pyro-Barbare, Fistiland, Merde magique en plastique rose, all in the first five cards of player 1 |
| 29 | end of the video | `VideoPlayerObserver` | none |
| 30 to 37 | tap, or automatic | the player | 32: Fisti and Cliché Raciste on the board |
| 38 | hand closed after the effect card | `TutoInGameMenuScript.HideHand` | Le Pyro-Barbare on the board; Musique de Mega Drive in the hand of player 2 |
| 39 to 42 | tap, or automatic, then back to the menu | the player | none |

By reading, every line has a sender that can be reached, up to the last one. Every card name of the scenario is the title of a card of the tutorial decks.

After the merge of the Contre cards, `ContreFunctions` is the only component added to the tutorial scene, and `GameSceneScope` turns the reaction windows off there.

## Report B: crash on Back

> "Crash pressing Back button after a specific play sequence (playing/removing/replaying a card with a field-dependency, e.g. Moïse requiring a human card on field)."

**Read:** `InputManager`, `InputService`, `GameLoop.OnBackPressed`, `DialogPresenter.ShowPauseMenu`, `SceneLoaderService`, the event bus, and every component of the scene that listens to it.

- Back reads no card and no board, so the sequence played before cannot change what it does.
- The listeners are released with the scene. The one exception, a hand never shown, already checks that it still exists. `InputService` belongs to the scene and is released with it; nothing uses its Back event.
- The event bus catches what a listener throws, so a fault there is logged and does not close the game.
- In release 2.1.1 some listeners were static and never removed (`TutoInvocationFunctions`, `TutoPlayerGameLoop`). They stayed alive after the scene. That code is gone. It is a possible cause, not a proven one.

**Made safer:**

- Several presses on Back no longer stack several pause menus. Once "Oui" is chosen, Back does nothing while the menu loads.
- Back does nothing while the screen of a Contre reaction covers the board: the pause menu opened behind it.
- `Input.GetTouch(0)` throws when the finger is already lifted. The two places that used it now fall back to the pointer position.

## Report C: the detail that cannot be closed

> "Card detail popup can't be closed: selecting "Cliché Raciste" then tapping Détails traps the user in the popup (2023-03-12)."

**Cause:** the card menu that holds "Retour" was placed at (600, 400) in screen pixels, while its size follows the width of the screen. The hand button is hidden while the detail is open, so "Retour" and "Poser la carte" were the only ways out. The detail panel is drawn above that menu and takes the taps.

| Screen | "Retour" that could be tapped, before | Why |
|---|---|---|
| 1280 x 720 | 26 % | under the detail panel |
| 1600 x 720, 1920 x 1080, 2340 x 1080 | 100 % | |
| 2400 x 1080 | 95 % | out on the left |
| 3200 x 1440 | 46 % | out on the left |

These figures are calculated from the positions in the scene. They are the same for every card, not only Cliché Raciste.

**Fixed:**

- The menu follows the scale of the canvas, both beside the touched card and in the detail, and is moved back inside the safe area when a button would be out. Checked in the editor at 640 x 480, with touches in the middle and in three corners.
- Back closes the detail first, and opens the pause menu only when no detail is open. This also works in the tutorial.
- A card put down from its detail goes back to the hand with its cards. Before, the hand came back empty and the button still said "Retour".

In the tutorial, at the Cliché Raciste step, the ways out of the detail are now "Retour", "Poser la carte" and Back.

## Hand cards on a small screen

Calculated, in canvas units (2340 wide on every screen):

| | Height | From the centre |
|---|---|---|
| Hand panel, which hides what goes over | 650 | -325 to 325 |
| Cards (500 high, enlarged 1.25 times) | 625 | -303 to 322 |

The canvas is 1316 high at 1280 x 720 and 1080 at 2340 x 1080. The panel fits in both, and the cards fit in the panel, so nothing was changed. The scroll bar covers the last 7 units of the cards. The width is 420 per card, which is the 400 of a card and the 20 between two cards.

## To replay on a phone

1. **Tutorial**, from the menu to the return to the menu, on a Xiaomi if possible. At "famille Japon" the board stays visible. After the equipment, the video plays, or the dialogue goes on within 15 seconds.
2. **Detail:** in the tutorial, touch Cliché Raciste, "Détails", then "Retour". Again with Back. Again with "Poser la carte". Do it on a 1280 x 720 phone and on a 1440 pixel high one.
3. **Back:** in a duel, play Moïse with a human card on the board, have the human card leave, play Moïse again, then press Back three times. One pause menu opens; "Non" goes back to the duel, "Oui" to the menu.
4. **Back in a reaction:** press it while "Voir mes cartes" is shown. Nothing happens.
5. **Hand:** open it with five cards or more on the smallest phone. The top and the bottom of the cards are visible.

## Left open

- The picture of the "famille Japon" step was never made. Someone has to choose one, or drop it from the scenario.
