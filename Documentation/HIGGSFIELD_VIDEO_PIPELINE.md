# Higgsfield Summon Video Pipeline

Step-by-step workflow for generating card summon videos using Higgsfield via Claude Code MCP.

## Per-Card Workflow

### 1. Receive inputs
- Cropped character image (screenshot from card art)
- Rarity: `standard` or `collector`
- Flavor text (used as movement inspiration for the prompt)

### 2. Prepare image

Screenshots from macOS are RGBA and typically small (~185×100 to 269×154px).
seedance_2_0 rejects images that are too small or have transparency.

```python
from PIL import Image

img = Image.open(path).convert('RGB')          # strip alpha channel
upscaled = img.resize((1110, 612), Image.LANCZOS)  # upscale ~6x
upscaled.save('/tmp/cardname.png', format='PNG')
```

Target size: **~1000–1200px wide minimum**. Aspect ratio doesn't need to match output.

### 3. Upload to Higgsfield

```
1. Call media_upload(filename, content_type="image/png")
   → returns upload_url and media_id

2. curl -X PUT -H "Content-Type: image/png" \
       --data-binary @/tmp/cardname.png \
       '<upload_url>'
   → expect HTTP 200

3. Call media_confirm(media_id, type="image")
   → expect status: "uploaded"
```

### 4. Generate video

**Primary model:** `seedance_2_0` — 3:4 portrait (720×960), best identity fidelity
**Fallback model:** `kling3_0` — use when seedance_2_0 returns "IP detected" rate-limit error. Pass `aspect_ratio: "9:16"` explicitly for portrait (720×1280); default is 16:9 landscape.
**Role:** `start_image`
**Resolution:** 720p (default)
**Aspect ratio:** 3:4 for seedance_2_0 (default) / `"9:16"` for kling3_0 (must be explicit)

| Rarity | Duration | Notes |
|--------|----------|-------|
| standard | **4s** | Model minimum is 4s (clamps 3→4) |
| collector | **5s** | |

**Prompt structure:**
```
[Character description + pose from image],
[Movement inspired by flavor text — what the character does],
character body movement only, no camera movement, background stays still
```

**Flavor text → movement mapping examples:**
- "De la planète Gelganox" → alien slowly turns head, opens eyes, awakens
- "Est-ce que j'ai l'air de m'appeler Alpha Girl?" → dismissive head shake, smirk, chest puff
- Use the flavor text to infer personality/action, not to write a literal subtitle

### 5. Poll for completion

Call `job_status(jobId, sync=true)` repeatedly.
Typical render time: 60–180s.
Status flow: `pending → waiting → in_progress → completed` (or `failed`)

On `failed`: re-check image size/format. Re-upload and retry.

### 6. Display result

Call `job_display(ids=[jobId])` to surface the video widget.

---

## Known Constraints

| Constraint | Value |
|------------|-------|
| Min duration | 4s (seedance_2_0) |
| Max duration | 15s |
| Min image size | ~800px wide (empirical — smaller → failed) |
| Image mode | RGB only (no RGBA/transparency) |
| Credits per 4s | ~22 |
| Credits per 5s | ~22.5 |

## File naming (when saving locally)

```
Assets/Videos/CardSummons/{card_id}_summon_full.mp4    # standard 4s or collector 5s
Assets/Videos/CardSummons/{card_id}_summon_short.mp4   # 1s flash for repeat summons
```

## Credit budget estimate

166 cards × 22.5 avg credits ≈ **3,735 credits** for full set (one video per card).
Only Invocation cards need summon videos — check `CardType == Invocation` to filter.
