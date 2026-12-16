# ComfyUI Portable Toolkit

Drop-in scripts for driving a ComfyUI server for **text-to-image** and **image editing**
(MiniMax H3 workflows). No images included — this folder is tools only. Copy the whole
folder into any project and call the scripts from there.

## Contents

| File | Purpose |
|------|---------|
| `generate_image.ps1` | Text-to-image via `minimax text to image.json` |
| `generate_image_edit.ps1` | Image edit / multi-reference via `minimax image edit.json` |
| `minimax text to image.json` | ComfyUI graph for t2i (loaded by the t2i script) |
| `minimax image edit.json` | ComfyUI graph for edits (loaded by the edit script) |
| `check_size.ps1` | Reports pixel dimensions and megapixels of an image |
| `resize_max8mp.ps1` | Legacy: downscales in place to <= 8MP (only for foreign/oversized files — see hard rules) |
| `make_mask.ps1` | Generates a binary mask PNG (white = edit region, black = preserved); ellipse/rect/polygon shapes, `-Grow` dilates, `-Over` writes a red-tint placement preview over a source image |
| `mask_verify.ps1` | Verifies a masked edit against its source: preserve drift outside the mask (feather band excluded), change inside, and a diff map PNG (red = changed, blue = leak, olive = band shift) |
| `patch_composite.py` | Donor-patch composite: isolate a region from one render (polygon + feathered alpha), optionally color-match it onto a base region, composite over a target region - fixes masked-fill color/style drift deterministically (needs numpy/PIL/scipy) |
| `place_kit_piece.py` | Affine-place an isolated kit piece into a base render at explicit target corners (canon-anchored geometry; `--mirror` for the opposite iso face) |
| `warp_patch.py` | Perspective-warp a donor quad onto a target quad and composite (feathered alpha): donor pixels from another plane/state onto generated geometry |
| `recolor_region.py` | In-place affine color transfer inside a mask onto a reference region's stats (geometry untouched); ref must be clean + same lighting plane |
| `match_colors.ps1` | Pulls an image's color statistics (per-channel mean/std) onto a reference image's palette — undoes VAE color drift |
| `LESSONS.md` | The hard-won rules behind this toolkit: hop limits, no-resize policy, 4MP iteration, masking dos/don'ts, color drift |
| `MULTI_PASS_PLAYBOOK.md` | Reference for CHAINS (state changes, donors, artifacts): failure-class -> tool map, the 10 rules, chain recipe, tool caveats |
| `SMOKE_TEST_RESULTS.md` | Executed review-checklist results + runtime bugs found (mask_verify compile fix, make_mask param collision, server-500 behavior) |

## Requirements

- A reachable ComfyUI server (default `http://localhost:8188`, override with `-Server`).
- The server's custom-node set must match the graphs' node types. Validated against
  ComfyUI Desktop 0.49.1 (frontend 1.61.21). If queueing fails with missing node types,
  compare `/object_info` on both servers.
- Windows PowerShell 5.1+ and `curl.exe` (used by the edit script for multipart upload).

## Usage

Text-to-image:

```powershell
.\generate_image.ps1 -Prompt "one detailed English caption paragraph" -Aspect "16:9"
```

- `-Prompt` (required): write it as a single detailed caption paragraph.
- `-Aspect`: exactly one of `1:1, 2:3, 3:2, 3:4, 4:3, 9:16, 16:9, 21:9`
  (the graph's ResolutionSelector supports only these; `5:4`/`4:5` are rejected up front).
- Output: `generated_<seed>.png` next to the script.

Image edit / multi-reference:

```powershell
.\generate_image_edit.ps1 -Prompt "..." -Source <path> [-Source2 <path>] [-Mask <path>] [-Feather N] [-Width N -Height N] [-DryRun]
```

- `-Mask`: optional binary mask (white = edit region, black = preserved). It is resized at
  runtime to the exact canvas size and does double duty: it steers the model via a latent
  noise mask, AND an `ImageCompositeMasked` node composites the original pixels back over
  the result outside the mask — so everything outside the mask is pixel-exact from the
  source (colors and style included; drift cannot accumulate there). Build one with
  `make_mask.ps1`:

```powershell
.\make_mask.ps1 -Out mask.png -Width 2112 -Height 3744 -Shape ellipse -X 1056 -Y 2400 -RX 900 -RY 600
```

  (X/Y = center, RX/RY = radii in canvas pixels; `rect` shape uses RX/RY as half-extents.)
- `-Feather N`: optional blur radius (1-31) applied to the mask for the final composite, so
  the edit blends over a soft band instead of a hard seam. The noise mask that steers the
  model keeps its hard edge. 0 (default) = no feather. Place mask borders over
  low-contrast areas — borders crossing high-contrast edges show seams even feathered.
- `-DifferentialDiffusion [-DDStrength N]`: wraps the model in ComfyUI's Differential
  Diffusion so denoising is mask-aware (per-pixel denoise strength) instead of one global
  pass; gives the sampler context continuity across the mask border. Requires `-Mask`
  (DD reads the region from the latent noise mask). Client-side graph patch; nothing is
  installed on the server.
- Up to 2 reference images (`-Source` -> `image_1`, `-Source2` -> `image_2`).
- Cite references in the prompt as `<Picture 1>`, `<Picture 2>`, ...
- `-Width`/`-Height` must be given together or not at all; default canvas follows `-Source`.
  **Incompatible with `-Mask`** (the script refuses the combination — the mask and the
  preserve-composite stay tied to the source-derived canvas).
- `-DryRun` builds and prints the payload without queueing (inputs are still uploaded).
- Output: `edited_<seed>.png` next to the script.

Both scripts print the seed; the seed is in the output filename.

## Hard rules baked into the toolkit

- **Prompt enhancer (PE) is OFF** — pinned false at runtime by both scripts (the t2i graph
  ships with its switch node set true; the scripts override it). Write the full detailed
  caption yourself; do not rely on PE.
- **Never resize workflow outputs**: the graphs round dimensions UP to multiples of 32, so
  an 8MP request returns ~8.29MP — that is "close enough" and must ship as-is. Downscaling
  resamples and softens the detail that makes renders good. Run `.\check_size.ps1 -Path <out>`
  for reporting only; keep `resize_max8mp.ps1` for foreign/oversized files only.
- **Iterate at 4MP, hero at 8MP**: `-Megapixels 4` fits low-VRAM GPUs without shared-RAM
  spill and is much faster for prompt/content iteration; do the final roll at 8.
- **Minimize chained hops**: every generation re-decodes the whole image — colors drift
  warm/saturated and texture softens with each hop. Keep chains to 1-2 edits from a clean
  canonical base; rescue drifted colors with `match_colors.ps1`. See `LESSONS.md`.

## Notes

- Scripts are self-contained: workflows load relative to the script location, so moving
  the folder is safe.
- Outputs land next to the scripts; move them into your project's artifact folder as needed.
- Edit script retries the queue twice on transient failures and polls history up to 30 min.