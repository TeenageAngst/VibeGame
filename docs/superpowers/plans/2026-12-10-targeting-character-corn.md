# Targeting, Porcelain Android, and Unified Corn Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make E act on one facing-aware highlighted target, replace the static farmer with the animated Porcelain Android, and collapse corn and seeds into one item.

**Architecture:** Add a `Main.Targeting.cs` partial that scores plots, NPCs, gather nodes and critters each frame, plus a `Main.Highlight.cs` partial for the ground ring and action label. Replace the player's `Sprite2D` with an `AnimatedSprite2D` whose `SpriteFrames` are built at startup from the Grab3D 2x sheets. Change the inventory to one corn item, with a version-2 save migration.

**Tech Stack:** Godot 4.7.2 Mono, C# / .NET 8, System.Text.Json saves, PowerShell for vendoring the CC0 art pack.

**Spec:** `docs/superpowers/specs/2026-12-10-targeting-character-corn-design.md`

## Global Constraints

- **DDT:** Do not write automated tests before the user playtests and confirms behaviour. Each task's verification is `dotnet build`, a headless Godot smoke run, and the listed in-game checks.
- Godot binary: `C:\Users\wooho\Downloads\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe` (not on PATH).
- Keys are literal `Keycode` checks in `Main._UnhandledInput`; there is no `[input]` section in `project.godot`.
- All new targeting math uses `GlobalPosition`. `World` has no transform, but existing code mixes local and global positions.
- Player tuning: `Speed = 180`, `InteractRange = 165`, `TalkRange = 150`, `SwingRange = 165`, camera zoom 0.75.
- Android: 2x sheets, 256×256 frames, walk 12 frames at 12 fps, idle 1 frame, scale 1.45, offset `(0, -80)`, no baked shadow.
- Economy: start with 1 corn and 10g; corn buys at 10g, sells at 8g; strange corn buys at 30g, sells at 24g; normal harvest 2 (+1 sturdy hoe); strange harvest 1 (+1 hoe); eating corn gives +25 energy and no seed.
- `SaveData.CurrentVersion` becomes 2. Version-1 saves add `Seeds` into `Corn` and `StrangeSeeds` into `ExoticCorn`.
- Do not revert or overwrite the pre-existing uncommitted work. Task 0 snapshots it before changes begin.
- Do not animate villagers or critters in this slice. Do not add mouse aiming, click-to-move, auto-walk, or a second action key.

## Review Focus

- **E with nothing in range:** pressing E must do nothing, not fall back to the nearest object of any kind. Owner: Task 4 playtest check 1.
- **Two targets, opposite sides:** the target in front must win even when the one behind is closer. Owner: Task 4 playtest check 2.
- **Growing plot underfoot vs ready plot in front:** the ready plot must win; a growing plot is only shown when nothing actionable is in range. Owner: Task 4 playtest check 4.
- **Shift+E with no strange corn:** it must not spend normal corn or plant anything. Owner: Task 4 playtest check 9.
- **Loading a version-1 slot:** the slot must load and its old seed counts must appear as corn, not be rejected. Owner: Task 3 playtest check 6.

---

### Task 0: Snapshot the current working tree

**Files:**
- Modify: `project.godot`

**Interfaces:**
- Consumes: nothing.
- Produces: a clean baseline commit so every later task's diff is reviewable.

- [ ] **Step 1: Confirm the pre-existing state**

Run: `git status --short`
Expected: modified `project.godot`, `scenes/Main.tscn`, `scripts/Main.Critters.cs`, `scripts/Main.cs`, plus untracked art and the design doc.

- [ ] **Step 2: Remove the stray BOM key from `project.godot`**

Under `config_version=5`, delete the duplicated line:
```text
"ï»¿config_version"=5
```
Leave the rest of the file untouched.

- [ ] **Step 3: Build the baseline**

Run: `dotnet build`
Expected: `Build succeeded` with 0 errors.

- [ ] **Step 4: Commit the baseline**

```bash
git add -A
git commit -m "chore: snapshot current farm state before targeting and character work"
```

- [ ] **Step 5: Verify the tree is clean**

Run: `git status --short`
Expected: no output.

---

### Task 1: Vendor the Grab3D pack and extract the Android sheets

**Files:**
- Create: `art/_packs/grab3d-character-sprites/*.zip` (20 files)
- Create: `art/_packs/grab3d-character-sprites/LICENSE.txt`
- Create: `art/_packs/grab3d-character-sprites/README.md`
- Create: `art/_generated/clean/android/android_iso_walk.png`
- Create: `art/_generated/clean/android/android_iso_idle.png`
- Create: `art/_generated/clean/android/LICENSE.txt`
- Create: `art/_generated/clean/android/README.md`

