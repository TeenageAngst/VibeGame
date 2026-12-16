# Image Edit Pipeline Lessons (portable)

Hard-won rules for iterative image editing through ComfyUI reference-to-image workflows
(`generate_image_edit.ps1` + `minimax image edit.json`). This file travels as part of the
toolkit set: the two generator scripts, the two workflow JSONs, and
`check_size.ps1` / `make_mask.ps1` / `match_colors.ps1` / `resize_max8mp.ps1` sit beside
it. Copy the whole set into any project to keep the quality.

> Chains (state changes, donors, artifacts) have their own reference:
> `MULTI_PASS_PLAYBOOK.md` — failure-class -> tool map, the 10 rules, chain recipe.

## The four laws

### 1. Minimize chain hops — every VAE round-trip fries the image
Each generation encodes + re-decodes the whole image. Measured across one project chain
(mean R−B warmth proxy; base image = 16.1):

| Hops | R−B | Texture |
|------|-----|---------|
| 1 (direct edit from base) | ~18–20 | crisp, original grain intact |
| 2 | 24.6 | still crisp |
| 4+ | 31.0 | painterly smear, "upscaled" pixelation, sky banding |

Drift is warm/saturated and compounds. **Rule: describe the whole target in ONE edit
from the canonical base whenever possible. Max 2 hops.** Never stack rolls hoping small
prompts accumulate — they compound the decay.

### 2. Never resize workflow outputs
The ResolutionSelector rounds canvas dims UP to multiples of 32, so an "8MP" request
returns 2144x3872 = 8.29MP. Downscaling that back to ≤8MP resamples and destroys the
fine detail that made the render good. **Up to ~8.5MP is "close enough" — ship as-is.**
Only resize grossly-over outputs (external files, someone bumped megapixels).
Use `.\check_size.ps1` for reporting only.

### 3. Iterate at 4MP, hero at 8MP
On an 8GB-VRAM laptop, `-Megapixels 4` (canvas ~1504x2720 portrait) fits VRAM without
shared-RAM spill — much faster and far less memory pressure. Do all creative iteration
at 4MP; when the content is right, do a single 8MP roll. The 4MP round-up (~4.09MP) is
inside the no-resize tolerance, so nothing gets resampled.

### 4. Body edits are ordered: OPEN first, then SHRINK
Observed model behavior with clothing-reveal edits:
- From a closed top, "shrink the chest" fails — the model anchors the bust and only
  opens the garment.
- From a source that ALREADY shows the open/revealed state, "shrink only the chest"
  works on the first try.
**Order of operations: hop 1 = open the garment (keep bust as-is), hop 2 = resize the
exposed chest + adjust expression.** This is also why hop count matters — don't try to
do open+shrink+expression+color in one prompt from a closed base unless the model
cooperates.

## Masking: when it helps and when it breaks

`generate_image_edit.ps1 -Mask <binary png> [-Feather <px>]` — white = edit,
black = preserve. Outside the mask, base pixels are composited back exactly
(verified: identity edit diff 1.74/255; color stats outside mask match the base to
within 0.1 on the R−B proxy).

- **USE masks for modest local changes** (recolor, small fix, one accessory): face,
  background and colors outside the mask stay pixel-identical to the base forever —
  zero drift accumulation.
- **DON'T mask large repaints** (redesigning an entire garment + body region): inside a
  big masked area the model goes stylistically wild (cel-shaded line art, drawn-on
  features) and the face outside the mask no longer matches the new expression.
  Masking holds style for *modest* deltas, not wholesale region redesigns.
- Place mask borders over **low-contrast areas** — any border crossing a high-contrast
  edge shows a seam or ghost, feathered or not. `-Feather 12` softens edges but
  doesn't fix high-contrast crossings.
- Generate masks with `make_mask.ps1` (ellipse/rect, canvas coords) or any binary image at
  canvas size.
- `-Mask` cannot be combined with `-Width/-Height` canvas overrides — the scripts refuse
  the combination (the mask and the preserve-composite stay tied to the source-derived
  canvas). Resize the source beforehand if you need a different canvas.
- Feather softens the pixel-composite blend only; the mask that steers the model keeps its
  hard edge by design.

## Rescue tool: color-matching a fried roll

When a chained roll has content you love but fried colors:

```powershell
.\match_colors.ps1 -Source <fried.png> -Reference <canonical base> -Out <fixed.png>
```

