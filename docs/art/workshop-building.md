# Workshop building — gospel reference

Status: canonical set complete 2026-12-15 (branch `comfy-asset-pipeline`). This document
plus the turnaround sheet are the single source of truth for the Workshop building. Any
future roll, sprite cut, or variant must cite this doc; deviations get logged here.

- **Canonical roll:** `art/buildings/workshop/raw/comfy-workshop-106596010724.png` (2048x2048,
  seed 106596010724, t2i via `comfy_tools_export/generate_image.ps1`, 4MP).
- **Gospel sheet:** `art/buildings/workshop/sheets/comfy-workshop-turnaround.png`
  (built by `art/_scripts/make_workshop_sheet.py`; keyed views saved in
  `art/buildings/workshop/views/` as `workshop-view1..4.png`, detail crops as
  `workshop-detail-*.png`).

## Faces (canon names)

- **G1** — gable end with the open lean-to bay.
- **G2** — plain braced gable end, no openings.
- **L1** — long wall with the plank door (right of G1 in the canonical view).
- **L2** — rear long wall with louvered shutters.

## Views

| View | File (raw/) | Seed | Shows |
|------|-------------|------|-------|
| 1 canonical | `comfy-workshop-106596010724.png` | 106596010724 | G1 front-left, L1 front-right |
| 2 | `comfy-workshop-v2-28688396816.png` | 28688396816 | long wall front-left, G1 bay front-right |
| 3 rear | `comfy-workshop-v3-523713702092.png` | 523713702092 | G2 front-left, L2 (shutters) front-right |
| 4 blind | `comfy-workshop-v4-621534324276.png` | 621534324276 | blind long wall front-left, G2 front-right |

Archive (not sheet material): `v2alt-462032574966` (duplicate of view 2's corner),
`v4alt-166315460804` (G2 with an off-canon door), `masktest-spike-895785215850`
(masked door-removal attempt — fill failed, see "Masking verdict").

## Design canon

- **Form:** single-storey rectangular hut, gable roof; ridge beam overhangs both gable
  ends and carries two black iron straps; modest eave overhang.
- **Roof:** uneven wooden shingles, faded oxblood red mixed with weathered grey, moss
  tufts in the seams, broken and missing shingle edges. Never uniform, never clean.
- **Walls:** horizontal ash-brown plank siding, cracked grain; vertical corner posts and
  mid studs; black iron strap bands with rivets at eave line and mid-height; capped
  corner posts.
- **Foundation:** rough grey stone blocks and corner stones, moss in the joints.
- **Openings:** L1 = single plank door with black iron hinges and latch. L2 = two
  louvered shutters. Gable ends: no openings of any kind.
- **Lean-to bay (G1):** low shed roof on posts; inside: battered workbench with rusted
  hand tools, hanging iron lantern (the only warm light source, amber glow), stone-slab
  floor with sawdust, split firewood stack, wooden crates. Barrels stored outside
  against L1.
- **Render style:** dark fantasy, Diablo II painterly; desaturated muted earth tones
  (ash brown, slate grey, oxblood, moss green); moody low-key directional light with a
  cold rim light. Never cute, never saturated.
- **In engine:** sprites tint via `modulate` for Influence stages; when cut, the
  256x512 RGBA contract applies (feet on y=480).

## Regeneration rules

- Canonical base = view 1 raw file. New angles = single edit hops from it, max 2 hops
  per chain (LESSONS law 1). Iterate at 4MP, hero at 8MP, never resize outputs.
- Green screen contract: flat pure `#00FF00`, no ground plane, no cast shadow, no text.
- Prompts carry: isometric 2:1, Diablo II painterly, the canon materials list above.
- Masking: follow LESSONS.md "Masking v2" — preview placement with `make_mask -Over`,
  verify with `mask_verify.ps1`, never name the removed feature in the prompt, and
  prefer a fresh blind-features roll over a mask for removing unwanted things.

## Masking verdict (door-removal testbed)

Preserve-composite is reliable: 0.00-0.06/255 mean drift outside the mask across every
test. Fill content is the weak half: two attempts to replace the door with matching
plank siding invented content (camo blob; swirl grain plus a hallucinated handle), even
with a clean siding patch as `<Picture 2>`. Conclusion logged in LESSONS: masks are for
deltas that draw new content; unwanted structured features get re-rolled.

## Known drift (do not propagate)

- Bay props shift between views (view 2 emphasises crates/firewood). Canon = view 1's
  arrangement: workbench against the back wall, lantern centre, firewood right, crates
  near the entrance.
- View 2 and view 4 long walls show neither L1's door nor L2's shutters. Canon assigns
  door to L1 and shutters to L2; missing openings are painterly licence, not canon.
- v4alt's door on G2 is off-canon and rejected.

## Open-door variants (candidates, 2026-12-15)

L1's door opened, built as a multi-pass chain (state from source, materials from donor;
see LESSONS "state changes need the state in the SOURCE"). Every step mask_verify'd at
0.00/255 preserve. Chain: gen geometry roll (`workshop-v1-opendoor-roll1.png`) ->
kit-door donor warped onto the open-leaf quad (`warp_patch.py`) -> canon donor patch for
the state-static wall above the doorway -> deterministic darken for the doorway interior.