**Interfaces:**
- Consumes: network access.
- Produces: `res://art/_generated/clean/android/android_iso_walk.png` and `..._idle.png` for Task 2.

- [ ] **Step 1: Download all 20 character ZIPs**

Run from `D:\VibeGame` in PowerShell:
```powershell
$root = "art/_packs/grab3d-character-sprites"
New-Item -ItemType Directory -Force -Path $root | Out-Null
$slugs = @(
  "witch", "astronaut", "dwarf", "teen", "elderly-woman",
  "elf", "king", "queen", "goblin", "orc",
  "cyborg", "android", "alien-grey", "mannequin", "chef",
  "farmer", "child", "wizard", "nurse", "robot"
)
foreach ($slug in $slugs) {
  $dest = Join-Path $root "character-sprites-8-directions-$slug.zip"
  if (-not (Test-Path $dest)) {
    Invoke-WebRequest -Uri "https://grab3d.com/dl/2d/character-sprites/character-sprites-8-directions-$slug.zip" -OutFile $dest
  }
}
Get-ChildItem $root -Filter *.zip | Measure-Object -Property Length -Sum
```
Expected: `Count : 20`, total around 262 MB. Re-run the loop once if a download failed.

- [ ] **Step 2: Extract only the Android 2x walk/idle sheets plus license and readme**

```powershell
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = "art/_packs/grab3d-character-sprites"
$out = "art/_generated/clean/android"
New-Item -ItemType Directory -Force -Path $out | Out-Null
$zip = [System.IO.Compression.ZipFile]::OpenRead("$root\character-sprites-8-directions-android.zip")
$files = @(
  "character-sprites-8-directions-android/sheets/2x/android_iso_walk.png",
  "character-sprites-8-directions-android/sheets/2x/android_iso_idle.png",
  "character-sprites-8-directions-android/LICENSE.txt",
  "character-sprites-8-directions-android/README.md"
)
foreach ($name in $files) {
  $entry = $zip.Entries | Where-Object FullName -eq $name
  [System.IO.Compression.ZipFileExtensions]::ExtractToFile(
    $entry,
    (Join-Path $out ([System.IO.Path]::GetFileName($name))),
    $true)
}
$zip.Dispose()
Copy-Item "$out\LICENSE.txt" "$root\LICENSE.txt" -Force
```

- [ ] **Step 3: Write the pack README**

Create `art/_packs/grab3d-character-sprites/README.md` with:
```markdown
# Grab3D — Character Sprites, 8 Directions

Source: https://grab3d.com/sprites/character-sprites/
License: CC0 1.0 (see LICENSE.txt)
20 character ZIPs, one per character. The game extracts only the 2x
walk and idle sheets for the android into
art/_generated/clean/android/.

To swap the player character: extract
sheets/2x/<slug>_iso_walk.png and sheets/2x/<slug>_iso_idle.png from
that character's ZIP into art/_generated/clean/<slug>/, then change
Grab3dCharacter.Build("android") to the new slug.
```

- [ ] **Step 4: Verify the assets**

```powershell
Get-ChildItem art/_packs/grab3d-character-sprites -Filter *.zip | Measure-Object | Select-Object Count
Test-Path art/_generated/clean/android/android_iso_walk.png
Test-Path art/_generated/clean/android/android_iso_idle.png
```
Expected: `Count 20`, then `True`, `True`.

- [ ] **Step 5: Build and commit**

Run: `dotnet build`
Expected: `Build succeeded`.

```bash
git add art/_packs/grab3d-character-sprites art/_generated/clean/android
git commit -m "art: vendor Grab3D character pack and Android sheets"
```

---

### Task 2: Animated Porcelain Android player

**Files:**
- Create: `scripts/Grab3dCharacter.cs`
- Modify: `scenes/Main.tscn:1-11,66-69`
- Modify: `scripts/Main.cs:140-148,227-232,341-346,473-532`

**Interfaces:**
- Consumes: `res://art/_generated/clean/android/android_iso_walk.png` and `..._idle.png`.
- Produces: `Grab3dCharacter.Build(string slug) -> SpriteFrames` and `Grab3dCharacter.FacingNames`.

- [ ] **Step 1: Create `scripts/Grab3dCharacter.cs`**