Per-channel mean/std affine match (256-entry LUTs, compiled C# over LockBits).
Pulls global color statistics onto the reference palette (31.0 → 18.3 in testing).
**Fixes color statistics only** — banding, painterly smear and resampling artifacts
are generation/resampling damage, not statistics, and stay. That residual is the real
argument for the canonical-base + hop-limit workflow above.

## Workflow summary

1. Pick a **canonical base** (cleanest colors, best face) and never edit anything but
   that base or its ≤2-hop descendants.
2. Iterate the prompt at `-Megapixels 4`; keep the best 4MP content, not the colors.
3. Single 8MP roll for the hero (or one hop from a good 4MP result).
4. Ordered anatomy edits: open → shrink, one focused prompt per hop.
5. Never resize (≤8.5MP ships as-is); `check_size.ps1` reports only.
6. Mask only modest local deltas from the canonical base; borders in low-contrast zones.
7. If colors drift anyway: `match_colors.ps1` against the canonical base.
8. Always pass `-Server <your ComfyUI URL>` explicitly rather than relying on a built-in
   default.

## Masking v2: preview, verify, and what masked fills cannot do (2026-12-15)

Tooling added on top of the rules above, proven on the VibeGame workshop building
testbed (four iso views plus masked door-removal attempts):

- **Preview placement before spending a roll.** `make_mask.ps1 -Over <source>` writes a
  red-tint overlay of the mask on the source. Confirm the shape hugs the anomaly with a
  margin and borders sit on low-contrast areas, then queue. `-Shape polygon` follows
  irregular anomalies; `-Grow N` dilates so the feather band lands outside the damaged
  zone instead of across it.
- **Verify every masked edit numerically.** `mask_verify.ps1 -Source -Edited -Mask
  -OutDiff` reports mean |diff| outside the mask (the preserve composite; expect <1/255),
  changed % inside (expect >1%, else the edit no-oped), and writes a diff map
  (red = changed inside, blue = leak outside, olive = feather-band shift). The
  preserve-composite has held at 0.00-0.06/255 in every test; the fill content is the
  weak half.
- **Feather band:** the blend straddles the mask edge by design; mask_verify excludes
  feather+2 px around the mask from leak counts so expected band shift is not called
  drift.
- **Never name the thing being removed in the prompt.** Diffusion models do not do
  negation: "no door, no hinges" injected the concepts back (hinge fragments survived
  the first fill). Describe only the target state: "unbroken run of planks, same grain".
- **Masked fills that must invent continuity of an existing texture are model-limited.**
  Two attempts at replacing a door with matching plank siding failed even with a clean
  siding patch supplied as `<Picture 2>` (camo blob; swirl grain plus a hallucinated
  handle). For unwanted features prefer a fresh roll with a blind/closed-features
  prompt; reserve masks for deltas where the model draws NEW content (recolor, one
  accessory) rather than continuing existing texture.
- **Stochastic, not deterministic:** one reseed retry per masked fill is fair; a second
  content-invention failure means switch strategy, not a third roll.
- **Differential Diffusion fixes continuity invention.** Same door case, three rolls:
  plain masked edit camo'd; door-reference masked edit camo'd the top third; with
  `-DifferentialDiffusion` the full object rendered with zero camo. Residual failures
  shift class: color/style drift (brighter wood) and hallucinated thresholds/ground at
  the object base. Those are not continuity problems - do not re-roll them, patch them.
- **Donor patch for color/style consistency.** `patch_composite.py` isolates a donor
  region from the SAME render (polygon + feathered alpha), optionally affine color-matches
  it onto a base region's stats, and composites it over the target. Deterministic, no
  GPU, style matches by construction. Use when a generated fill has the right structure
  but the wrong color/style, or to patch residual camo bands on a fill.
- **Combined recipe for masked local edits:** reference-driven masked edit with DD for
  structure -> donor patch for color/style -> `mask_verify.ps1` for preserve/change.
  Re-roll when the feature itself is wrong; patch when only its color or style is.
- **State changes need the state in the SOURCE, not a reference.** Open-door testbed,
  three one-shot rolls from the closed canon: with the closed door as `<Picture 2>`
  material reference, the model reproduced the reference's STATE (closed door) even when
  the prompt explicitly said "do NOT copy its closed state" - the reference anchors pose
  and state, not just materials. What worked: roll the state change with the source only
  (geometry roll), then a SECOND masked pass whose source is the state-changed roll and
  whose reference pins only materials ("change only the materials, keep position/angle/
  hardware shapes unchanged"). Multi-pass beats one-shot: each pass verifies with
  mask_verify and fails in isolation. Rolls are cheap; mask passes are cheap; state
  invention from a same-state reference is not.
- **Keying rolled outputs:** edited rolls' green backgrounds drift (green-dominance
  ~135-150, not 255), so key_out's ramp leaves a semi-transparent veil. Measure
  greenness on the INPUT rgb (despill caps green on exactly those pixels and hides them
  from a post-key test), snap dom > ~115 to alpha 0, and despill opaque silhouette-edge
  pixels within 2px of transparency (moss interior keeps its saturation). Reference
  implementation: VibeGame `art/_generated/make_workshop_sheet.py` key_and_clean().