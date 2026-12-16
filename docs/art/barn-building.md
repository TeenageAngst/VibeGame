# Barn building — gospel reference

Status: canon + turnaround in progress (branch `comfy-asset-pipeline`). This document
plus the turnaround sheet are the single source of truth for the Barn building. Any
future roll, sprite cut, or variant must cite this doc; deviations get logged here.
Practice run of the Workshop pipeline + `comfy_tools_export/MULTI_PASS_PLAYBOOK.md`.

- **Canonical roll:** `art/buildings/barn/raw/comfy-barn-459702078276.png` (2048x2048,
  seed 459702078276, t2i via `comfy_tools_export/generate_image.ps1`, 4MP, 1:1).
  Rejected first pass: `comfy-barn-182917566167.png` (roof too smooth/uniform —
  lesson: specify the roof in the prompt or the model ships smooth planks).
- **Prompt typo ledger:** roll 2's prompt carried "Moxy moody" (typo for "moody");
  harmless, do not treat as intentional wording.
- **Gospel sheet:** `art/buildings/barn/sheets/comfy-barn-turnaround.png`
  (built by `art/_scripts/make_barn_sheet.py`; keyed views in `art/buildings/barn/views/`
  as `barn-view1..4.png`).
  Keying note: edited rolls' background green-dominance DECAYS PER HOP (canon dom ~124
  -> view 4 ~110, min 87), falling below the shared 115 veil-snap, so views 2-4 keyed
  with green blobs at first. Fix: `key_and_clean(flood_bg=True)` in
  `make_workshop_sheet.py` - border-connected components of dom>70 pixels are cleared
  (background touches the border; moss/straw never do). Workshop sheets keep the
  default (off) so their output is unchanged.

## Faces (canon names)

- **G1** — gable end with the tall double plank doors and the hayloft opening above
  (winch beam, straw spilling out). Classic barn arrangement.
- **L1** — blank long wall (front-left in canon): vertical planks, strap bands,
  stone foundation. Straw bales + pitchfork lean at the G1/L1 corner (canon spot).
- **L2** — opposite blank long wall.
- **G2** — plain gable end: no doors, no hayloft.

## Views

| View | File (raw/) | Seed | Shows |
|------|-------------|------|-------|
| 1 canonical | `comfy-barn-459702078276.png` | 459702078276 | L1 front-left, G1 front-right |
| 2 | `comfy-barn-v2-908459691579.png` | 908459691579 | G1 front-left, L2 front-right |
| 3 | `comfy-barn-v3-711738506172.png` | 711738506172 | L2 front-left, G2 front-right |
| 4 | `comfy-barn-v4-755858348875.png` | 755858348875 | G2 front-left, L1 front-right |

Views are single edit hops from the previous view's roll (law 1: max 2 hops per chain
from canon; each view re-anchors on its predecessor, so hop depth stays 1).

## Design canon

- **Form:** large rectangular barn, steep gable roof with deep eave overhangs;
  visibly bigger and taller than the Workshop hut.
- **Roof:** uneven weathered shingles/planks, faded grey mixed with dull oxblood,
  moss tufts in the seams, broken and missing edges. Never uniform, never clean.
- **Walls:** vertical plank siding, weathered desaturated grey-brown, cracked grain;
  black iron strap bands with rivets at eave line, mid-height and base line.
- **Foundation:** rough grey stone blocks, moss in the joints.
- **Openings:** G1 = tall double plank door (two leaves, black iron strap hinges,
  slide latch) with the hayloft opening above (winch beam, straw). L1/L2/G2 = none.
- **Props (canon spot):** two straw bales + pitchfork at the G1/L1 corner; hayloft
  straw spill. Props may shift between views (painterly licence) — canon = view 1.
- **Render style:** dark fantasy, Diablo II painterly; desaturated muted earth tones;
  moody low-key directional light with cold rim light. Never cute, never saturated.
- **In engine:** 256x512 RGBA contract applies when cut (feet on y=480).

## Regeneration rules

- Canonical base = view 1 raw file. New angles = single edit hops from it, max 2 hops
  per chain (LESSONS law 1). Iterate at 4MP, hero at 8MP, never resize outputs.
- Green screen contract: flat pure `#00FF00`, no ground plane, no cast shadow, no text.
- Prompts carry: isometric 2:1, Diablo II painterly, the canon materials list above,
  and an explicit roof description (the roll-1 lesson).
- State changes (open doors etc.): follow `comfy_tools_export/MULTI_PASS_PLAYBOOK.md`
  — state from the source, materials from donors, artifact passes verified separately.

## Known drift (do not propagate)

- Bales/pitchfork corner shifts between views (canon = G1/L1 corner).
- View-to-view roof shingle pattern varies (painterly licence; the LANGUAGE of the
  roof — uneven, oxblood+grey, mossy — is the canon, not the exact pattern).

## Open-door variant (playbook practice run)