Define:
```csharp
public static class Grab3dCharacter
{
    public static readonly string[] FacingNames =
        { "e", "se", "s", "sw", "w", "nw", "n", "ne" };

    private static readonly string[] SheetRows =
        { "s", "sw", "w", "nw", "n", "ne", "e", "se" };

    public static SpriteFrames Build(string slug);
}
```
`Build` must:
- Load `res://art/_generated/clean/{slug}/{slug}_iso_walk.png` and `{slug}_iso_idle.png`.
- For each of the eight `FacingNames`, create `walk_{direction}` with 12 `AtlasTexture` frames. Frame `col` is `new Rect2(col * 256, row * 256, 256, 256)`, where `row = Array.IndexOf(SheetRows, direction)`.
- Create `idle_{direction}` with one `AtlasTexture` at `new Rect2(0, row * 256, 256, 256)`.
- Set speed 12 on every animation; loop `walk_*` and do not loop `idle_*`.
- Remove the default `"default"` animation if present.
- Return the `SpriteFrames`.

- [ ] **Step 2: Replace the player body node in `scenes/Main.tscn`**

Remove the `farmer-s.png` `ext_resource` and change `load_steps` from 11 back to 10. Replace the `Body` node with:
```text
[node name="Body" type="AnimatedSprite2D" parent="World/Player"]
centered = true
offset = Vector2(0, -80)
scale = Vector2(1.45, 1.45)
```
Keep the `Shadow`, `CollisionShape2D` and `Camera2D` nodes unchanged.

- [ ] **Step 3: Wire the animation in `Main.cs`**

- Change `_playerBody` to `AnimatedSprite2D` and delete `_texPlayer` and `_walkPhase`.
- In `_Ready`, after `_playerBody = GetNode<AnimatedSprite2D>("World/Player/Body");`, add:
```csharp
_playerBody.SpriteFrames = Grab3dCharacter.Build("android");
_playerBody.Play($"idle_{Grab3dCharacter.FacingNames[_playerFacing]}");
```
- Delete the `playerDirs` / `_texPlayer` load block.
- Add:
```csharp
private void PlayFacingAnimation(bool moving)
{
    var name = (moving ? "walk_" : "idle_")
        + Grab3dCharacter.FacingNames[_playerFacing];
    if (_playerBody.Animation.ToString() != name)
        _playerBody.Play(name);
}
```
- In `HandleMove`, when moving, only update `_playerFacing` and call `PlayFacingAnimation(true)`; when stopped, call `PlayFacingAnimation(false)`. Remove the `_walkPhase` sine bob and all `_playerBody.Position` writes. Do not restart the walk clip on every frame.

- [ ] **Step 4: Verify no runtime farmer reference remains**

Run: `grep -Rni "farmer-" scripts scenes`
Expected: no matches.

Run: `dotnet build`
Expected: `Build succeeded` with 0 errors.

- [ ] **Step 5: Headless smoke run**

```powershell
& "C:\Users\wooho\Downloads\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --headless --path "D:\VibeGame" --quit-after 180
```
Expected: exits normally; no `ERROR` or unhandled-exception lines.

- [ ] **Step 6: Commit**

```bash
git add scripts/Grab3dCharacter.cs scenes/Main.tscn scripts/Main.cs
git commit -m "feat: replace farmer with animated Porcelain Android"
```

**Playtest check:** Walk in all eight directions. The walk cycle loops, stops into idle, and the feet stay on the shadow line. No farmer appears. If the feet float or sink, adjust only the node offset before proceeding.

---

### Task 3: Unified corn and version-2 save migration

**Files:**
- Modify: `scripts/Main.cs:26-31,94-112,399-471,534-617`
- Modify: `scripts/Main.Plots.cs:99-193`
- Modify: `scripts/Main.Gathering.cs:106-119`
- Modify: `scripts/Main.Critters.cs:303-350`
- Modify: `scripts/Main.Npcs.cs:214-252,303,312,315,323`
- Modify: `scripts/Main.Shop.cs:6,59,68-76,104-130,150-155`
- Modify: `scripts/Main.Menu.Bag.cs:14-18`
- Modify: `scripts/Main.Menu.Craft.cs:29-33`
- Modify: `scripts/Main.Menu.Quests.cs:18-21`
- Modify: `scripts/Main.Menu.Help.cs:18`
- Modify: `scripts/SaveData.cs:12-25`
- Modify: `scripts/Main.Menu.Save.cs:231-248,253-311,315-437`

**Interfaces:**
- Consumes: nothing from Task 2 except the build.
- Produces: `TryPlant(Plot plot, bool preferExotic)`, `TryHarvest(Plot plot)`, `TryBuyCorn()`, `BuyCornGold = 10`, `SellExoticGold = 24`, `ShopStrangeCornGold = 30`, and save version 2.

- [ ] **Step 1: Change the inventory fields and constants**

