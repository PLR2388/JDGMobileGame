# Card Summon Video Design

## Overview

When a player places an **Invocation** card on the field, a short cinematic video plays to give the summon a dramatic moment. Only Invocation cards get this treatment — they are the only cards "invoked" as persistent units on the battlefield.

## Card Types & Video Policy

| Card Type | Summon Video | Rationale |
|-----------|-------------|-----------|
| **Invocation** | Yes | Core combat units placed on field — summon is the key moment |
| Equipment | No | Attached to existing unit, not summoned independently |
| Effect | No | Instant/temporary — speed matters more than spectacle |
| Field | No | Global passive — no single unit to dramatize |
| Contra | No | Reaction card played instantly — interrupts flow, no time for video |

## Rarity Tiers

The game has two rarity levels defined by the `collector` boolean on `Card.cs`:

| Rarity | `collector` value | Video Duration | Visual Style |
|--------|-------------------|----------------|--------------|
| **Standard** | `false` | **4 seconds** | Light glow, subtle character movement (model minimum is 4s) |
| **Collector** | `true` | **5 seconds** | Dramatic lighting, energy particles, slow camera push, stronger audio impact |

## Design Principles

### Duration rationale
- 3s is long enough to feel impactful but short enough not to kill game pace
- 5s is reserved for Collector cards where the premium feel justifies the pause
- Anything longer risks frustrating players in extended games

### Always skippable
Tapping the screen at any point during the summon video skips to the end. Competitive and experienced players will use this constantly — it should never be blocked.

### First summon vs. repeat summon (same game session)
Playing the full video every single time the same card hits the field becomes repetitive.

| Occurrence | Behavior |
|------------|----------|
| First summon of a given card in the session | Full video (3s or 5s) |
| Subsequent summons of the same card | 1s condensed flash + audio sting |

This is the approach used by Duel Links and it feels correct — the first appearance is special, later ones are efficient.

## Prompt Template for Higgsfield Generation

Use this prompt structure when generating summon videos from card art:

```
Epic cinematic summon of [CARD NAME], [brief character description],
[signature action or pose], dramatic [COLOR THEME] lighting,
camera slowly zooms in, intense battle-ready expression,
TCG card reveal style
```

### Standard card example (Alpha Man)
```
Epic cinematic intro of Alpha Man, a muscular man in a yellow He-Man 
style costume flexing both arms powerfully, dramatic golden lighting 
with energy particles swirling around him, camera slowly zooms in, 
intense battle-ready expression, TCG card reveal style
```
Duration: 3s | Model: seedance_2_0 | Aspect ratio: 3:4 | Resolution: 720p

### Collector card example (adapt per card)
```
Epic cinematic summon of [CARD NAME], [description], [action],
dramatic [COLOR] energy explosion, screen-filling particle burst,
slow cinematic camera push, thunderous entrance, legendary TCG 
card reveal
```
Duration: 5s | Model: seedance_2_0 | Aspect ratio: 3:4 | Resolution: 720p

## Image Preparation Pipeline

Card art in `Assets/Images/` is stored as full card renders (300×415px).
Before sending to Higgsfield, crop to extract only the character illustration:

```
Crop bounds (approximate, tune per card):
  left:   5px
  top:    52px   (below title bar)
  right:  295px
  bottom: 185px  (above quote text)

Then upscale to 870×399 (PNG) before upload — seedance_2_0 rejects small images.
```

## Unity Integration Notes

- Store videos as `VideoClip` assets in `Assets/Videos/CardSummons/`
- Name pattern: `{card_id}_summon_full.mp4` and `{card_id}_summon_short.mp4`
- Play via `VideoPlayer` component overlaid on the game board during the summon phase
- Block input during video (except skip tap) via `GameLoop` phase gating
- Track first-summon state per card per session in the `GameSceneScope` lifecycle
