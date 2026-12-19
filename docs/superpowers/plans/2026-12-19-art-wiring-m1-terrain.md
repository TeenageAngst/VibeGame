# M1 Terrain Finish Implementation Plan (Art Wiring, Milestone 1)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (native execution is the standing default) to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.
>
> **DDT adaptation:** This plan implements game-art behavior under Development Driven Testing (owner's standing default — AGENTS.md — and the spec's DDT clause). There are deliberately **no RED/GREEN test steps and no lock-in tests before the owner playtest**; verification steps are `dotnet build` + headless smoke. The milestone gate is the owner playtest handoff in Task 1 Step 8. Do not add a test framework.

**Goal:** Tilled plots render the generated `tilled-rows` ground art — family-matched to Influence tier with v1/v2 checkerboard — replacing the Kenney `dirtFarmland_E.png` placeholder, so no Kenney dirt is visible on the farm at any tier.

**Architecture:** `tilled-rows` becomes the fifth banked terrain in the existing `[family, terrain, variant]` ground-texture bank (`scripts/Main.cs`), and both plot texture assignment sites (`CreatePlot`, `SyncPlotVisual` in `scripts/Main.Plots.cs`) read `GroundTexture(GroundTerrain.Tilled, _influenceTier, GroundVariant(cell))`. Tier-up re-texturing arrives free through the existing `ApplyInfluenceVisuals` → `SyncPlotVisual` loop. The now-unused `_texFarmland` field is removed.

**Tech Stack:** Godot 4.7.2 Mono / C# (net8.0). No new dependencies.

**Spec:** `C:\Users\wooho\.opencode\plan\2026-12-19-art-wiring-plan.md` (owner-approved 2026-12-19) — Milestone 1 section, Global Constraints, and vetoable call #1 (grass stays unused). This plan decomposes M1 only; M2/M3 get their own task plans after M1's playtest gate.

## Global Constraints