In `Main.cs`:
- `StartGold` stays 10.
- `SellCornGold` stays 8; `SellExoticGold` becomes 24.
- Replace `BuySeedGold = 5` with `BuyCornGold = 10`.
- Replace `ShopStrangeSeedGold = 30` with `ShopStrangeCornGold = 30`; delete `ShopCornGold`.
- Delete `_seeds` and `_strangeSeeds`; set `private int _corn = 1;`.

- [ ] **Step 2: Change the player actions**

`TryEat`:
```csharp
if (_corn <= 0) { Flash("No corn to eat."); return; }
_corn--;
_energy = Mathf.Min(MaxEnergy, _energy + 25);
Flash("Ate corn (+25 energy).");
```

Replace `TryBuySeed` with `TryBuyCorn`:
```csharp
if (_gold < BuyCornGold) { Flash($"Not enough gold. Corn costs {BuyCornGold}g."); return; }
_gold -= BuyCornGold;
_corn++;
Flash("Bought corn.");
```
Update the `B` handler to call `TryBuyCorn()`.

`TrySell`/`TrySellOne` keep their shape; strange corn now pays `SellExoticGold` (24).

- [ ] **Step 3: Rewrite planting and harvesting in `Main.Plots.cs`**

Replace `TryPlantOrHarvest()` with:
```csharp
private void TryPlantOrHarvest(bool preferExotic)
{
    var plot = NearestPlot();
    if (plot == null) return;
    switch (plot.State)
    {
        case PlotState.Empty: TryPlant(plot, preferExotic); break;
        case PlotState.Ready: TryHarvest(plot); break;
        case PlotState.Growing: Flash("It's still growing..."); break;
    }
}
```
Add:
```csharp
private bool StartCrop(Plot plot, CropKind kind)
{
    if (!SpendEnergy(PlantEnergyCost)) return false;
    plot.Kind = kind;
    plot.State = PlotState.Growing;
    plot.Timer = GrowSeconds;
    SyncPlotVisual(plot);
    return true;
}

private void TryPlant(Plot plot, bool preferExotic)
{
    if (preferExotic)
    {
        if (_exoticCorn <= 0) { Flash("No strange corn to plant."); return; }
        if (!StartCrop(plot, CropKind.Exotic)) return;
        _exoticCorn--;
        Flash("Planted strange corn. The soil darkens a little.");
        return;
    }
    if (_corn > 0)
    {
        if (!StartCrop(plot, CropKind.Normal)) return;
        _corn--;
        Flash("Planted corn.");
        return;
    }
    if (_exoticCorn > 0)
    {
        if (!StartCrop(plot, CropKind.Exotic)) return;
        _exoticCorn--;
        Flash("Planted strange corn. The soil darkens a little.");
        return;
    }
    Flash("No corn to plant. Buy corn (10g).");
}

private void TryHarvest(Plot plot)
{
    if (!SpendEnergy(HarvestEnergyCost)) return;
    HarvestPlot(plot, byHelper: false);
}
```
Update the E handler in `Main.cs` to call `TryPlantOrHarvest(key.ShiftPressed)`.

In `HarvestPlot`, replace the single yield line with:
```csharp
var baseYield = plot.Kind == CropKind.Exotic ? 1 : 2;
var yield = baseYield + (_hasSturdyHoe ? HoeBonusYield : 0);
```
Normal harvests yield 2 (3 with the hoe); strange harvests yield 1 (2 with the hoe). Keep the existing messages and Influence gain.

- [ ] **Step 4: Change the other corn sources**

- `Main.Gathering.cs` starbloom: `_exoticCorn++;` and flash `"Gathered a rare starbloom. It folds into strange corn."`
- `Main.Critters.cs` kill drop: `_exoticCorn++;` and flash `"The {name} drops strange corn! (Respawns in 20s.)"`
- `Main.Npcs.cs` Pip's completion: `_exoticCorn++;`, flash/print `+1 strange corn`. Update Pip's dialogue and offer text from "strange seed" to "strange corn", and Mabel's "overcharges for seed" to "overcharges for corn".
- `Main.Menu.Quests.cs`: Pip's reward line becomes `"Reward: 1 strange corn"`.

- [ ] **Step 5: Update Bram's shop**

`ShopItemsText` becomes:
```text
1  Corn          10g
2  Strange corn  30g

S  Sell: corn {CornSellPrice()}g · strange corn 24g · wood 3g · berries 2g · stone 3g · ore 6g

1 / 2 buy  ·  S sell  ·  Esc close
```
Keep Bram's quest lines unchanged.

`ShopBuy` supports only 1 and 2:
```csharp
1 => (BuyCornGold, "corn"),
2 => (ShopStrangeCornGold, "strange corn"),
```
Case 1 adds `_corn`, case 2 adds `_exoticCorn`. Remove key 3 from `ShopBuy`, from `Main.cs`'s `_shopOpen` block, and from the shop footer/help.

