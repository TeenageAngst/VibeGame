# Multi-pass playbook — state changes, donors, artifacts

Condensed 2026-12-15 from the Workshop open-door session (v1->v6), the smoke-test
cycle, and the masking toolkit's runtime bugs. Read with LESSONS.md (the four laws,
masking v1/v2) and REVIEW_NOTES_FOR_OPENCODE.md (invariants). This file is the
reference for *chains*: work that is too big for one roll.

## The shape of the problem

A state change (closed door -> open door) with pinned materials cannot be one roll:
a `<Picture 2>` reference anchors the reference's STATE as well as its materials, and
an explicit "do NOT copy its closed state" in the prompt does not override that. One
roll is trustworthy for one job. Split the job into passes; each pass verifies on its
own and fails in isolation. Rolls are cheap — passes are the cheap half.

## Failure class -> tool map (v3)

| Failure class | Tool / move |
|---|---|
| Old-object remnants survive a swap | `make_mask -Polygons` union (old + new + margin) |
| Blind mask placement | `make_mask -Over` preview BEFORE spending a roll |
| Camo/swirl invented inside mask | `-DifferentialDiffusion` + object ref as `<Picture 2>` |
| Reference reproduced the ref's state | state goes in the SOURCE; ref pins materials only (rule 1) |
| Right structure, wrong color/style | `patch_composite.py` (same plane) / `recolor_region.py` (in place) |
| Donor lives on another plane or state | `warp_patch.py` donor quad -> target quad |
| Bright artifact (glow, streak) on dark ground | luminance-keyed crush (recipe below) |
| Dark artifact reading as a flat slab | donor TEXTURE + gentle gradient darken; never crush to flat |
| Smear over state-STATIC content (wall, stones) | canon donor patch |
| "Did it work?" | `mask_verify.ps1` numbers + diff map |

## Rules

1. **State from the source, materials from the reference.** References anchor state.
   Proven twice (workshop rolls 2 and 3): closed-door ref + explicit "do not copy the
   closed state" -> closed door came back anyway.
2. **Multi-pass beats one-shot.** Geometry roll -> material pass -> artifact passes.
   Never ask one roll for state + materials + cleanup at once.
3. **Donor validity = static vs state-dependent.** Content unchanged between states
   (wall above a doorway, foundation stones, siding, roof) may come from the canon
   donor. Content that IS the state change (doorway interior, the leaf) must come from
   generation or be derived deterministically — never donor-patched from the wrong
   state.
4. **Never crush to flat.** Multiplicative darkening below ~0.4x erases grain; the
   result is a smooth slab with hard edges that sticks out against textured neighbours
   no matter how correct its darkness (workshop v5 lesson). Two correct darkening
   moves: donor texture + gradient darken (0.40-0.55), or luminance-keyed crush for
   BRIGHT artifacts on dark ground only.
5. **Luminance-keyed crush recipe.** `alpha = feathered_polygon * clip((lum - T)/K,
   0, 1)`; `out = arr*(1-alpha) + arr*F*alpha`. T must sit ABOVE the dark neighbours
   you want to preserve (glow strips: T~40, F~0.18-0.3 works; a smooth dark band at
   lum 10-25: T~22 keys nothing — that case is rule 4, not this).
6. **Right donor tool for the plane.** Same plane: `patch_composite.py` (anisotropic
   bbox resize, feathered alpha). Any other plane/state: `warp_patch.py` (perspective,
   donor quad TL,TR,BR,BL -> target quad). In-place recolor with no donor geometry:
   `recolor_region.py` — and its ref polygon must be CLEAN and on the same lighting
   plane (a mossy ref put a green cast on the leaf; that attempt is archived).
7. **Verify masks must cover everything a pass changed.** Re-warping a whole leaf
   changes its texture everywhere; verifying against the pre-warp base with a
   band-only mask reports the re-warped leaf as "drift" (false positive, workshop
   v2). Union mask = leaf quad UNION all fix bands. Preserve expectation stays
   0.00-0.06/255; if a deterministic pass "drifts", suspect the mask first.
8. **Review at two scales.** 4-6x zoom finds artifacts; 256px decides what ships.
   Invisible at 256px: log it, don't risk a fix. Visible at 4x AND at 256px: fix.
9. **Candidate ledger.** Versioned files + a ledger entry per building variant:
   owner notes verbatim, archived failures WITH the reason they failed. Failures are
   evidence (they encode the failure-class map), not trash.
10. **Preview before spending.** Every mask gets `-Over` and eyes before the roll.
    Placement errors are free to fix before generation, expensive after.

## Chain recipe (state change with pinned materials)

1. **Geometry roll.** Source = canon, mask = the region, DD on, NO reference (rule 1).
   `mask_verify` vs canon. Expect: structure right, materials drifted. Keep it.
