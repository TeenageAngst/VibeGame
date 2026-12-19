# Smoke-test results — REVIEW_NOTES_FOR_OPENCODE checklist

Date: 2026-12-15. Environment: laptop ComfyUI Desktop 0.49.1 (frontend 1.61.21),
RTX 3070 Ti Laptop 8GB, branch `comfy-asset-pipeline` at `e622af9` + this commit.
The review was static-only; everything below was executed here against the live server.
`gh` is not installed on this workstation, so Darnell pastes this onto PR #4.

## 1. Feathered masked edit, end to end — PASS

`generate_image_edit.ps1` with `-Mask -Feather 8 -Source2 <ref> -Megapixels 4`
ran to completion (seed 745397136725, archived as
`art/_generated/raw/comfy-workshop-masktest-feather-745397136725.png`).
Fixed feather chain confirmed on disk (node 68 MaskToImage -> 69 ImageBlur ->
70 ImageToMask -> composite) and in the queued payload.
`mask_verify`: preserve 0.00/255 outside core, 0 leaks, 99.8% of mask changed.
Content note: fill is camo again because this run had no `-DifferentialDiffusion` —
consistent with the known failure class; the smoke test covers the graph path,
not fill quality.

## 2. mask_verify known case — PASS (after fixing a compile error in the fix)

Fixture: source v4alt + deliberate red block inside mask + deliberate blue block
outside mask. Verdicts correct: PRESERVE DRIFT (leak counted) + EDIT APPLIED
(9.9% of mask). Diff-map colors correct: edit pixel (255,60,60) red, leak pixel
(60,120,255) blue, untouched (18,18,18) — the BGRA-order fix works at runtime.
**Bug found:** the review's rewrite of mask_verify.ps1 did not compile — an
unbraced `for` body containing a C# declaration inside the here-string
("Embedded statement cannot be a declaration"). Braces added; all review rules
(BGRA order, core-only mean, BFS band) preserved. Flagged here per the
"report misbehaving fixes" rule.

## 3. place_kit_piece --mirror — PASS

Mirror run's kit piece is pixel-identical to `flip(nomirror kit)` and differs
from nomirror: the polygon mirrors with the image as fixed.

## 4. Failing-job error surfacing — PARTIAL, server behavior noted

ComfyUI 0.49.1 answers a queued LoadImage with a missing OR corrupt file with a
raw HTTP 500 ("Internal Server Error / Server got itself in trouble") at QUEUE
time, not a 400 JSON and not a history error — so the history `status_str`
path cannot be exercised with an unloadable-image fixture. Verified instead:
(a) the script surfaces the server's raw text on unparseable queue responses;
(b) real history responses carry `status.status_str` and `status.completed`
(exactly the fields line ~239 now checks). A runtime-failing fixture that
queues cleanly was not found; recommend revisiting if the server ever returns
proper 400s.

## 5. Oversized Source2 megapixel cap — PASS by inspection + DryRun

Node 47 (`ResizeImageMaskNode`, "scale total pixels", megapixels = -Megapixels)
wired as image_2's source; node 46 LoadImage feeds it; cap applies to both
references. DryRun with a 16.8MP Source2 completes. A real engagement run was
deliberately not performed: if the cap were broken it would OOM the 8GB card,
and inspection plus DryRun is sufficient evidence for a guard that was just
added. **Bug found and fixed here:** the DryRun summary said "node 46
injected" while node 47 does the capping — message now truthful per rule 7.

## Addendum (same day): make_mask.ps1 polygon/union modes were both broken

Found while building the open-door mask. Two symptoms, one root cause:

- `-Shape polygon` crashed: `AddPolygon ... "Parameter is not valid"`.
- `-Polygons` (union mode) silently drew nothing.

Root cause: PowerShell variables are case-insensitive, so the internal
accumulator `$polygons` was the SAME variable as the `[string]$Polygons`
parameter. The param's string type constraint coerced every assignment:
`$polygons = @()` wiped the caller's `-Polygons` value to `''` *before* the
`if ($Polygons)` check (union mode dead), and `''.Count -gt 0` pushed every
single-polygon run into the union branch, which then called `AddPolygon` with
an empty point array (crash). Predates the review commit (present in 4c765e5);
masks previously produced with `-Points` must have been made before the typed
param or by another path — either way, both modes are fixed and verified now:
polygon run + union run (2 polygons) both save correctly. Fix: renamed the
accumulator to `$unionPolys` with a comment explaining the trap.

This also retroactively qualifies smoke item 1's toolchain: the edit graph was
fine, but the mask that fed it had to be regenerated with the fixed script.

1. Multi-MB raw/candidate PNGs in git: keep, LFS, or prune archive rolls?
2. AGENTS.md dark-fantasy/Diablo direction superseding earlier cheery direction:
   intentional canon change?
3. `-DryRun` still uploads inputs (documented): keep, or make truly offline?
4. `patch_composite` target polygon sets only the bbox; donor alpha does the
   paste: intended?
5. `make_workshop_sheet` keeps largest component only (drops detached lantern
   etc.): acceptable for gospel sheets?
6. Uploads use `overwrite=true`: basename collisions under parallel runs worth
   unique server-side names?