Update the subtitle to `"Coin for corn, corn for soil, and no questions asked about the strange stuff."`

`UpdateShopUi` drops the seed counters:
```csharp
_shopGold.Text = $"Gold: {_gold}g  ·  Corn: {_corn}  ·  Strange corn: {_exoticCorn}";
```

- [ ] **Step 6: Update the menu text**

- `Main.Menu.Bag.cs`: section title `"Crops"`, lines only `Corn` and `Strange corn`.
- `Main.Menu.Craft.cs` bag line: `$"{_corn} corn · {_exoticCorn} strange corn"`.
- `Main.Menu.Help.cs`: `"Q — sell corn · B — buy corn (10g) · R — eat corn"`.

- [ ] **Step 7: Migrate saves**

- `SaveData.cs`: `CurrentVersion = 2`. Keep `Seeds` and `StrangeSeeds` as legacy read-only fields; add a comment that version-2 saves write 0 there.
- `Main.Menu.Save.cs` `ReadSlot`: reject only newer saves:
```csharp
if (save == null || save.Version > SaveData.CurrentVersion) return null;
```
- `CaptureSave`: delete the `Seeds = _seeds` and `StrangeSeeds = _strangeSeeds` assignments.
- `ApplySave`: replace the two seed lines with:
```csharp
_corn = Mathf.Max(0, save.Corn)
    + (save.Version < 2 ? Mathf.Max(0, save.Seeds) : 0);
_exoticCorn = Mathf.Max(0, save.ExoticCorn)
    + (save.Version < 2 ? Mathf.Max(0, save.StrangeSeeds) : 0);
```
- Do not change the slot summary; it does not display seeds.

- [ ] **Step 8: Verify the seed item is gone**

Run: `grep -Rni "_seeds\|_strangeSeeds" scripts`
Expected: no matches.

Run: `grep -Rni "seed" scripts`
Expected: the legacy `Seeds` / `StrangeSeeds` fields and version-1 migration in `SaveData.cs` and `Main.Menu.Save.cs`, plus historical code comments. No player-facing strings (menu, shop, dialogue, prompts). Task 6 cleans the comments.

Run: `dotnet build`
Expected: `Build succeeded` with 0 errors.

Run the headless smoke command from Task 2.
Expected: exits normally; no errors.

- [ ] **Step 9: Commit**

```bash
git add scripts
git commit -m "feat: unify corn and seeds with save migration"
```

**Playtest checks:**
1. Start with 1 corn. Plant it; harvest yields 2.
2. Eat one (+25 energy, count drops); plant the other.
3. Buy corn with B (10g); sell with Q (8g).
4. Get strange corn from a starbloom or critter; plant it with Shift+E while holding normal corn; harvest yields 1.
5. Shop shows 1 corn 10g, 2 strange corn 30g, and sells strange corn at 24g.
6. Save, reload, counts are intact. Load a pre-change slot: its seeds appear as corn.

---

### Task 4: Facing-aware target registry and universal E

**Files:**
- Create: `scripts/Main.Targeting.cs`
- Modify: `scripts/Main.cs:370-397,399-471`
- Modify: `scripts/Main.Plots.cs:99-122`
- Modify: `scripts/Main.Critters.cs:246-350`
- Modify: `scripts/Main.Npcs.cs:175-190`
- Modify: `scripts/Main.Gathering.cs:77-120`
- Modify: `scripts/Main.Crafting.cs:141-173`

**Interfaces:**
- Consumes: `TryPlant`, `TryHarvest`, `TryBuyCorn`, the renamed constants, and the upgraded corn sources from Task 3.
- Produces: `_currentTarget`, `UpdateTarget()`, `ActOnTarget(bool preferExoticPlant)`, `TargetLabel(InteractTarget target, bool shift)`, `TargetIsActionable(InteractTarget target)`.

- [ ] **Step 1: Create `scripts/Main.Targeting.cs`**

