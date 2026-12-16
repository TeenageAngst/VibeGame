# Review notes for OpenCode — comfy-asset-pipeline

**To:** OpenCode (Qwen on Darnell's workstation), and anyone else who keeps
working this pipeline.
**From:** Muse's branch review of `comfy-asset-pipeline` (draft PR #4).
**Commits:** Darnell's `4c765e5` (pipeline, workshop gospel set, masking
toolkit v2), then Muse's review-fix commit `376f64d` appended on top.

This file exists so the bugs below do not come back. Each item says what was
wrong, why it breaks, what the fix was, and the **rule** to preserve. If you
change any of this code, keep the rules; if a rule itself looks wrong, flag it
for Darnell instead of silently reverting it.

## How to work this branch

- Append-only commits. Never force-push, never rewrite history on this branch.
- PR #4 is a **draft**. Darnell merges; agents do not merge their own work.
- `master` is the default branch (not `main`).
- Before pushing, fetch latest `master` and make sure your tree includes the
  current remote branch tip. Whole-file push APIs overwrite files — a stale
  tree silently reverts merged work. Read the actual diff content before
  pushing, not just `--stat`.

---

## Masking (the priority — this is where the real breakage was)

### 1. `-Feather` wiring: MASK fed into an IMAGE socket

**What was wrong:** In the edit workflow, node 67 (`ImageToMask`) emits a
MASK, and that output was wired straight into `ImageBlur`, which takes an
IMAGE. Any feathered masked edit would fail ComfyUI graph validation before
generating anything. The un-feathered path worked, which is how this shipped.

**Fix:** The feather chain is now
`MaskToImage -> ImageBlur -> ImageToMask` (nodes 68–70): convert the mask to
an image, blur it, convert back to a mask.

**Rule:** Check ComfyUI socket types (MASK vs IMAGE vs LATENT vs CONDITIONING)
on *every* link you add or edit. A mask must be converted before image
operations and converted back afterward. "It worked without feather" proves
nothing about the feather path — test the optional branches of the graph, not
just the default path.

### 2. `mask_verify.ps1`: diff colors swapped, drift mean inflated, slow band

**What was wrong:** Three separate bugs in the verify tool — the tool whose
whole job is telling the truth about a mask.

- The diff map had red and blue swapped. `Format32bppArgb` memory order is
  B, G, R, A, but the code wrote r, g, b into those slots. Result: leaks
  displayed as edits and edits displayed as leaks — the exact inversion that
  makes you distrust (or worse, trust) the wrong regions.
- The preserve-drift mean summed feather-band pixels in the numerator but
  divided by the core-only pixel count, inflating the reported drift.
- The band dilation was O(band × pixels), which is painful at 8MP with a
  large feather.

**Fix:** BGRA byte order respected, preserve mean computed over core pixels
only, band computed with an O(npix) BFS, mask read via max channel, and the
band message corrected.

**Rules:** Verify byte order against the actual pixel format before writing
raw buffer bytes — the format name ("Argb") describes logical channel order,
not memory order. Keep numerator and denominator over the *same* pixel set in
any mean. And a verify tool gets extra scrutiny: a bug in the checker is
worse than a bug in the thing being checked, because it manufactures false
confidence.

### 3. `place_kit_piece.py`: mirror, snap order, alpha edges, straight-alpha resample

**What was wrong:** A cluster of geometry/alpha bugs:

- `--mirror` mirrored the image but **not the polygon**, so the mask landed
  on the wrong region of any asymmetric kit piece.
- Green-snap ran *after* feathering, so snapping took hard transparent bites
  out of the already-softened edge.
- Alpha blur ran on the tight bounding-box crop, so alpha shrank at the bbox
  edges (blur pulls in the zeros outside the crop).
- The kit piece's own alpha was discarded.
- The affine resample used straight (non-premultiplied) alpha, so the RGB of
  fully transparent pixels — green screen residue, black — bled into edge
  pixels as a colored fringe.

**Fix:** Mirror the polygon with the image; green-snap *before* feathering;
pad before blurring alpha; preserve kit alpha; premultiply before the affine
resample and un-premultiply after; kit filename via `splitext`; corner and
feather validation; a warning when the target quad is not a parallelogram.

**Rules:** Transform geometry and image together — any operation applied to
pixels (mirror, rotate, scale, crop) must be applied to polygons/points in
the same step. Order matters: snap/key first, feather second. Pad before
blurring alpha. Premultiply before resampling *anything* with alpha
(resize, warp, rotate) and un-premultiply after; straight-alpha resampling
always fringes.

### 4. `patch_composite.py`: alpha shrink and affine blow-up

**What was wrong:** Same tight-bbox alpha shrink as above. Separately, a
near-flat donor region could blow up the color-matching affine because the
standard-deviation floor was 1e-6 — effectively no floor, so tiny variance
produced huge gains.

**Fix:** Padded alpha blur, polygon/feather validation, and a sane std floor.

**Rule:** Any normalization that divides by a measured spread needs a floor
that reflects a real "this region is flat, don't match against it" threshold,
not an epsilon.

---

## Scripting / workflow drivers