- DDT: no lock-in tests before owner playtest; no unit-test framework added. Verification = `dotnet build` 0 warnings/0 errors + headless smoke exit 0 with 0 error lines + owner playtest (`NOTES.md:51-52` convention).
- Ground tile contract: 2:1 diamond 256×139 at y=373; `IsoGrid.TileOffset()` and `IsoGrid.TileDiamondDrop = 58f` are NOT touched by this plan (`IsoGrid.cs:43-60`).
- The 8 `grass` tiles stay unbanked and unused (vetoable call #1 — owner approved).
- `PlotModulate` (dark-brown multiplier, `Main.Plots.cs:244-245`) is NOT changed in M1. Whether generated rows read too dark under it is owner playtest feedback (DDT), not a pre-decision.
- Smoke binary on this machine (not on PATH): `C:\Users\wooho\Downloads\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe`. Use the `_console` variant — the GUI-subsystem exe writes nothing to redirected stdout. On a fresh worktree, run `--headless --editor --path . --import` first (VM-SETUP.md:54); an unimported `.godot` makes every texture load fail with "No loader found".
- Commit style follows repo log (`feat:` / `chore:` prefixes). One commit for this task.

## Review Focus

Failure modes the build/smoke cannot catch — pinned to the Task 1 playtest handoff (Step 8), since DDT forbids pre-playtest tests:

1. **Wrong family per tier:** a plot at tier N must show `ground-tilled-rows-<family(N)>` (cute/fantasy/diablo/scifi per `GroundFamilyNames`). Playtest across at least the current tier and one tier-up.
2. **scifi v2 gap:** parity-1 (v2 slot) scifi plots must silently fall back to v1 via the bank's existing null fallback — no null-texture error, no crash at tier 3.
3. **Checkerboard continuity:** adjacent plots alternate v1/v2 like adjacent ground cells; the 3×2 starter block must not read as one stamped texture.
4. **Double-darkening:** `PlotModulate`'s 0.62/0.45/0.30 multiplier was tuned for Kenney dirt; generated rows may read near-black at tiers 2–3 (ground tint eases 50% toward white there, plots keep full tint). Playtest judgment.
5. **New-till path:** player-tiled plots beyond the starter six must get the same family/parity art as starter plots, including save v3 reload mid-tier (plots rebuild via `CreatePlot`).

---

### Task 1: Bank tilled-rows and route plots

**Files:**
- Modify: `scripts/Main.cs` — `GroundTerrain` enum (:214), `GroundTerrainNames` (:217), bank comment block (:200-213), `_texFarmland` field (:223), its load line (:384)
- Modify: `scripts/Main.Plots.cs` — `CreatePlot` texture assignment (:65), `SyncPlotVisual` texture assignment (:254)
- Modify: `scripts/Main.World.cs` — `GroundTexture` doc comment (:444-449, stale "not banked" wording)

**Interfaces:**
- Consumes: existing bank machinery — `_groundFamilyTex[family, terrain, variant]` bank + load loop (`Main.cs:416-432`, auto-sizes from `GroundTerrainNames.Length`), `GroundTexture(GroundTerrain, int tier, int variant)` (`Main.World.cs:450-457`), `GroundVariant(Vector2I)` (`Main.World.cs:463`), `ApplyInfluenceVisuals` plot loop (`Main.World.cs:504-508`).
- Produces: `GroundTerrain.Tilled` (enum value 4, between `Mine` and `Exotic` — `GroundTexture` casts `(int)terrain`, so enum index must equal `GroundTerrainNames` index) and `GroundTerrainNames[4] = "tilled-rows"`. `_texFarmland` is deleted (verified 2026-12-19: only references were its declaration, its load, and the two plot sites; `IsoGrid.cs:48` mention is a historical geometry comment — leave it).

- [ ] **Step 1: Add `Tilled` to the enum and the names array**

In `scripts/Main.cs`: change `private enum GroundTerrain { Farm, Path, Forest, Mine, Exotic }` to `{ Farm, Path, Forest, Mine, Tilled, Exotic }`, and append `"tilled-rows"` to `GroundTerrainNames`. `Exotic` keeps its early return in `GroundTexture` before the cast, so its numeric value is unused. The existing bank loop banks tilled-rows automatically: v1 `ground-tilled-rows-<family>.png`, v2 via the generic `ground-tilled-rows-<family>-v2.png` pattern (only `"farm"` has the special dirt naming); `ground-tilled-rows-scifi-v2.png` does not exist on disk → `ResourceLoader.Exists` → null → existing v1 fallback. All 7 files verified on disk 2026-12-19.

- [ ] **Step 2: Route both plot texture sites through the bank**

In `scripts/Main.Plots.cs`, replace `_texFarmland` at `CreatePlot` (:65) and `SyncPlotVisual` (:254) with:

```csharp
GroundTexture(GroundTerrain.Tilled, _influenceTier, GroundVariant(cell))  // CreatePlot
GroundTexture(GroundTerrain.Tilled, _influenceTier, GroundVariant(plot.Grid))  // SyncPlotVisual
```

No new code in `ApplyInfluenceVisuals` — its existing plot loop already calls `SyncPlotVisual`, so tier-up re-texturing is inherited.

- [ ] **Step 3: Delete `_texFarmland`**

Remove the field declaration (`Main.cs`:223) and its `GD.Load` line (`Main.cs`:384). Do not touch the Kenney pack files on disk.

- [ ] **Step 4: Update the stale comments**

`Main.cs`:200-213 bank comment: tilled-rows is now banked and read by plots; grass remains on disk, unbanked. `Main.World.cs`:444-449: the "only tilled-rows/scifi lacks one, and it is not banked" sentence becomes banked-with-v1-fallback. Keep the existing prose style (owner-decision citations intact).

- [ ] **Step 5: Build**

Run: `dotnet build`
Expected: `Build succeeded.` / `0 Warning(s)` / `0 Error(s)`

- [ ] **Step 6: Headless smoke**

Run: `& "<Godot console exe>" --headless --path "$PWD" --quit-after 180` with output redirected to a log in the plan workspace; read the tail. On a fresh worktree, import first (`--headless --editor --path . --import`) — see Global Constraints.
Expected: exit 0, 0 error lines (known Vulkan/ALSA-style environment noise is acceptable per `playtest/PLAYTEST.md` precedent). A missing or misspelled tilled-rows texture path would surface here as an error — this is the step that proves all 7 bank paths resolve.

- [ ] **Step 7: Commit**

```bash
git add scripts/Main.cs scripts/Main.Plots.cs scripts/Main.World.cs
git commit -m "feat: route tilled plots through the generated tilled-rows ground bank"
```

- [ ] **Step 8: Playtest handoff (milestone gate — stop here)**

Hand off in DDT format:

```
Test this: boot the game (new game or existing save), walk to the six starter
plots; till a fresh cell with the hoe if energy allows; if a tier-up is
reachable, cross it and watch the soil.
Look for: tilled soil reads as dark furrowed rows (farm art style, not Kenney
dirt); adjacent plots subtly alternate texture; newly tilled cells match the
starter plots; a tier-up re-skins tilled soil live.
Correct looks like: no Kenney dirt anywhere on the farm; rows read as tilled
soil at 0.75 zoom. If rows read near-black/crushed under the dark plot
multiplier at higher tiers, say so — that is the PlotModulate tuning call.
```

Wait for owner confirmation before starting M2.