2. **Material pass, one of:**
   - donor exists in-canon on another plane/state -> `warp_patch.py` (donor quad on
     the canon placement -> target quad on the generated state). Deterministic,
     palette matches by construction. Preferred when a kit piece exists.
   - no donor geometry -> masked edit with source = geometry roll, ref = material
     crop, prompt scoped to materials ("keep position/angle/hardware shapes; change
     only materials"). Expect residual color drift; go to 3.
   - color-only drift on good geometry -> `recolor_region.py` or donor patch.
3. **Artifact passes, each its own mask + verify:**
   - state-static smear -> canon donor patch (rule 3).
   - bright leftover (glow/streak) -> keyed crush (rule 5).
   - dark slab it created -> donor texture + gradient darken (rule 4).
4. **Judge at 256px** (rule 8). Ledger entry. Commit append-only.

## Tool caveats learned the hard way

- `make_mask.ps1`: PowerShell is case-insensitive — an internal accumulator named
  like a `[string]` param IS that param, and the param's type constraint coerces every
  assignment. The old `$polygons` accumulator got coerced to `''`: `-Polygons` wiped
  before its check, and `''.Count -gt 0` pushed single-polygon runs into the union
  branch -> `AddPolygon` crash. Fixed (renamed `$unionPolys`); do not reintroduce.
- `generate_image_edit.ps1`: feather chain is MaskToImage -> ImageBlur -> ImageToMask
  (ImageBlur takes an IMAGE, not a MASK); the Source2 megapixel cap is node 47;
  `-DryRun` still uploads inputs to the server.
- ComfyUI 0.49.1: an unloadable image (missing OR corrupt) answers a raw HTTP 500 at
  QUEUE time — not a 400, not a history error. The `status_str` history path cannot be
  exercised with that fixture; queue-failure text surfacing covers it.
- `patch_composite.py` assumes donor and target on the same iso plane (no shear);
  anything else is `warp_patch.py` territory.
- **Masked-fill mottle is MID-FREQUENCY** (10-30px blobs, not speckle): a median
  kernel can't catch it, a grey-key blur also catches desaturated wood and stone,
  and a flat shadow fill becomes a black slab (rule 4). There is no deterministic
  despeckle in the kit — accept it as painterly shadow after the 256px check, or
  re-roll geometry with a tighter mask (less invented jamb, less mottle).
- **A state roll can half-fail:** one leaf of a double door came back missing while
  the other opened clean. Verify the STATE per feature, not just preserve numbers;
  one symmetry-pinned reseed retry is the sanctioned move.
- **When artifacts live ON the mask boundary, drop the mask.** Halo, crush bands,
  and ink at quad borders are artifacts of the composite seam itself - no cleanup
  pass removes them without making new ones (barn v1-v6 proved this). A MASKLESS
  hop lets the model paint the edges itself. The trade is Law-1 drift: the whole
  canvas re-decodes (~11/255 mean outside the edited zone, barn v7). Maskless is
  for STANDALONE variants; a state-swap pair against closed canon still needs the
  masked path or a full re-roll of both states from one seed family.
- **Positive edge wording beats masking for state edits:** "soft painterly edges
  that blend gently into the surrounding wall" + symmetry pinned ("one leaf per
  side, neither disappears") produced zero linework artifacts in one roll.

## Masking is preservation, not invention (owner ruling, 2026-12-15)

Masking's preserve half is proven (0.00-0.06/255 outside the mask); its fill half
is model-limited. Regenerating keeps beating masked state edits because the model
paints the whole image coherently in one decode and owns its own edges, while a
masked fill must invent content that continues texture, lighting, and style across
a seam it did not choose. No feather radius fixes an invention problem, and every
cleanup pass spends another VAE hop. Invert the default:

- **Regenerate / maskless reference edit is the primary technique** for standalone
  assets and state changes. Judge at 256px for style, scale, and palette, not
  pixel identity. For state pairs (open/closed), regenerate BOTH states maskless
  from the same canon sheet and seed family so they are siblings, instead of
  masking one state onto the other.
- **Masking is for preservation:** the image is finished and one bounded thing
  changes while the rest stays pixel-identical — recolor a roof, remove a stray
  artifact, add a sign, fix one window, change hardware. Fill is simple, border
  sits on low-contrast ground, failure stays local. Masking as pure SELECTION for
  deterministic work (donor patch, recolor, warp, keying, mask_verify) is always
  in bounds; nothing is invented.
- **Mask area is not invention size.** A door is a small patch of pixels but a
  whole state change: interior, occlusion, perspective, and lighting must all be
  invented inside the hole. If the change can be described as a small delta to a
  finished image, mask it. If it describes a whole object or a whole state,
  regenerate it.
- **ComfyUI's built-in masking nodes are plumbing, not a cure.** MaskEditor,
  `Set Latent Noise Mask` + `Differential Diffusion`, `InpaintModelConditioning`,
  and `grow_mask_by` on the inpaint encode deliver a mask to a model more cleanly;
  Qwen-Image's inpaint ControlNet patch and dedicated fill models (Flux Fill)
  blend seams better. None of them remove the invention-inside-a-boundary problem,
  and the model weights are separate downloads.

### Doors: make the leaf a layer, not a fill

A door opening is a rigid transform, and deterministic transforms do not
hallucinate. Preferred route, in order:

1. **Separate layer.** Generate the building with a dark open doorway and the door
   leaf as its own sprite from the sheet; pivot and swing the leaf in Godot or
   Blender. Closed / ajar / open come from one asset, animated and reusable.
   Generation only has to nail the leaf and the hole once, separately.
2. **Maskless reference edit** of the whole building, positive edge wording,
   symmetry pinned (barn v7 pattern).
3. **Regenerate both states** from the same canon and seed family.
4. **Masked inpaint only with geometry supplied:** rough blockout of the open door
   through depth/canny ControlNet so perspective is given, not invented; mask =
   door + swing + interior + margin; differential diffusion on; crop-zoom the
   region so the model spends its pixels there. One reseed, then switch strategy.

## Case study: Workshop open door, v1->v6

Ledger lives in `docs/art/workshop-building.md` ("Open-door variants"). One line per
version: v1 geometry roll kept (open leaf, drifted materials) -> v2 stones cleared +
interior gradient -> v3 left-edge band darkened -> v4/v5 wrong-side glow removed ->
v6 gap re-textured as the hinge-side frame post in shadow. Five of the seven attempts
are archived as failures that each defined one rule above (ref-state anchoring x2,
recolor cast x2, smear-mask overlap x1, flat-slab x1).