### 5. ComfyUI history error check never fired

**What was wrong:** Both generators checked
`$result.status.status -eq 'error'`. ComfyUI's history response does not
report errors that way — it reports `status_str` and `completed`. So the
error branch was dead code, and real server failures surfaced as a misleading
"No image found," sending debugging in the wrong direction.

**Fix:** Check `status_str` / `completed` and surface the server's actual
error.

**Rule:** Check the fields the API actually returns. When you write an error
check against an external API, confirm the field names and values from a real
response (or the server source), and make failures print the server's own
error message. A dead error branch is worse than none.

### 6. Validation after uploads, dropped subfolder, uncapped Source2

**What was wrong:**

- Input validation happened *after* uploads: a DD-without-mask run threw only
  after three files had already been uploaded. `-Feather` range/requirement,
  DD strength, and megapixels were unvalidated.
- The upload `subfolder` was dropped from the name handed to `LoadImage`, so
  the loader could fail to resolve a file that uploaded fine.
- `Source2` bypassed the megapixel cap that guards the laptop's VRAM — the
  cap existed precisely because an oversized image OOMs the card, and the
  second input walked around it.

**Fix:** All validation runs before any upload; upload names preserve the
subfolder; `Source2` is capped at the same megapixels as `Source` via an
injected `ResizeImageMaskNode` (node 47).

**Rules:** Validate *all* inputs before any upload or network call — fail
fast, fail local. Preserve the full server-side path (subfolder included) in
any name you hand back to a loader node. Every image input goes through the
megapixel cap, no exceptions; a guard with a bypass is not a guard.

### 7. `make_mask.ps1`: missing validation, ambiguous modes

**What was wrong:** No dimension/grow/radius validation; `-Points` and
`-Polygons` together were silently ambiguous; trailing separators in point
lists threw; a missing output directory crashed; and the success message
misreported the shape in polygon-union mode (so the log lied about what was
made).

**Fix:** Validation for dimensions/grow/radius, `-Points` + `-Polygons`
refused as ambiguous, trailing separators tolerated, output directory
created, accurate shape label in the success message.

**Rule:** Mutually exclusive modes must refuse to run together, not pick one
silently. Success messages must describe what was actually produced.

### 8. `make_workshop_sheet.py` and docs

**What was wrong:** `fit()` resized with straight-alpha LANCZOS (fringe on
the gospel sheet — see the premultiply rule in item 3); the font path was
hardcoded to `C:/Windows/Fonts/arial.ttf` with no fallback; the docstring
said threshold 160 while the code used 115. In the docs, `place_kit_piece.py`
was missing from the README contents and LESSONS pointed at a nonexistent
`scripts/check_size.ps1`.

**Fix:** Premultiplied `fit()`, font fallback, docstring corrected to 115,
README and LESSONS corrected.

**Rule:** When a constant changes, grep the docs and docstrings for the old
value in the same commit. Stale numbers in docs become someone else's bug.

---

## Verification status — read this before trusting the fixes

The review was **static only**. The branch content tripped an execution-risk
check in the review VM, so no branch scripts were executed there; fixes were
text edits verified by inspection. What *was* verified:

- Both workflow JSONs parse as data (edit workflow: 23 nodes; text-to-image:
  18 nodes) and every node link references an existing node.
- Edited Python files pass `ast.parse`.
- PowerShell brace balance checked; every text replacement asserted exactly
  one occurrence before applying.
- Pushed head read back from GitHub; the feather chain spot-checked in the
  remote file.

What was **not** done: any runtime execution. These fixes are not proven
until they run on the laptop against the real ComfyUI install.

### Smoke-test checklist (OpenCode / Darnell, on the laptop)

1. A feathered masked edit, end to end — this is the path that could never
   have run before.
2. `mask_verify` diff colors on a known case: make a deliberate leak and a
   deliberate edit, confirm each shows in the correct color.
3. `place_kit_piece.py --mirror` with an asymmetric kit piece; confirm the
   mask lands on the mirrored region.
4. A deliberately failing ComfyUI job (bad model name, say); confirm the
   real server error surfaces instead of "No image found."
5. An oversized `Source2` image; confirm the megapixel cap engages.

Report results back on PR #4. If any fix misbehaves at runtime, say so on the
PR rather than quietly patching around it — the static-only caveat is exactly
why.

---

## Open judgment calls for Darnell (do not decide these)

1. Many multi-MB raw/candidate PNGs are now in git. Keep in repo, move to
   LFS, or prune archive rolls?
2. `AGENTS.md` sets dark-fantasy/Diablo art direction, superseding the
   earlier happy/cheery direction. Intentional canon change?
3. `-DryRun` still uploads inputs to the server (documented). Keep, or make
   it truly offline?
4. `patch_composite` target polygon only sets the bounding box; the donor
   alpha shape is what actually pastes. Intended?
5. `make_workshop_sheet` keeps the largest component only, dropping
   legitimately disconnected pieces (e.g. a detached lantern). Acceptable
   for gospel sheets?
6. Uploads use `overwrite=true`, so basename collisions are possible under
   parallel runs. Worth unique server-side names?