Chain per `comfy_tools_export/MULTI_PASS_PLAYBOOK.md`, on G1's double doors.

- **geo1** `barn-opendoor-geo1.png` — first geometry roll: right leaf open and clean,
  LEFT LEAF MISSING (doorway showed interior + smear column). Preserved contract
  0.00/255. One reseed retry allowed by the rules; taken.
- **geo2** `barn-opendoor-geo2.png` — retry with symmetry pinned ("two open leaves,
  one per side, neither disappears"): BOTH leaves open, correct weathered material
  and black iron. Materials already on-palette, so the donor-warp pass was SKIPPED
  (warp is for drifted materials). Smear halo + threshold mottle remained.
- **v1** `barn-opendoor-v1.png` — one luminance-keyed crush over the doorway ring
  (T=105, F=0.30): leaf wood (mid-lum, brown) untouched, bright mottle crushed.
  Verified 0.00/255, 0 leaks vs geo2. Clean at 256px, but owner flagged "the edges
  of the open door are messed up": geo2's leaves carry black ink outlines and the
  crush left straight-bordered mottle bands. Superseded by v6.
- **v5 (assembly)** `barn-opendoor-v5.png` — ARCHIVED: full deterministic assembly
  (canon doorway darkened to interior + canon leaves warped onto open quads +
  hand-shaded projection cues). Edges were perfectly clean, but hand-shading could
  not sell 3D projection (void too black, thickness strips read as poles, top
  highlight as scratches) - it read as a closed door. Lesson: deterministic assembly
  cleans edges but cannot invent projection lighting; the hybrid below keeps both.
- **v6** `barn-opendoor-v6.png` — hybrid: geo2's convincing open
  state (geometry, interior, lighting) + v1's halo crush + BOTH LEAVES REPLACED with
  clean canon-texture warps on the same quads grown 6px (feather 3), so geo2's ink
  outlines fall inside the warp alpha and the canon's own painterly door edges sit at
  the leaf borders; median patch removed the residual ink sliver at the left leaf
  edge. Verified 0.00/255, 0 leaks vs geo2 (union mask). 256px clean; leaf edges are
  feathered canon wood, no ink. Owner after zoom review: "eh it's f- it's up" - the
  halo band and stone-showthrough persisted around the mask boundary. Superseded by v7.
- **v7** `barn-opendoor-v7-maskless.png` - CURRENT CANDIDATE - MASKLESS hop from
  canon (seed 991730352940), positive edge wording ("soft painterly edges that
  blend gently into the surrounding wall", symmetry pinned, both leaves open ~60,
  warm interior glow). Whole canvas re-decodes, so there is NO mask boundary for
  artifacts to live at: zero ink, zero halo, zero crush bands; right leaf
  protrudes past the silhouette (correct for swung-open). Drift vs canon OUTSIDE
  the door zone: mean |diff| 11.08/255, p99 65, 36% of px >8 - the building is
  fully re-decoded. Fine as a STANDALONE variant; pops against closed canon as a
  state-swap pair. Interior came out lit rather than unlit (stylistic deviation,
  owner's call). Keyed bg green ~[3,124,0] corners - flood_bg keying path applies.

## Layered door POC (parked - owner taking to Muse)

Architecture proven and committed (`make_barn_layer_poc.py`): base void +
green-key door-unit rolls warped onto the canon door quad, mirrored to the
barn's iso viewing side. Swap = change overlay; canon untouched.

- **OPEN STATE REJECTED BY OWNER: "that door still looks terrible open."**
  Unresolved issues on `barn-layered-open.png`: leaf proportions look off
  against the doorway, the swing geometry doesn't sell, thin void sliver above
  the lintel, no contact shadow (overlay floats). Closed state passed review.
- Revisit options for Muse: re-roll the open unit with proportions pinned to
  the measured door quad (aspect + leaf width); or derive the open state FROM
  the closed overlay (same unit, leaves rotated in-plane) instead of a
  separate roll, so the pair is guaranteed matched.
- **Failed cleanups, archived with reasons** (the mottle is MID-FREQUENCY blobs,
  10-30px, which defeats every despeckle move in the kit):
  - `v2-failed`: grey-key blur (max-min<18) also caught desaturated leaf wood and
    foundation stones -> milky leaves, blurred stones.
  - `v3-failed`: median-9 kernel smaller than the blobs -> mottle survived untouched.
  - `v4-failed`: flat shadow fill (rule-4 slab risk materialized) -> black cardboard
    frame around the doorway, worse than mottle.
- **Known nits at full zoom (v1):** mottle bands at the jambs/top/threshold read as
  painterly shadow at 256px but visible at 4x; black illustrative outline around the
  leaves (model linework). Logged per rule 8: invisible at shipping scale.
- **If the mottle ever must die:** the only untried move is a geometry re-roll with a
  TIGHTER mask (less invented jamb = less mottle), accepting closed-door remnant risk
  outside the mask; or manual painting outside the toolkit.