Add `using System.Collections.Generic;` and `using Godot;`, then define inside `public partial class Main`:
```csharp
private enum TargetKind { Plot, Npc, Gather, Critter }

private sealed class InteractTarget
{
    public TargetKind Kind;
    public Plot? Plot;
    public Npc? Npc;
    public GatherNode? Gather;
    public Critter? Critter;
    public Vector2 GroundPos;
    public float Range;
    public int Tier;
    public float Score;
}

private const float TargetFrontBias = 70f;
private const float TargetStickiness = 25f;

private InteractTarget? _currentTarget;
```
Implement:
- `BuildCandidates()` returns a `List<InteractTarget>` in this deterministic order: plots, NPCs, gather nodes, critters. Include a plot when `dist <= InteractRange`; its tier is 1 for `Empty`/`Ready` and 2 for `Growing`. Include every NPC within `TalkRange` (tier 1), every available gather node within `InteractRange` (tier 1), and every alive untamed critter within `InteractRange` (tier 1). Use `GlobalPosition` for all four kinds.
- `FacingVector(int facing)` returns `new Vector2(Mathf.Cos(a), Mathf.Sin(a))` with `a = facing * Mathf.Pi / 4f`.
- `SelectBest(List<InteractTarget> candidates, int tier)` computes `Score = dist - TargetFrontBias * dot` for each candidate in that tier and returns the lowest score. Ties keep the first candidate in build order. If a previous `_currentTarget` exists in the same tier and its freshly recomputed score is `<= best.Score + TargetStickiness`, return the previous target instead.
- `UpdateTarget()` selects tier 1 first; if empty, selects tier 2. Store the result in `_currentTarget`.
- `SameTarget(InteractTarget a, InteractTarget b)` compares the underlying `Plot`, `Npc`, `GatherNode` or `Critter` reference for the same `Kind`.
- `ActOnTarget(bool preferExoticPlant)` dispatches by kind: NPC → `TalkTo`; Gather → `TryGather(target.Gather!)`; Critter → `TrySwingAt(target.Critter!)`; Plot → `TryPlant` when empty, `TryHarvest` when ready, otherwise flash `"It's still growing..."`. If `_currentTarget` is null, do nothing.
- `TargetLabel(InteractTarget target, bool shift)` returns:
  - NPC: `"{Name} · shop"` for Bram, otherwise `"{Name} · talk"`.
  - Gather: `"{Label} · gather"`.
  - Critter: `"{Name} · strike"`.
  - Plot ready: `"Corn · harvest"` or `"Strange corn · harvest"`.
  - Plot growing: `$"Growing · {plot.Timer:0.0}s"`.
  - Plot empty with Shift: `"Empty plot · plant strange corn"` if `_exoticCorn > 0`, else `"Empty plot · no strange corn"`.
  - Plot empty without Shift: `"Empty plot · plant corn (Shift: strange)"` when corn and strange corn are held; `"Empty plot · plant corn"` when only corn; `"Empty plot · plant strange corn"` when only strange; `"Empty plot · no corn"` when neither.
- `TargetIsActionable(InteractTarget target)` returns true for an NPC, an available gather node, a wild critter, a ready plot, or an empty plot when `_corn` or `_exoticCorn` is positive. Growing plots and empty plots with no corn are false.

- [ ] **Step 2: Call targeting each frame**

In `Main._PhysicsProcess`, after `HandleMove(delta)` and `HandleGrowth(delta)`, call `UpdateTarget();`. Do not call it in the `WorldFrozen` branch.

- [ ] **Step 3: Replace the E cascade**

In `Main._UnhandledInput`:
- Remove the old E priority block and its comment.
- `if (code == Key.E) ActOnTarget(key.ShiftPressed);`
- `if (code == Key.Space) ActOnTarget(key.ShiftPressed);`

Task 5 adds the V key between the menu entry points and E.

- [ ] **Step 4: Remove the old per-kind selectors**

- `Main.Plots.cs`: delete `NearestPlot`, `IsNearPlot` and `TryPlantOrHarvest`. `ActOnTarget` calls `TryPlant`/`TryHarvest` directly.
- `Main.Npcs.cs`: delete `NearestNpc`.
- `Main.Gathering.cs`: delete `NearestGatherNode`; change `TryGather()` to `TryGather(GatherNode node)` and drop the internal scan. It still spends `GatherEnergyCost`, hides the node, sets `RespawnTimer`, and awards the resource.
- `Main.Critters.cs`: replace `TrySwing()` with `TrySwingAt(Critter target)`. Keep the 0.4s cooldown, swing arc, damage, knockback and drop logic; remove the nearest-critter scan. Set `SwingRange = 165f` in `Main.cs` so the arc and targeting range agree.
- `Main.Critters.cs` `TryTame()`: use `_currentTarget` when it is a `Critter`; if not, flash `"Highlight a wild critter to tame."` Then keep the helper, strange-corn and taming logic.
- `Main.Crafting.cs` `TryFertilise()`: use `_currentTarget` when it is a `Plot` in `PlotState.Growing`; if not, flash `"Highlight a growing plot to fertilise."` Keep the fertiliser-stock check, ripening and messages.

- [ ] **Step 5: Build and smoke-test**

Run: `dotnet build`
Expected: `Build succeeded` with 0 errors.