- **v1 `workshop-v1-opendoor-final.png` — LOCKED as candidate** (owner 2026-12-15:
  "looks very close"). Owner notes: leaf must clear the foundation stones at the bottom;
  interior wants more shading. Both addressed in v2; v1 kept as the approved baseline.
- **v2 `workshop-v1-opendoor-v2.png`** — leaf bottom raised ~30px clear of the stones
  (bottom strip restored from canon donor; stones are state-static), interior darkened
  with a vertical depth gradient. Zero rolls; fully deterministic over roll 1.
- **v3 `workshop-v1-opendoor-v3.png`** — edge cleanup: the smooth grey donor-frame band
  along the leaf's left edge (read as a pale outline against the mottled interior)
  darkened to interior level with a feathered polygon pass, plus the bottom-left corner
  bleed. Verified 0.00/255, 0 leaks vs v2.
- **v4/v5** — wrong-side glow strip removed (owner: "has to go"; physically wrong too -
  hinge-side edge can't catch the lantern, the lit edge belongs on the free edge). v4:
  luminance-keyed crush of the bright strip. v5: hinge-jamb gap crushed to shadow
  level, canon donor restores the static wall texture right of the gap, top smudge
  keyed out. (Intermediates archived as `...-v4.png`, `...-v5.png`.)
- **v6 `workshop-v1-opendoor-v6.png` — CURRENT CANDIDATE** — owner flagged the crushed
  gap as "the dark part kinda sticks out": at 4x it was a textureless near-black slab
  with hard vertical edges bleeding onto the stones. Fix: canon door-right-edge strip
  (planks + frame post) donor-patched into the gap and gently gradient-darkened (0.55
  to 0.40, grain preserved) so it reads as the hinge-side frame post in shadow - which
  is what is physically there when the leaf swings open - plus canon donor restores the
  smeared stone tops. Verified 0.00/255, 0 leaks vs v5. 256px check clean.
- Failed attempts archived, not shipped: `roll2`/`roll3` (material reference reproduced
  the reference's CLOSED state against explicit instructions — see LESSONS),
  `passA`/`passA2` (leaf recolour drifted lighter/green), `passC-failed` (smear mask
  overlapped the warped leaf).
- Known nits at full zoom (both versions): faint pale outline along the leaf's left edge,
  tan smudge at the top of the warm edge-strip. Negligible at 256px sprite scale.

## Next steps (pending owner approval)

1. Cut view 1 into the 256x512 sprite contract (keyed view already saved).
2. Swap it in for the Workshop placeholder in-game and playtest at real scale.
3. Repeat the four-angle + gospel-doc treatment for the remaining buildings
   (Well, Coop, Blacksmith, Mini datacenter) using this building's prompts as template.