Run the headless smoke command from Task 2.
Expected: exits normally; no errors.

- [ ] **Step 6: Commit**

```bash
git add scripts/Main.Targeting.cs scripts/Main.cs scripts/Main.Plots.cs scripts/Main.Critters.cs scripts/Main.Npcs.cs scripts/Main.Gathering.cs scripts/Main.Crafting.cs
git commit -m "feat: facing-aware target registry and universal E"
```

**Playtest checks:**
1. Stand with nothing in range and press E: nothing happens.
2. Stand between two plots, face one: E acts on the one in front even when the other is closer.
3. Stand where a villager and a plot are both in range: facing the villager talks; facing the plot plants/harvests.
4. Face a growing plot with a ready plot nearby: the ready plot is chosen. With only the growing plot in range, E reports that it is still growing.
5. Approach a wild critter: E strikes it; Space does the same.
6. Highlight a wild critter and press T with a strange corn: it tames. Highlight a growing plot and press G with fertiliser: it ripens.
7. Shift+E on an empty plot while holding normal corn and no strange corn: nothing is planted and normal corn is not spent.
8. Shift+E while holding strange corn plants strange corn even when normal corn is held.

---

### Task 5: Ground ring, action label, and V toggle

**Files:**
- Create: `scripts/Main.Highlight.cs`
- Modify: `scripts/Main.cs:227-240,370-397,399-471`
- Modify: `scripts/Main.Menu.Help.cs:14-29`

**Interfaces:**
- Consumes: `_currentTarget`, `TargetLabel`, `TargetIsActionable` from Task 4.
- Produces: `BuildTargetHighlight()`, `UpdateHighlight(double delta)`, `ToggleHighlight()`, `_highlightEnabled` (default true).

- [ ] **Step 1: Create `scripts/Main.Highlight.cs`**

Define fields:
```csharp
private const float HighlightPulseSpeed = 4f;
private bool _highlightEnabled = true;
private float _highlightPulse;
private Node2D _targetMarker = null!;
private Line2D _targetRing = null!;
private Label _targetLabel = null!;
```
`BuildTargetHighlight()`:
- Create a `Node2D` named `TargetMarker`, invisible, added to `World`.
- Set `ZIndex = 90` and `ZAsRelative = false`.
- Add a `Line2D` diamond with points `(0,-64) (128,0) (0,64) (-128,0) (0,-64)`, width 4.
- Add a `Label` at `(-110, -110)`, size `(220, 30)`, centered, font size 18, black outline size 6.
- Call it from `_Ready` after `BuildSwingArc()`.

`UpdateHighlight(double delta)`:
- Hide and return when `_targetMarker == null`, `!_highlightEnabled`, `_currentTarget == null`, or `_shopOpen`.
- Otherwise show the marker, set its position to `_currentTarget.GroundPos`, and set `_targetLabel.Text = TargetLabel(_currentTarget, Input.IsKeyPressed(Key.Shift))`.
- Set the label offset per kind so it sits above the target: NPC `(-110, -520)`, critter `(-110, -140)`, plot or gather node `(-110, -110)`.
- Advance `_highlightPulse += (float)delta * HighlightPulseSpeed` and set the ring alpha to `0.55f + 0.25f * Mathf.Sin(_highlightPulse)`.
- Ring color: red `(1, 0.35, 0.3)` for a wild critter, grey `(0.6, 0.6, 0.6)` for a growing plot or a non-actionable empty plot, gold `(1, 0.85, 0.3)` otherwise. Set the label font color to the same base color.

`ToggleHighlight()` flips `_highlightEnabled`; when turning off, hide `_targetMarker` immediately.

- [ ] **Step 2: Wire the marker into the frame loop and input**

- In `Main._PhysicsProcess`, call `UpdateHighlight(delta)` right after `UpdateTarget()`.
- In the `WorldFrozen` early-return branch, add `if (_targetMarker != null) _targetMarker.Visible = false;` before `UpdateMessageFeed(delta)` so opening a menu hides the marker.
- In `Main._UnhandledInput`, after the menu entry points (`Tab`, `M`, `C`, `H`) and before E, add:
```csharp
if (code == Key.V) { ToggleHighlight(); return; }
```

- [ ] **Step 3: Update the Help tab**

In `Main.Menu.Help.cs`, set the Farm section to:
```text
Move — arrow keys / WASD
E — act on the highlighted target
Shift+E — plant strange corn · V — toggle target highlight
Space — act on the highlighted target
Q — sell corn · B — buy corn (10g) · R — eat corn
F — eat a meal or preserves · G — fertilise a highlighted growing plot
T — tame a highlighted critter (feed it a strange corn)
Esc — close a panel, or quit
```
Set the shop section to `"1 / 2 — buy · S — sell · Esc — close"`.

- [ ] **Step 4: Build and smoke-test**

Run: `dotnet build`
Expected: `Build succeeded` with 0 errors.

Run the headless smoke command from Task 2.
Expected: exits normally; no errors.

- [ ] **Step 5: Commit**

```bash
git add scripts/Main.Highlight.cs scripts/Main.cs scripts/Main.Menu.Help.cs
git commit -m "feat: add target highlight and V toggle"
```

**Playtest checks:**
1. The gold diamond and action label appear on the target E will act on, and change when facing changes.
2. A wild critter uses a red ring; a growing or unavailable plot uses grey; a ready plot/gather node/NPC uses gold.
3. V hides the ring and label; E still snaps. V shows them again.
4. Opening the shop, pause menu or any tab hides the marker; closing restores it.
5. Holding Shift on an empty plot changes the label to the strange-corn wording.

---

### Task 6: Seed-wording sweep, documentation, and full playtest

**Files:**
- Modify: `README.md:25-31,49-52,64,84-99,108,125-129`
- Modify: any remaining player-facing seed text in `scripts/`

**Interfaces:**
- Consumes: all previous tasks.
- Produces: a repo with no stale seed instructions and a verified playtest build.

- [ ] **Step 1: Sweep player-facing seed text**

Run: `grep -Rni "seed" scripts README.md`
Expected: only legacy `Seeds` / `StrangeSeeds` fields and the version-1 migration in `SaveData.cs` and `Main.Menu.Save.cs`. Fix every other hit.

- [ ] **Step 2: Update `README.md`**

Rewrite the controls and economy section so it matches the Help tab:
- E acts on the highlighted target; Space is its alias; Shift+E plants strange corn; V toggles the highlight.
- No seed item. Corn plants, is eaten, sold, cooked and quested as one item.
- Buy corn 10g, sell 8g; buy strange corn 30g, sell 24g.
- Start with 1 corn and 10g.
- Normal harvest 2 (+1 sturdy hoe); strange harvest 1 (+1 hoe).
- Critter drops, starblooms and Pip give strange corn.

Leave `NOTES.md` as historical design history.

- [ ] **Step 3: Final build**

Run: `dotnet build`
Expected: `Build succeeded` with 0 warnings and 0 errors.

- [ ] **Step 4: Final headless smoke run**

Run the headless command from Task 2.
Expected: exits normally; no `ERROR` or unhandled-exception lines.

- [ ] **Step 5: Commit**

```bash
git add README.md scripts
git commit -m "docs: update controls and economy for unified corn"
```

- [ ] **Step 6: Hand off the playtest**

Launch the game normally:
```powershell
& "C:\Users\wooho\Downloads\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path "D:\VibeGame"
```
Ask the user to run this script and confirm each item:

1. **Character.** Walk all eight directions: walk loops, idle when stopped, feet stay on the shadow, no farmer.
2. **Two plots.** Stand between two plots and face one: the ring/label picks the front one; E acts on it.
3. **Villager vs plot.** In range of both, facing changes the label and the action.
4. **Growing plot.** A ready plot beats a growing one; with only a growing plot, the label says "Growing…" and E reports it.
5. **Critter.** Red ring at 165 range; E and Space strike only it.
6. **T / G.** T tames the highlighted wild critter; G ripens the highlighted growing plot.
7. **Highlight toggle.** V hides/shows the ring and label; E still snaps while hidden.
8. **Corn.** Plant the starting corn; harvest 2; eat one; plant the other; buy at 10g, sell at 8g.
9. **Strange corn.** Shift+E plants it while normal corn is held; harvest 1; sell 24g; tame/craft still work.
10. **Quests.** Mabel takes 3 corn; Pip gives strange corn.
11. **Save/load.** Save, reload, counts intact. Load a pre-change slot: seeds become corn.

Do not write automated tests until the user confirms the behaviour. If a check fails, fix the implementation and repeat that check before moving on.

---

## Execution Notes

- The working tree starts dirty by design. Task 0 commits it; later commits stay small.
- The Grab3D pack is CC0 and re-downloadable, but the plan commits all 20 ZIPs so worktrees and clones keep it. If repo size becomes a problem later, only `art/_packs/grab3d-character-sprites/` needs removing.
- The Android sheets are the only runtime character art added. The old `farmer-*.png` files stay on disk untouched; only the runtime references are removed.
- `art/_generated/make_iso_sprites.py` is historical tooling and still mentions farmers. Leave it alone.
- The 70-point front bias and 25-point stickiness are starting values. Tune only if the first playtest shows flicker or a wrong pick.
