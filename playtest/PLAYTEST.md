# feat/villagers — spread homes + quest/memory system (2026-12-09)

Slice 3 of the second wild expansion: the three villagers' homes
are spread apart (Mabel by the house, Pip by the grove gate, Bram
at his shop spot) and each NPC gets one simple quest with a memory
line after it is done (see NOTES.md). Verification: `dotnet build`
0 warnings/errors; headless smoke exit 0, 0 error lines
(`playtest/vill3-headless.log`); Xvfb 1280x720 interactive playtest
in two runs (`vill3-*.png` run 1, `vill3b-*.png` run 2,
`playtest/vill3-godot-run1.log`, `playtest/vill3-godot-run2.log`).

## Verdict: homes spread and quests/memory all work; no regression in the existing loop

Run 1 verified all three quests end to end (offer → deliver →
reward → memory line), the shop buy, critter kills, the gate at 25,
starbloom gathers, the tier-2 flash at 50, and preserves
craftable at 50 with F-eat restoring energy to 100. A VM restart
killed run 1's game state mid-playtest (no save system); run 2
re-verified the remaining items from a fresh game: tame + helper
harvest, Mabel's quest offer at her new home, the gate at 25, the
tier-2 flash at 50, Mabel's tier-2 opener line, and Esc quit with
exit code 0 captured directly. All checks passed.

## Pass / fail

| Check | Result | Evidence |
|---|---|---|
| Mabel at her NW home; hint "E talk to Mabel", no neighbour in range | PASS | run 1 vill3-02/04/05/06 (hint + dialogue; Bram's tag far right, Pip far away) |
| Pip at his south home by the grove gate; talks to Pip, not Bram/Mabel | PASS | run 1 vill3-27–33 |
| Bram at his shop spot; shop opens from Bram, not Pip/Mabel | PASS | run 1 vill3-34/35 (shop opens, quest line in panel) |
| Mabel quest: offer → deliver 3 corn → +30g (Gold 0→30, corn 3→0) → memory line | PASS | run 1 vill3-07–13; log `[quest] Mabel's quest done: 3 corn delivered, +30g.` |
| Pip quest: offer → deliver 2 berries → +1 strange seed (Berries 2→0) → memory line | PASS | run 1 vill3-27–33; log `[quest] Pip's quest done: 2 berries delivered, +1 strange seed.` |
| Bram quest: offer on first shop open → sell strange corn via Q → 35g (25+10 bonus, Gold 30→65) → memory line in shop | PASS | run 1 vill3-34/35 (offer), vill3-39 (Q sale, bonus flash), vill3-43 ("Bram remembers your first strange corn."); log `[quest] Bram's quest done: first strange corn sold (+10g bonus).` |
| Shop buy (seed 5g) | PASS | run 1 vill3-44 (Gold 65→55, Seeds 2) |
| Farm plant/grow/harvest (normal + strange), R-eat (+25, +1 seed) | PASS | run 1 vill3-37/38/50/51; run 2 vill3b-07/23/24 (R-eat vill3b-11: "Ate corn (+energy, +1 seed)") |
| Critter kills drop strange seeds (thicket ×2, mossback ×2) | PASS | run 1 vill3-46/47/52–54; run 2 vill3b-06 (thicket), vill3b-15/34 (mossback) |
| Gate at 25 opens (flash + title "Something stirs", walk through) | PASS | run 1 vill3-56 (Influence 30), vill3-58 (Area: Exotic); run 2 vill3b-39 (flash "The way south stands open now"), vill3b-42 (Area: Exotic) |
| Starbloom gather → +1 strange seed each | PASS | run 1 vill3-62/64; run 2 vill3b-46/48 |
| Tier-2 flash at 50 ("The farm is changing") | PASS | run 1 vill3-71; run 2 vill3b-53 |
| Preserves craftable at 50 (1 strange corn + 2 berries); F-eat restores energy to 100 | PASS | run 1 vill3-79 (recipe 4 unlocked), vill3-80 (Preserves: 1), vill3-81 (Energy 10 → 100) |
| Tame thicket critter (T, 1 strange corn); helper harvests ready plots | PASS | run 2 vill3b-09 (tamed), vill3b-10 ("Your helper harvested corn", Bag 1 corn); log `[helper]` ×3 harvests, incl. a strange-corn harvest (Influence 10→20) |
| Mabel tier-2 opener line at Influence ≥ 50 | PASS | run 2 vill3b-56 ("The farm hums different now — deeper, like a held breath. Whatever you're growing, dear, it's listening back.") |
| Mabel quest offered at her new home (run-2 spread re-check) | PASS | run 2 vill3b-30 (screenshot raced the panel; log `[quest] Mabel's quest offered: bring 3 corn for 30g.`) |
| Esc quit | PASS | run 2: `playtest/vill3-exit.txt` contains `0`; no Godot process remains; launch script exited 0 |
| Build 0 warnings/errors; headless exit 0, 0 error lines | PASS | dotnet build; vill3-headless.log |

## Godot log outcome

- Run 1 log (`vill3-godot-run1.log`, 51 lines): `[quest]` lines
  confirm all three quests (offer + done); `[npc]` lines confirm
  the memory lines; `[craft]` lines confirm preserves crafted and
  eaten to Energy 100. No game errors.
- Run 2 log (`vill3-godot-run2.log`, 32 lines): `[helper]` lines
  confirm the tame and three helper harvests; `[quest]` confirms
  Mabel's offer. No game errors.
- (Xvfb logs carry the usual pre-existing ALSA / VK_KHR_surface
  environment noise, not game errors — see prior slices.)

## Notes / observations (not failures)

1. **VM restart mid-playtest (2026-12-09, ~19:15).** Xvfb:99 and
   the game died between screenshots; xdotool/scrot vanished from
   /usr/bin (apt-installed outside home, lost on restart). The
   game has no save system, so run-1 progress was lost; run 2
   re-verified the remaining items. Stone/ore gathering was not
   re-attempted in run 2 (ore + stone were verified in the tier2
   slice; the mines corridor ate the time instead — see 4).
2. **The purple bird by the showcase plant is decor, not a
   critter** (`AddShowcaseSprite(world, _texAnimalStrange, 5, 0)`).
   The real thicket critter is the small dark polygon blob at
   (3,0), often hidden behind the showcase sprites. Several swings
   were wasted on the bird before this was spotted in code.
3. **Screenshot capture race.** A screenshot taken immediately
   after E can show no dialogue panel while the log proves the
   dialogue opened (run 1 vill3-30, run 2 vill3b-30). Trust the
   log + the following screenshot; sleep briefly after E before
   screenshotting a dialogue.
4. **Corridor mouths pin the player at convex corners** (known):
   the forest exit and the mines entrance both needed edge-sliding
   and diagonal nudges; the mines trip was abandoned in run 2 in
   favour of the forest mossback for the third strange seed.
   The grove gate crossing needs Up/Right pairs to hold the gx
   band.
5. **E radius 140px vs plot spacing 143px** (known): standing at
   the plots' edge, E misses ("Nothing to gather here") — step
   onto the block first. The same 3px margin bit the starbloom
   and berry gathers: the decor starbloom at (4,10) and the
   gatherable at (3,13) look identical (slice 4's job).
6. **NPCs wander ±70px at 25px/s**, so a hint seen in a screenshot
   can be stale by the time E is pressed — Mabel and Bram both
   wandered out of range between hint and key press. Use the hint
   as the sensor at press time, or press E in the same command as
   the final approach step.
7. **The helper harvests strange corn too** (same harvest path) —
   confirmed in run 2 when it cleared a ready strange-corn plot
   (Influence 10→20). Whether that is intended is an open
   question in NOTES.md.

# feat/tier2 — Influence tier-2 unlock slice (2026-12-09)

Slice 2 of the second wild expansion: Influence tier 2 (50) gets one
real gameplay unlock — the starlight preserves recipe (see NOTES.md).
Verification: `dotnet build` 0 warnings/errors; headless smoke exit 0,
0 error lines (`playtest/tier2-headless.log`); Xvfb 1280x720 interactive
playtest (`tier2-*.png`, `playtest/tier2-godot.log` session 1,
`playtest/tier2-godot2.log` session 2). Tooling note: xdotool/scrot are
NOT installed in this VM; driving used custom Xlib drivers
(`playtest/tier2-x.py`, `tier2-hunt.py`, `tier2-sweep.py`,
`tier2-sweep6.py`) with
`PYTHONPATH=/home/hatch/.local/lib/python3.12/site-packages` after the
service restart reinstalled python-xlib 0.33.

## Verdict: tier-2 unlock works end to end; no regression in the existing loop

Session 1 verified the unlock itself (locked → tier 2 → craft → eat →
full restore) and the gate at 25, NPCs, and the shop. A service restart
killed session 1's game state mid-playtest; session 2 re-verified the
remaining regression items (ore, fertiliser, hoe, tame, helper, R-eat,
Esc quit) from a fresh game. All checks passed.

## Pass / fail

| Check | Result | Evidence |
|---|---|---|
| Recipe 4 locked below Influence 50 (panel line + key-4 refusal, nothing charged) | PASS | tier2-02-craft-locked.png, tier2-03-refused.png; session 2 re-check tier2-145-meal-crafted.png (line 4 locked at Influence 20) |
| Reach Influence 50 via exotic harvests; tier-up flash announces the recipe | PASS | tier2-64-tier2.png (Influence 50, "The farm is changing", flash with unlock text) |
| Recipe 4 unlocked in panel, craftable (1 strange corn + 2 berries) | PASS | tier2-65-craft-unlocked.png, tier2-66-preserves-crafted.png (Preserves: 1) |
| F eats preserves first: Energy 30 → 100 | PASS | tier2-67-ate-preserves.png |
| F fallback: with 0 preserves, eats a hearty meal (+60) | PASS | tier2-145-meal-crafted.png, tier2-146-ate-meal.png (Energy 10 → 70) |
| Pip tier-2 dialogue line | PASS | tier2-81-pip4-preserves.png |
| Gate at 25 still opens (flash + title "Something stirs") | PASS | session 1 tier2-48-exotic3-gate.png; session 2 tier2-160-strange-corn.png (Influence 30, gate-open flash) |
| Farm plant/grow/harvest, sell/buy | PASS | session 2 tier2-115/117/122 (exotic), tier2-125-corn.png, tier2-123-sell-buy.png |
| Gather wood/berries/ore/stone (nodes + 20s respawn) | PASS | tier2-128–134 (forest), tier2-138–140/147 (mines: Ore 3, Stone 5) |
| Craft meal | PASS | tier2-145-meal-crafted.png |
| Craft fertiliser (1 strange corn + 1 ore) + G instant-ready | PASS | tier2-148-fertiliser.png, tier2-155-fertilised.png ("The crop ripens all at once.", Plots: 2 ready) |
| Craft hoe (2 ore + 3 wood); harvest yields +1 (corn x2, strange corn x2) | PASS | tier2-149-hoe.png, tier2-153-hoe-harvest2.png ("Harvested corn x2"), tier2-160-strange-corn.png (Bag 2 strange corn) |
| Tame thicket critter (T, 1 strange corn); helper harvests ready plots | PASS | tier2-161-tamed.png ("Helper: tamed thicket critter"), tier2-162-helper-harvest.png ("Your helper harvested corn x2", Bag 3 → 7 corn, Plots 0 ready) |
| R eat raw corn (+25 energy, +1 seed) | PASS | tier2-163-ate-raw.png (Energy 25 → 50, Seeds 0 → 1) |
| Mabel dialogue (3 lines), Pip dialogue, Bram shop buy/sell | PASS | session 1 tier2-70–76 (Mabel), tier2-77–82 (Pip), tier2-86–92 (shop); session 2 tier2-142-shop-bought-seed2.png |
| Esc quit | PASS* | Process exited on Esc; log ends cleanly, no crash signature. Exit code was not directly captured for this run (nohup launch); the same Esc path verified exit 0 in prior sessions (split1-esc-quit.log). |
| Build 0 warnings/errors; headless exit 0, 0 error lines | PASS | dotnet build; tier2-headless.log |

## Godot log outcome

- Xvfb session 2 log (`tier2-godot2.log`): 9 lines match "error"
  (case-insensitive) — all pre-existing environment noise: 6 ALSA
  `snd_func_*` lines (no audio device) and 3 Godot engine-init ERROR
  lines (`VK_KHR_surface not found`, `err != OK`, `status < 0`). No
  game errors. `[craft]`, `[helper]`, `[npc]` markers confirm the
  fertiliser, tame, and helper harvests in the final log.
- Headless log (`tier2-headless.log`): 0 error lines, exit 0.

## Notes / observations (not failures)

1. **Service restart mid-playtest (2026-12-09).** Xvfb:99 and the game
   died during the third ore gather; the game has no save system, so
   session-1 progress was lost. Code and screenshots survived. Session
   1's tier-2 evidence stands; session 2 re-verified the rest.
2. **Mines E-sweep drifts out of the mines** into the farm and can
   accidentally plant a seed or open Bram's shop — sweep-tooling
   behaviour, not a game bug. The sweep found Ore 3 + Stone 5 across
   two runs.
3. **E acts on the nearest plot only.** Near a mixed ready/empty plot
   pair, the first E planted a seed in the empty plot instead of
   harvesting the ready one; steering ~50px toward the tall corn
   fixed it. Known mechanic (140px nearest-plot rule).
4. **The helper cleared 2 ready plots in 12s** — the 10s timer is per
   cycle, and both plots were ready when the cycle fired. Worth
   knowing for balance, not a bug.
5. **Craft panel overflow / flash truncation** — pre-existing (see
   NOTES.md); line 4 makes the panel longer but did not introduce the
   overflow.

# VibeGame fork — refactor/split-main playtest (2026-12-09)

Slice 1 of the second wild expansion: `scripts/Main.cs` (2163 lines)
split into per-system partial classes + `IsoGrid`/`Influence`
(see NOTES.md for the layout). **No gameplay changes.** Verification:
`dotnet build` 0 warnings/errors; headless smoke exit 0, 0 error lines
(`playtest/split1-headless.log`); Xvfb 1280x720 interactive playtest
(`split1-*.png`, `playtest/split1-godot.log`) re-verifying the full
existing loop. Tooling note: xdotool/scrot are NOT installed in this VM
(the apt lock is wedged by a stuck os-intent replay); driving used a
custom Xlib driver (`/tmp/xdrive.py`: `shot`/`key`/`hold`/`focus`) and
`pip install python-xlib`.

## Verdict: no regression — the split plays identically

Every check below passed with the same messages, prices, ranges,
cooldowns, and Influence numbers as the pre-split game. Zero behaviour
differences found.

## Pass / fail

| Check | Result | Evidence |
|---|---|---|
| `dotnet build VibeGame.csproj -c Debug` | PASS | 0 warnings, 0 errors |
| Headless smoke (180 frames) | PASS | Exit 0, 0 error lines (`split1-headless.log`) |
| Spawn / HUD | PASS | `split1-01`: Energy 100, Gold 10g, Seeds 1, Influence 0 Sunny Acres, Critters 4/4, hint "E talk to Mabel" |
| Mabel dialogue (tier 0) | PASS | `split1-02`–`05`: "Sixty years I've tilled this dirt and it never once hummed. Mind what you plant, dear."; E advances, 4th E closes |
| Plant / grow / harvest corn | PASS | `split1-16`–`17`, `20`–`21`: "Planted a corn seed.", Energy −5, Seeds 2→1; "Harvested corn.", Bag 1 corn |
| Sell / buy seed | PASS | `split1-18`–`19`: Q "Sold corn for 8g.", Gold 5→13; B "Bought a corn seed.", Gold 13→8, Seeds 1→2 |
| Eat corn (R) | PASS | `split1-22`: "Ate corn (+energy, +1 seed).", Energy →100, Seeds 2 |
| Gather wood | PASS | `split1-30`, `36`: "Gathered wood.", Wood 1→2; regrown node gathered again `split1-104`: Wood 2→3 (nodes are the plank platforms, not the hay bales) |
| Gather berries | PASS | `split1-31`, `34`: "Gathered berries.", Berries 1→2 |
| Gather stone (first-ever verification) | PASS | `split1-48`: "Gathered stone.", Stone 1 (grey hay-bale stacks are the stone nodes) |
| Gather ore (+ regrow) | PASS | `split1-54`: "Gathered ore.", Ore 1; `split1-130`: Ore 1 again; `split1-131` after 25s wait: Ore 2 (crate *with* yellow sack is the ore node; the single bale next to it is decor) |
| Thicket critter kill + strange seed | PASS | `split1-59`–`64`: "Hit the thicket critter! (2 HP left.)" → "The thicket critter drops a strange seed! (Respawns in 20s.)", Strange seeds 1, Critters 3/4 |
| Mossback kill + strange seed | PASS | `split1-99`–`100`: "Hit the mossback! (1 HP left.)" → "The mossback drops a strange seed!", Strange seeds 1, Critters 3/4 |
| Plant strange seed / exotic harvest / Influence | PASS | `split1-66`: "Planted a strange seed. The soil darkens a little."; `split1-67`/`81`/`109`: "Harvested strange corn.", Influence 0→10→20→30, title "Something stirs" at 30 |
| Craft fertiliser (C, 2) | PASS | `split1-70`: "Crafted strange fertiliser.", Fertiliser 1, Ore 1→0, strange corn 1→0 |
| Use fertiliser (G) | PASS | `split1-72` (clean retest, G 0.3s after planting): "Strange fertiliser! The crop ripens all at once.", Fertiliser 1→0, plot Ready at once. (First attempt `split1-71` was inconclusive — the crop had already grown Ready on its own; game time runs fast under llvmpipe.) |
| Craft meal (C, 1) + eat (F) | PASS | `split1-73`: "Crafted a hearty meal.", Meals 1, corn 0, berries 0; `split1-74`: "Ate a hearty meal (+60 energy).", Energy 45→100, Meals 0 |
| Craft hoe (C, 3) + refusal | PASS | `split1-134`: "Crafted a sturdy hoe. Every harvest yields +1 from now on.", Wood 3→0, Ore 2→0, Hoe: sturdy (+1); `split1-135`: "You already have the sturdy hoe.", nothing charged |
| Hoe +1 yield | PASS | Helper harvests gave corn x2 twice (`split1-137`–`138`: strange corn 1→3, Influence 30→40; normal corn 2→4) |
| Tame (T) | PASS | `split1-84`: "The thicket critter eats the strange corn... and stays.", Helper: tamed thicket critter, strange corn 1→0 |
| Helper harvest (no E pressed) | PASS | `split1-85` (15s wait): "Your helper harvested corn.", Bag 0→1, Plots 0 ready |
| Space cannot hit tamed critter | PASS | `split1-86`: "Swung at empty air." at ~56px range, Critters 4/4 alive |
| Gate opens at Influence 25 | PASS | `split1-109`: lock line gone from HUD, title "Something stirs", farm tint mauve; gate sprite open (`split1-123`–`124`) |
| Exotic grove reachable + starbloom | PASS | `split1-121`: Area: Exotic; `split1-122`: "Gathered a rare starbloom. It folds into a strange seed.", Strange seeds 1, Energy 75 |
| Bram's shop buy / sell | PASS | `split1-138`: shop lists seed 5g / strange seed 30g / corn (food) 10g, sell prices corn 8g · strange corn 25g · wood 3g · berries 2g · stone 3g · ore 6g; `split1-139`: "Sold corn for 8g.", Gold 3→11; `split1-140`: "Bought a corn seed for 5g.", Gold 11→6, Seeds 1 |
| Esc closes shop (not quit) | PASS | `split1-141`: panel gone, normal HUD, hint "E talk to Mabel" |
| Mabel tier-1 dialogue | PASS | `split1-145`–`147` at Influence 40: "The farm hums at dusk now — I feel it in my knees before I hear it. Something's waking, dear. Mind what you feed it." / "Your corn grows straight and true. Whatever else you grow... keep it fed, and keep it kind." / "Bram overcharges for seed, but his coin is honest. Pip knows the grove better than any of us." |
| Pip tier-1 dialogue | PASS | `split1-154`–`156` at Influence 40: "The grove to the south? The way only opens when the farm itself changes. Grow something strange — the land will notice." / "Starblooms fold into strange seeds if you gather them gentle. Plant those, and the farm starts to hum." / "See? The gate stands open. Mind the starling — it bites, and it drops a strange seed when it falls." |
| Esc quit | PASS | Fresh relaunch with `DOTNET_ROOT` on PATH: `GODOT_EXIT=0` (`split1-esc-quit2.log`), no crash markers. (A first relaunch without `dotnet` on PATH aborted at startup, exit 134 — launch-environment error, not a game issue.) |

## Godot log outcome

- `split1-godot.log` (full playtest session): no script errors, no
  missing textures/nodes, no gameplay errors across ~2 hours of play.
- Expected environment noise only: Vulkan `VK_KHR_surface` missing,
  ALSA no audio device → dummy driver (same 9 "error" lines as prior
  slices).
- Shutdown: the playtest session's Esc quit exited cleanly (process
  gone, no crash dump); the dedicated relaunch check confirms exit 0.
  The old window-close SIGSEGV under llvmpipe was not re-tested in
  this slice.

## New rough edges (pre-existing, confirmed again)

- Corridor mouths (2 cells) + nearest-point clamp: grove entry took
  ~10 attempts from the farm's south edge; forest/mines entries needed
  the slide-along-the-edge trick too.
- Swing/gather ranges feel tight; critter knockback + wander routinely
  pushes it just past 120px; the thicket critter hides behind the
  exotic-plant sprite at its home.
- NPCs cluster and wander, so E keeps landing on the nearest villager
  or plot instead of the intended one (Bram's shop intercepted a Pip
  attempt; plots intercepted two Mabel attempts).

# VibeGame fork — virtual-display playtest

Real playtest, not headless: Godot 4.7.2 Mono running under Xvfb (`:99`,
1280x720x24, llvmpipe OpenGL), driven with xdotool, screenshots with scrot,
HUD read with tesseract OCR. Two runs on 2026-12-09.

- Run 1 (blind scripted keys, `01-*.png`, `godot.log`): farm loop verified,
  combat navigation failed blind.
- Run 2 (closed-loop bot, `2x-*.png`, `godot2.log`, `bot2.log`): pixel
  detection of player (yellow) and critter eyes (pale lavender) steered the
  player; 3 full kill -> plant -> grow -> harvest cycles completed.

No game code was changed for this playtest. Fork head is still `1e2c98f`;
only `playtest/` is untracked. Clean clone untouched.

## Verdict: the wild slice works end to end

The full loop plays: plant -> grow -> harvest -> sell/buy/eat, fight the
critter, plant its strange seed, harvest exotic corn, and the farm visibly
turns stranger as Influence rises. All HUD numbers matched the design
tuning at every step.

## Pass / fail

| Check | Result | Evidence |
|---|---|---|
| Window opens and renders under Xvfb | PASS | `01-startup.png`, `2x-startup.png`: farm, home, fence, thicket, player, critter all visible; no missing textures |
| HUD readable, no clipping | PASS | All screenshots: title, energy/gold/Influence line, status line and hint line each fit on one line at 1280x720. The earlier 520px-panel worry did not materialise — the panel stretches across the window |
| Move (WASD/arrows) | PASS | `02-moved.png`: player visibly moved north, camera followed; bot runs show the player steering to the critter |
| Plant (E near plot) | PASS | `03-planted.png`: "Planted a corn seed.", seeds 1->0, energy 100->95, "Plots: 1 growing", young sprouts visible |
| Grow (5s) | PASS | `04-ready.png`: "Corn is ready! Press E to harvest.", "Plots: 1 ready", tall corn visible |
| Harvest (E) | PASS | `05-harvested.png` and `08-second-harvest.png`: "Harvested corn.", corn 0->1, energy -5 each time (95->90, 85->80) |
| Sell (Q) | PASS | `06-sold.png`: "Sold corn for 8g.", corn 1->0, gold 10g->18g |
| Buy seed (B) | PASS | `07-bought.png`: "Bought a corn seed.", gold 18g->13g, seeds 0->1 |
| Eat (R) | PASS | `09-eaten.png`: "Ate corn (+energy, +1 seed).", energy 80->100 (capped), corn 1->0, seeds 0->1 |
| Space reaches `_UnhandledInput` | PASS | `11-swing.png`: "Swung at empty air." — the out-of-range branch proves Space reaches `TrySwing` |
| Critter wanders | PASS | Critter in a different spot in nearly every screenshot; bot tracked its eyes moving ~40px/s |
| Critter hit / HP drops | PASS | `bot2.log`: "Hit the critter! (2 HP left.)" then "(1 HP left.)", knockback visible in screenshots |
| Critter defeat / strange seed drop | PASS | `bot2.log` x3: "The critter drops a strange seed! (Respawns in 20s.)", "Critter: gone (20s)", strange seeds 0->1 |
| Critter respawn (20s) | PASS | `bot2.log`: "Something stirs in the thicket again...", "respawn: critter visible again", 3 cycles completed |
| Plant strange seed | PASS | `2x-cycle1/2/3-planted.png`: "Planted a strange seed. The soil darkens a little.", strange seeds 1->0, "Plots: 1 growing" |
| Exotic corn distinct at 0.75 zoom | PASS | `2x-cycle3-grown.png`: "Strange corn is ready. It hums faintly." — dark purple/black stalks, unmistakable next to normal green corn |
| Exotic harvest / Influence +10 | PASS | Harvests: Influence 0->10->20->30, strange corn 0->1->2->3; energy -5 per harvest (90/80/70) |
| Influence tier-up + tint | PASS | `2x-cycle3-harvested.png` / `2x-final.png`: title "VibeGame - Something stirs", Influence 30, "The corn hums faintly at dusk. Something is stirring." Farm dirt visibly shifted tan-brown -> dusty mauve/purple; home planks tinted too |
| Multi-plot farming (6 plots) | PARTIAL | Only one plot was exercised per run (the bot always planted the nearest). All 6 plots exist in code and the nearest-plot logic picked the same plot each time. Planting on a second plot was not verified |
| Strange-corn sell (25g) | NOT TESTED | Never sold a strange corn; Q was only used on normal corn (8g) |

## Godot log outcome

- `godot.log` (run 1) and `godot2.log` (run 2): no script errors, no
  missing textures/nodes, no gameplay errors in ~7 minutes of play.
- Expected environment noise only: Vulkan `VK_KHR_surface` missing ->
  fell back to OpenGL 3 / llvmpipe; ALSA no audio device -> dummy driver.
- Shutdown: both runs ended with the Godot process dying from signal 11
  on shutdown (run 1: full crash dump in `godot.log`; run 2: exit code
  -11, no dump text, only `BadWindow`/`BadDrawable` XServer errors at the
  very end). Gameplay was unaffected. Likely a Godot Mono + llvmpipe
  teardown artifact in this VM, but it needs a clean-quit check on a real
  machine. Note the game also has no quit key at all — the only way out
  is closing the window.

## Observations (not failures)

1. **The player can walk off the farm into the grey void.** Run 1's
   blind diagonal walk left the farm entirely (`10-thicket.png`,
   `12-swing2.png`): no world bounds, no ground beyond the 4x4 patch.
   A real player will do this by accident.
2. **Farmland plots barely read as tilled soil.** The 6 `dirtFarmland`
   tiles look almost identical to the `dirt` tiles at 0.75 zoom; the
   plots only become visible once a crop sprouts. Worth a stronger
   farmland texture/tint.
3. **Combat is hard to aim blind.** Swing range is 95px and the critter
   wanders ~40px/s plus 30px knockback per hit, so a human will whiff
   a lot without a swing indicator or a slightly larger range. The bot
   needed 15 "Swung at empty air" whiffs across both runs to land 9 hits.
4. **OCR quirk, not a game bug:** tesseract sometimes read "1 strange
   corn" as "0 strange corn" in the `2x-plant-try*.png` reads. The
   harvested screenshots confirm the true counts (1 -> 2 -> 3).
5. `xdotool windowactivate` fails under bare Xvfb (no window manager),
   but keys still reached the game — focus defaults to the only window.
   `windowfocus` was used instead.

## Still needs a real Play test on Darnell's machine

- Planting on a second/third plot at once (multi-plot in parallel).
- Selling a strange corn (25g) and buying with the proceeds.
- Whether the SIGSEGV-on-quit reproduces on Windows with real GPU
  drivers, and adding a quit key.
- Feel: movement speed, swing range, critter wander, and the Influence
  tint at tiers 2-3 (50/75) — tier 1 is subtle by design.
- World bounds / what happens walking off the farm edge.

---

# Fix/rough-edges playtest — 2026-12-09

Branch `fix/rough-edges` (all changes in `scripts/Main.cs` only), three
Xvfb runs plus a final shipped-build sanity run. Bots: `/tmp/fix1_bot.py`
(run 1), `/tmp/fix1b_bot.py` (clean multi-plot rerun),
`/tmp/fix1c_bot.py` (arc-only), `/tmp/fix1_final_run.sh` (shipped build).
Logs: `fix1-bot.log`, `fix1b-bot.log`, `fix1c-bot.log`,
`fix1-final-bot.log` (plus `fix1*-godot.log`).

## Verdict: all rough edges fixed and verified in screenshots

Bounds hold, plots read clearly, the swing ring shows and hits land,
Esc quits cleanly, the HUD fits, multi-plot farming works, and a strange
corn sells for 25g. Two real bugs were found and fixed along the way
(spawn dead-zone for E; arc polygon that rendered nothing).

## Pass / fail

| Check | Result | Evidence |
|---|---|---|
| `dotnet build` 0 warnings / 0 errors | PASS | Final build: 0 warnings, 0 errors |
| Headless smoke (`--quit-after 180`) exit 0, no errors | PASS | `fix1-final-headless.log`: exit 0; only the known Vulkan/ALSA environment noise |
| Player cannot leave the farm | PASS | `fix1-02-bounds-se.png`, `fix1-03-bounds-nw.png`, `fix1-04-bounds-n.png`, `fix1-05-bounds-e.png`, `fix1-final-03-bounds-se.png`: 4–5s walks into every corner/edge end at the fence, player still on dirt, no grey void anywhere (dark-green clear colour past the fence) |
| Fence / visible edge | PASS | Same screenshots: low-fence front edges, tall-fence back edges, darker perimeter tiles |
| Plots read as tilled soil at 0.75 zoom | PASS | `fix1-14-multi-planted.png`, `fix1b-04-multi-planted.png`: dark-brown plots with black diamond borders, unmistakable vs dirt even empty; sprouts visible on planted plots |
| Swing indicator arc shows on swing | PASS | `fix1c-02-arc.png`: gold ring around the player 1s after Space ("Swung at empty air."); `fix1c-03-arc-gone.png`: ring gone after the timer expires |
| Swing range 95 → 120px, hits land | PASS | Run-1 hunt: 13 iterations, 5 swings (3 hits, 2 whiffs), critter 3 HP → dead; `fix1-17-after-hunt.png` |
| Swing cooldown shown | PASS | HUD line `Swing: READY (Space)` / `Swing: 0.3s` in every screenshot |
| Esc quits | PASS | `fix1-final-bot.log`: "Esc quit exit code: 0" (also run 1 and run 1b: exit 0) |
| HUD no clipping at 1280x720 | PASS | All screenshots: 7 lines (title, resources, Influence + bar, status, swing, hint) each fit; Influence bar track now visible with violet fill |
| Multi-plot planting (3 plots in parallel) | PASS | `fix1b-04-multi-planted.png`: 3 growing; `fix1b-05-multi-ready.png`: "3 ready, 0 growing"; `fix1b-06-multi-harvested.png`: "Bag: 3 corn", energy 70 (3× plant + 3× harvest) |
| Strange-corn sell (25g) | PASS | `fix1-23-sell3.png`: "Sold strange corn for 25g.", gold 16g → 41g, strange corn 1 → 0; `fix1-24-sell4.png`: "Nothing to sell." |
| Exotic cycle still works (regression) | PASS | Run 1: kill → strange seed → plant → "Strange corn is ready." → harvest, Influence 0 → 10 |
| Existing controls unbroken (E/Q/B/R/Space/WASD) | PASS | Run 1 + rerun: plant/harvest/sell/buy/eat/swing/move all exercised with the same keys |

## SIGSEGV-on-quit

- Quitting with **Esc**: exit code **0** in all three runs that used it
  (run 1, run 1b, final). Clean.
- Closing the **window** (`xdotool windowclose`): still exit code **-11**
  (phase A of run 1), same as the previous playtest. Unchanged by this
  slice, game logic unaffected, and there is now an in-game quit path
  that does not trigger it. Left as a VM-teardown artifact; needs one
  clean-quit check on a real machine (Windows, real GPU drivers).

## Bugs found by this playtest (both fixed in the branch)

1. **Spawn dead-zone for E.** Spawn sits 128px from the nearest plot;
   E only reached 120px, so the first E press at spawn did nothing
   (run 1: `fix1-12-plant1.png`, energy 100, seeds 3, 0 growing).
   Fixed: E radius 120 → 140px (plots are 143px apart, so no
   ambiguity). Verified: `fix1b-02-spawn-plant.png` plants at spawn,
   and `fix1-final-02-spawn-plant.png` re-verifies it on the shipped
   build.
2. **Swing arc rendered nothing.** The ring `Polygon2D` repeated its
   seam vertex (first point == last point); Godot's triangulator
   dropped the whole polygon. Fixed by removing the duplicate seam
   points (96 points, no repeats) and adding `ZIndex = 100` so it
   draws over the y-sorted ground. Verified visually
   (`fix1c-02-arc.png`).

## Playtest harness gotchas hit this run (also in NOTES.md)

- `scrot` never overwrites: reusing a filename writes `_000`/`_001`
  suffixed files. The first arc test read stale files and reported
  "0 changed px" three times before the mtimes gave it away.
- `pkill -f 'Xvfb :99'` inside a `bash -c` string kills the shell
  itself; a `build && launch &` backgrounding raced the game launch
  against the build and loaded a stale DLL once.
- `scrot` latency here is ≥0.4s, longer than the 0.25s arc — the arc
  was verified by temporarily lengthening it to 5s, then reverting
  to 0.25s for the shipped build.

---

# art/pass — placeholder art slice (2026-12-09)

Xvfb run (`art2-drive.sh`, `art2-godot.log`, screenshots `art2-01/02/03`):
Godot 4.7.2 Mono under Xvfb `:99`, 1280x720, scripted keys (no bot).
Branch `art/pass` (8 cleaned AI-generated sprites wired as a visible
showcase; no gameplay change).

## Pass / fail

| Check | Result | Evidence |
|---|---|---|
| `dotnet build` 0 warnings / 0 errors | PASS | Final build: 0 warnings, 0 errors |
| Headless import exit 0, no errors | PASS | `art2-import.log`: exit 0, 0 error lines; all 8 cleaned PNGs + 3 raw sheets got `.import` files |
| Headless smoke (`--quit-after 180`) exit 0, no errors | PASS | `art2-headless.log`: exit 0; only the known Vulkan/ALSA environment noise |
| Xvfb run, Esc quits cleanly | PASS | `art2-drive.sh`: `GODOT EXIT: 0`; log's 9 "error" lines are all the known Vulkan `VK_KHR_surface` / ALSA no-device noise, same as prior slices |
| 3 villagers render, no solid-background box | PASS | `art2-01-spawn.png`: straw-hat woman (red apron), blue-vest shopkeeper, green gardener with watering can, standing east of the farm; transparent backgrounds, no green box or halo |
| Exotic plant + strange animal render | PASS | `art2-01-spawn.png` / `art2-02-thicket.png`: tall purple glowing corn stalk and purple horned chicken-creature by the thicket; no box, no halo |
| 3 biome ground tiles render on-grid | PASS | `art2-03-biomes.png`: forest (dark green, ferns), mine (grey pebbles), exotic (deep purple, glowing crystals) — three diamonds aligned to the grid, no box |
| HUD / existing gameplay unbroken | PASS | All three screenshots: HUD lines identical to prior slices; player walks, camera follows; no script errors in `art2-godot.log` |

## Observations (not failures)

1. **Showcase placement is provisional.** The villagers stand in a
   row on open dirt east of the farm, the plant/animal sit by the
   thicket, and the biome tiles are a 3-tile patch in the NW dirt.
   They have no behaviour and no names; slices 3-5 decide where
   NPCs live and how biomes connect.
2. **The exotic plant overlaps the thicket fence visually** (plant at
   grid (4,0) stands in front of the fence at (3,0)). Reads fine as a
   plant in front of a fence, but a real exotic-crop sprite will want
   its own plot placement, not the thicket corner.
3. **The forest tile's ferns are faint at 0.75 zoom** — thin light
   strokes on dark green. The tile still reads as distinct from dirt;
   a bolder fern or a lighter moss base would help if forest floor
   becomes a real biome.
4. Cleanup note for the next art pass: the generator's "solid bright
   green" background is not pure — it carries speckle at greenness
   247-249 — and wide hat brims cross sheet thirds. The cleanup
   script (`art/_generated/cleanup.py`) handles both (ramp top 246,
   largest-connected-component crop); reuse it, don't re-derive it.

---

# feat/map-biomes — sprawling map slice (2026-12-09)

Branch `feat/map-biomes`, merged to fork master 2026-12-09. One file
changed: `scripts/Main.cs` (621 insertions, 159 deletions). No images
or videos made; no new art — all sprites are the cleaned art/pass
placeholders or Kenney pack tiles, paths verified on disk.

Runs: `map3-drive.sh` (run 1: farm → Forest → Mines → locked gate),
`map3b-drive.sh` (run 2: the exotic chain, blind script), `map3c`
(interactive Xvfb session: Forest gather/critter, return, Mines
funnel — this run found the area-label bug), `map3d` (interactive:
Mines after the fix), `map3e` (interactive: full exotic chain).
Screenshots `map3-*.png`, `map3c-*.png`, `map3d-*.png`,
`map3e-*.png`; logs `map3-godot.log`, `map3b-godot.log`,
`map3c-godot.log`, `map3d-headless.log`.

## Pass / fail

| Check | Result | Evidence |
|---|---|---|
| `dotnet build` 0 warnings / 0 errors | PASS | Final build after the area-label fix: 0 warnings, 0 errors |
| Headless smoke (`--quit-after 180`) exit 0, no errors | PASS | `map3-headless.log` (pre-fix build) and `map3d-headless.log` (fixed build): exit 0, 0 error lines |
| Xvfb run, Esc quits cleanly | PASS | All runs: `GODOT EXIT: 0`; the 9 "error" lines in every godot log are the known Vulkan `VK_KHR_surface` / ALSA no-device noise, same as prior slices |
| Farm → Forest walkable, distinct | PASS | `map3-02-forest.png` (Area: Forest, green fern floor, dirt trail, mossback visible), `map3c-01-forest.png` (west edge, fences + dark-green clear colour beyond, no void) |
| Forest boundary pins, no void | PASS | `map3-02b-forest-edge.png`: player pinned at the NW corner, fences all round, dark green beyond |
| Forest gather works | PASS | `map3c-04-gather2.png`: "Gathered wood.", Wood: 1, Energy 95/100; node disappears |
| Forest critter works | PASS | `map3c-09-mossback-hit3.png`: mossback killed (2 HP), "Strange seeds: 1", "Critters: 3/4 alive" |
| Farm → Mines walkable, distinct | PASS | `map3d-01-mines.png`: Area: Mines, grey pebble floor, ladder + sack decor, fences; `map3-06-mines.png` (blind run 1) shows the mines from the farm's north edge but the player never entered — see note below |
| Mines gather works | PASS | `map3d-03-ore2.png`: "Gathered ore.", Ore: 1; crate node disappears |
| Mines critter works | PASS | `map3d-05-pebbleback2.png`: pebbleback killed (4 HP), "Strange seeds: 1", "Critters: 3/4 alive" |
| Exotic gate locked below Influence 25 | PASS | `map3-10-gate-locked.png` and `map3-19-exotic.png`: "A strange stillness bars the way south. The farm must change first (Influence 25).", Area stays Farm, player pinned at the gate |
| Exotic gate opens at Influence 30 (tier 1) | PASS | `map3e-09-harvest3.png`: title "VibeGame - Something stirs", "Influence: 30 / 100", "The way south stands open now — the exotic grove awaits.", gate-locked note gone from the Area line |
| Exotic grove walkable, distinct | PASS | `map3e-10-exotic.png`: Area: Exotic, purple crystal floor, starling + starblooms, open gate behind, dirt trail |
| Exotic starbloom gather feeds the chain | PASS | `map3e-14-starbloom4.png`: "Gathered a rare starbloom. It folds into a strange seed.", Strange seeds: 1 |
| Exotic critter works | PASS | `map3e-15-starling.png`: starling killed (5 HP), "Strange seeds: 2", "Critters: 3/4 alive" |
| Return trip Exotic → Farm | PASS | `map3e-16-return.png`: Area: Farm, open gate visible behind the player, plots + villagers |
| Farm loop unbroken | PASS | Three full plant → grow → harvest cycles in `map3e` (strange corn, +10 Influence each); a normal-corn plant + harvest in `map3b` run 2 (`map3-14-harvest1.png`); a corn seed planted by accident in run 1 grew to ready (`map3-08-mines-critter.png`, "Plots: 1 ready") |
| HUD: area readout + resources line | PASS | All screenshots: "Area: Farm/Forest/Mines/Exotic" and "Wood: n · Berries: n · Stone: n · Ore: n" lines present, no clipping at 1280x720 |

## Bug found and fixed by this playtest

**Area label read "Farm" while standing in the Mines** (`map3c-13-mines.png`).
Cause: `CurrentAreaName()` rounded the player's fractional grid
position to the nearest cell, but the walkable range of a rect extends
0.5 past its outer cell centres — a player pinned on the mines' east
edge (gx ≈ 5.5) rounds to cell 6, which is outside `MinesRect`.
Fix (same commit, before merge): area detection now tests continuous
containment against each rect's [min − 0.5, max + 0.5] bounds
(`ContainsGridPoint`), the same bounds `ClampToRect` uses. Verified
in `map3d-01-mines.png` (same spot now reads "Mines"). The clamp
itself was never wrong — only the label.

## Notes / observations (not failures)

1. **Blind-script navigation misses corridor mouths.** Run 1's
   diagonal to the mines arrived at the farm's north wall west of the
   corridor mouth and never entered (`map3-06/07/08-mines*.png` are
   all on the farm). The fix was interactive driving, not code: the
   reliable pattern is wall-sliding (hold Up to the north edge, then
   Right along it — the corridor "catches" the player when gx enters
   its range). Future blind scripts should use funnels, not diagonals.
2. **Screen vs world pixels bite twice.** Camera zoom is 0.75, so
   swing range 120 world px is only 90 screen px, and gather radius
   140 world px is 105 screen px. Two forest-gather misses and
   several critter "Swung at empty air" results were the player
   standing just outside the range while the target looked close.
   Also, node interact points are at the sprite's feet (tile diamond
   centre), which sits well below the visual bulk of tall sprites
   (planks, crate, starbloom) — aim for the feet, not the visual
   centre. Nothing to change in code yet, but the 140px gather radius
   and 120px swing range feel tight for how far apart things look;
   a tuning pass may want +20–30px on both.
3. **Berries and stone were not individually gathered** (wood and ore
   were). All four kinds share the one `TryGather` path and all ten
   nodes render; the two untested kinds are the same code with a
   different label/counter. Worth one E-press each in a later slice.
4. **The exotic grove's south edge was not pinned explicitly.**
   Fences ring it (visible in `map3e-14-starbloom4.png`) and the clamp
   is one shared function already pinned at the forest and mines
   edges; no separate pin test was run there.
5. **Critter hunts are RNG-heavy from a fixed spot.** The farm
   critter's wander (±100px) vs the 120px swing range means a
   12-swing burst from one spot lands a kill roughly 2 times in 3
   (run 2: 2 of 3 bursts; map3e: 2 of 3 bursts needed a chase).
   Chasing the visible blob works fine; a stationary player waiting
   for the critter to wander into range does not.
6. **The grove is visible from the farm's south edge** before it
   opens (purple floor + starbloom at the bottom of
   `map3-05-back-farm.png` and `map3-10-gate-locked.png`) — reads as
   a tease for the locked area, not a leak.
7. **First headless run of the slice aborted (exit 134)** because the
   shell had no `DOTNET_ROOT`/`PATH` export, so Godot could not load
   the .NET runtime (`dotnet: not found`). Environment, not code —
   re-running with the exports in the same command passed. The drive
   scripts export them; don't run Godot bare in a fresh shell.

# feat/npcs — villagers + trader shop slice (2026-12-09)

Branch `feat/npcs`, merged to fork master 2026-12-09. Files changed:
`scripts/Main.cs`, `README.md` (controls), `NOTES.md` (slice notes).
No images or videos made; the three villager sprites are the cleaned
art/pass placeholders (`art/_generated/clean/villager-*.png`), now wired
as real NPCs instead of showcase sprites.

Runs: `npc4-drive.sh` (run 1, blind script — died halfway, see the
script-failure note below) and an interactive Xvfb session (run 2,
`npc4b-*.png`, log `npc4b-godot.log`) that drove everything by
screenshot. Headless log `npc4-headless.log`.

## Pass / fail

| Check | Result | Evidence |
|---|---|---|
| `dotnet build` 0 warnings / 0 errors | PASS | `VibeGame -> .godot/mono/temp/bin/Debug/VibeGame.dll`, 0 warnings, 0 errors |
| Headless smoke (`--quit-after 180`) exit 0, no errors | PASS | `npc4-headless.log`: exit 0, 0 error lines |
| All 3 NPCs visible in the farm area, with name tags | PASS | `npc4b-01-spawn.png`: Mabel (straw hat), Bram (blue vest), Pip (green, watering can) clustered east of the plots, name tags visible; also `npc4-02-mabel-line1.png` |
| NPCs wander/idle in the farm area (never through a fence / off the map) | PASS | NPC positions differ in nearly every screenshot (e.g. Mabel/Bram/Pip regroup between `npc4b-01`, `npc4b-03`, `npc4b-15`, `npc4b-20`); all stay inside the fenced farm dirt, none ever on a plot or in a corridor |
| E talks to Mabel (dialogue visible) | PASS | `npc4b-02-mabel-open.png`: panel "Mabel — elder farmer", "Sixty years I've tilled this dirt..."; run 1 `npc4-03-mabel-line2.png` (line 1) and `npc4-05-mabel-closed.png` (line 3, "Bram overcharges for seed...") |
| E talks to Pip (dialogue visible) | PASS | `npc4b-17-pip-line1.png`: "Pip — gardener", grove-gate hint; `npc4b-19-pip-line3.png`: "Water the strange corn twice and talk to it once..." |
| E talks to Bram → shop opens (not a dialogue) | PASS | `npc4b-08-shop-open.png`: "Bram's Shop — Coin for corn, seed for soil...", items 1/2/3, S sell line, "Gold: 10g" |
| Shop buy works (gold changes correctly) | PASS | `npc4b-09-shop-bought-corn.png`: "Bought a corn for 10g.", gold 10→0g, corn 0→1; `npc4b-11-shop-bought-seed.png`: "Bought a corn seed for 5g.", gold 8→3g, seeds 1→2 |
| Shop sell works (gold changes correctly) | PASS | `npc4b-10-shop-sold.png`: "Sold corn for 8g.", gold 0→8g, corn 1→0 |
| Shop refuses a purchase you cannot afford | PASS | `npc4b-12-shop-too-poor.png`: "Not enough gold for a strange seed (30g).", gold stays 3g, seeds stay 2 |
| Shop blocks farm keys while open | PASS | `npc4b-13-shop-blocked.png`: after Space + E + Q the shop is still open, message unchanged, gold still 3g, "Swing: READY (Space)" — no swing or sell fired; log has no "Swung at empty air" / "Sold corn" lines from the shop session |
| Shop blocks movement while open | PASS | `npc4b-14-shop-nomove.png`: holding Right for 1s with the shop open leaves the camera framing pixel-identical to `npc4b-13` |
| Esc closes the shop (does not quit) | PASS | `npc4b-15-shop-closed.png`: panel gone, game alive, hint back to "E talk to Bram (shopkeeper) · ... · Esc quit" |
| Esc closes a dialogue (does not quit) | PASS | `npc4b-03-mabel-esc-closed.png`: panel gone, game alive, hint "E talk to Mabel (elder farmer) · ..." |
| Walking away closes a dialogue | PASS | `npc4b-20-walkaway.png`: after walking up-left from Pip, panel gone, hint back to default |
| NPC talk beats plot on E (priority) | PASS | `npc4b-02-mabel-open.png`: at spawn both plot (2,2) (128px) and Mabel (143px) are in range; E talked, seeds stayed 1, energy stayed 100 — nothing planted |
| Farm loop still works after the shop | PASS | `npc4b-21-plant.png`: "Planted a corn seed.", energy 100→95, seeds 2→1, "Plots: 1 growing", young sprout visible |
| Esc quits when no shop/dialogue is open | PASS | After the plant, Esc: no Godot process remains (`ps aux \| grep [G]odot` empty), log ends cleanly with the Pip lines, no crash text. Exact exit code was not captured — the game was launched detached via `setsid`, so there was no parent shell to report it; prior slices established Esc-quit as exit 0 and nothing in this log suggests otherwise |
| Godot log clean apart from known noise | PASS | `npc4b-godot.log`: the 9 "error" lines are the known Vulkan `VK_KHR_surface` / ALSA no-device noise, same as prior slices; all `[npc]`/`[shop]` markers read as expected (2x Mabel talk, shop open, buy 10g, sell 8g, buy seed 5g, failed buy 30g, shop closed, 3x Pip lines) |

## Notes / rough edges found

1. **Blind scripts cannot drive wandering NPCs.** Run 1 (`npc4-drive.sh`)
   died halfway: after Mabel's dialogue was closed by E, the script
   pressed E again expecting a re-talk, but Mabel had wandered out of
   range, so nothing opened and the next Esc quit the game. Everything
   after that ran against a dead window. Run 2 drove interactively
   (screenshot → read → steer) and passed everything. The HUD hint
   ("E talk to X") is the reliable sensor for whether an NPC is in
   range; the `[npc]`/`[shop]` log markers are reliable only in the
   final log, not as live signals (Godot stdout is block-buffered when
   redirected). Future blind scripts should use fixed geometry only.
2. **`pgrep -f` self-matches.** The checking shell's own command line
   contains the pattern, so `pgrep -f "Godot_v4.7.2"` reported "STILL
   RUNNING" after the game had already quit. Use `ps aux | grep
   [G]odot` or `kill -0 $PID` instead.
3. **The three villagers cluster.** Their home patches overlap heavily
   (homes one cell apart), so they drift into one knot and Mabel kept
   answering E when Bram was the target — isolating Bram took three
   steering moves and an OCR read of the hint line. It reads as a
   village knot, which is charming, but spreading the homes apart
   (Mabel by the home, Pip by the gate) would make each NPC easier to
   approach. Open question for Darnell, not a bug.
4. **The player is easy to lose behind the NPCs.** Villager sprites are
   256x512 and the player is a ~30px yellow polygon; standing behind a
   villager hides the player completely. The camera centres on the
   player, so the framing still tells you where you are, but a bigger /
   more distinct player sprite would help. Pre-existing (not this
   slice's scope).
5. **Shop panel overlaps the HUD status line while open.** Centred
   660px-wide panel covers "Bag: ..." in the HUD. The panel's own
   gold/bag line carries the numbers while shopping, so nothing is
   lost — cosmetic only.
6. **E-priority edge verified at spawn only.** NPC + plot both in range
   was exercised at spawn (Mabel vs plot (2,2)); the priority is one
   `if` in `_UnhandledInput`, and the code reads plainly, but no
   second both-in-range spot was tested.
7. **Influence-tied dialogue lines not playtested at tier 1+.** Mabel's
   tier-1 opener and Pip's third line are computed from
   `_influenceTier` at talk time; this run stayed at Influence 0, so
   those branches are code-reviewed, not screenshot-verified. Worth
   one check in a later slice (grow strange corn to 25, then talk).

# feat/loop — crafting + automation slice (2026-12-09)

Branch `feat/loop`, merged to fork master 2026-12-09. All changes in
`scripts/Main.cs` only. Build: `dotnet build VibeGame.csproj -c Debug`
0 warnings, 0 errors. Headless smoke (`godot --headless --path <fork>
--quit-after 180`): exit 0, 0 error lines. Xvfb playtest 1280x720,
interactive (screenshot → read → steer), two sessions: session 1
(game PID 17196) was cut short by a VM restart at 09:49 EST — code
unchanged, screenshots kept; session 2 (game PID 2598) re-verified the
remaining items from a fresh game. Screenshots `loop5-01`–`loop5-84`
(session 1) and `loop5-85`–`loop5-177` (session 2), log
`playtest/loop5b-godot.log`.

## Verdict: crafting and automation both work, and the farm loop still works end to end

All three recipes were made and their effects verified on screen; the
tamed critter was unlocked and visibly harvested a ready plot without
the player pressing E; tier-1 dialogue (Mabel + Pip) and E-priority
away from spawn were both verified; the farm loop (plant / harvest /
sell / buy / eat / swing / shop / dialogue / areas) was re-checked in
the same run. One pre-existing gap remains: stone gathering is still
unverified (see below).

## Pass / fail

| Check | Result | Evidence |
|---|---|---|
| Build 0 errors | PASS | `dotnet build` 0 warnings, 0 errors |
| Headless smoke exit 0, no errors | PASS | `loop5-headless.log` |
| Meal craft (1 corn + 2 berries) | PASS | session 1 `loop5-25` (Corn 1→0, Berries 2→0, Meals 0→1); session 2 `loop5-161` (same) |
| Meal F-eat (+60 energy) | PASS | `loop5-162` "Ate a hearty meal (+60 energy)." Energy 25→85, Meals 1→0 |
| Fertiliser craft (1 strange corn + 1 ore) | PASS | `loop5-146` "Crafted strange fertiliser." Fertiliser 0→1, Ore 1→0, strange corn 2→1 |
| Fertiliser G effect (instant Ready) | PASS | `loop5-150` "Strange fertiliser! The crop ripens all at once." Fertiliser 1→0, plot Ready the same second (clean test: G pressed 0.5s after planting, so it cannot be natural growth) |
| Hoe craft (2 ore + 3 wood, +1 yield) | PASS | session 1 `loop5-76` "Crafted a sturdy hoe." Wood 3→0, Ore 3→1, Hoe: sturdy (+1) |
| Hoe second attempt refused, not charged | PASS | session 1 `loop5-77` "You already have the sturdy hoe." |
| Craft refusals (no ingredients) | PASS | session 1 `loop5-26` "Strange fertiliser needs 1 strange corn and 1 ore." Counts unchanged |
| Tame a critter (T, 1 strange corn) | PASS | `loop5-170` "The thicket critter eats the strange corn... and stays." Helper line: "tamed thicket critter — harvests ready plots (every 10s)", Bag strange corn 1→0 |
| Helper harvests a ready plot | PASS | `loop5-174` "Your helper harvested corn." Bag 0→1, plots empty — no E pressed during the 48s wait |
| Space does not hit the tamed critter | PASS | `loop5-176` "Swung at empty air." with the tamed critter ~80px away (inside 120px range), Critters 4/4 alive |
| Influence tier 1 reached (30) | PASS | `loop5-125` "The way south stands open now — the exotic grove awaits." Title "Something stirs", farm tinted violet |
| Mabel tier-1 dialogue | PASS | `loop5-127` "The farm hums at dusk now — I feel it in my knees before I hear it. Something's waking, dear. Mind what you feed it." |
| Pip tier-1 third line | PASS | `loop5-134` "See? The gate stands open. Mind the starling — it bites, and it drops a strange seed when it falls." |
| E-priority away from spawn | PASS | `loop5-175` standing at the plots with Mabel in range, E opened her dialogue instead of interacting with the plot |
| Berries gathered individually | PASS | `loop5-156` "Gathered berries." Berries 0→1; `loop5-157` regrown node gathered again, Berries 1→2 |
| Ore gathered (mines crate) | PASS | `loop5-139` "Gathered ore." Ore 0→1, Energy 60→55 |
| Strange seed bought from Bram (30g) | PASS | `loop5-123` "Bought a strange seed for 30g." Gold 43→13, Strange seeds 0→1 |
| Q sell order (corn first, then strange corn) | PASS | `loop5-114` "Sold strange corn for 25g." after the corn sold; Gold 10→43 total |
| R eat raw corn | PASS | `loop5-177` "Ate corn (+energy, +1 seed)." Energy 80→100, Seeds 0→1 |
| Farm loop end to end | PASS | Plant/harvest/sell/buy/eat/swing/shop/dialogue/areas all exercised this run; Areas Farm, Forest, Mines all visited |
| Stone gathering | NOT VERIFIED | Session 1: stone nodes (grey hay bales, (0,-8), (-1,-11)) gave "Nothing to gather here." Stone has no recipe use; playtest gap only |
| HUD fits at 1280x720 | PASS | Helper line + Meals/Fertiliser counts + C/F/G/T hint all render without clipping in every screenshot |

## Notes / observations (not failures)

1. **The third critter hunt stalled, and the shop saved the run.**
   The thicket critter's wander (±100px around home (3,0)) plus the
   slow-mo llvmpipe movement made screenshot-chasing unreliable:
   ~15 turns of swings missed. The deterministic fallback worked:
   sell corn (8g) + strange corn (25g) → buy a strange seed from Bram
   (30g) → plant → harvest → Influence 30. The 30g strange-seed price
   is the fallback that makes the exotic chain unblockable; that is
   the design working, not a workaround.
2. **The camera follows the player, so the player icon is always near
   screen centre.** Chasing a critter by absolute screen position
   fails; read the critter's offset from the player icon instead.
   Camp-and-swing / camp-and-T at the critter's home is the reliable
   method (worked for the kill in session 2 and for the tame).
3. **First G test was inconclusive.** The plot showed "1 ready" but G
   reported "No growing crop close enough to fertilise" and the
   fertiliser was not consumed — the corn had grown on its own in the
   gap between commands (growth is 5s game time, and game time runs
   faster than the ~1/3 estimate when the window is idle). The clean
   retest pressed G 0.5s after planting in the same command and
   proved the instant-ready effect.
4. **The NPC knot keeps handing you Pip.** Mabel, Bram and Pip wander
   into one knot east of the plots; E takes the nearest, so reaching
   Bram for the shop took three steering moves and a hint-line read
   ("E talk to Bram (shopkeeper)"). Same lesson as slice 4: the HUD
   hint is the sensor, not the sprite positions.
5. **Corner-pin traps, again.** The mines' south edge pinned the
   player (Right/Down did nothing) until Left slid them west along
   the edge to the corridor mouth; the farm's SW corner pinned them
   until Up moved them into the forest band first. The clamp slides
   along the walkable-union boundary, and convex corners only release
   in one direction. Documented in NOTES.md; not a bug, but the
   navigation cost is real under slow-mo.
6. **The purple bird decor is still a swing trap.** The showcase
   animal at (5,0) uses the starling sprite and sits 2 cells east of
   the thicket critter's home; swings at it always miss. It wasted
   several swings this run before the code was re-read.
7. **Godot stdout is block-buffered when redirected** (same as slice
   4): `[craft]` / `[helper]` / `[npc]` markers are reliable only in
   the final log, not live. Screenshots are the live sensor.
8. **VM restart mid-playtest (09:49 EST).** Session 1's game and
   Xvfb died; the workspace, code, and all `loop5-*` screenshots
   survived. Session 1 evidence (meal/hoe craft, refusals) stands
   because the code did not change; session 2 re-verified everything
   else from a fresh game.


---

# fix/feel — stopped early at Darnell's direction (2026-12-09)

Branch `fix/feel`, merged to fork master 2026-12-09. All changes in
`scripts/*.cs` only (96 insertions, 27 deletions, 8 files): swing
range 120px → 145px, shared InteractRange 165px (was 140px) for
plots / gather / fertilise / tame, stone mill recipe 5 (2 stone +
2 wood, one-time, corn sells +2g forever via Q and shop S), decor
starblooms 0.6x scale + dull grey-violet (was full-size, lightly
dimmed). Build and headless smoke were run at merge time (see the
merge verification in the commit message); the Xvfb playtest below
was stopped early, so this section records a partial run, not a
full regression.

## Verdict: the feel fixes work as far as the stopped run reached; no new bug found

The run (`feel4-01`–`feel4-392`, log `playtest/feel4-godot.log`,
Godot PID 4779 under Xvfb `:99`, 1280x720) was stopped at 15:41 EST
on Darnell's instruction — coordinator closed, Godot + Xvfb stopped
mid-run, 392 screenshots kept. Everything the run reached passed;
the items it never reached are listed as NOT VERIFIED below, not as
failures.

## Pass / fail

| Check | Result | Evidence |
|---|---|---|
| Stone gathering (Mines grey hay bales) | PASS | `feel4-115`, `feel4-124`–`127`; `feel4-361` HUD "Gathered stone." — closes the slice-5 gap |
| Stone mill craft (2 stone + 2 wood) | PASS | Log "[craft] Crafted stone mill. Corn now sells +2g."; `feel4-133` / `152` / `358` |
| Mill refusal on second attempt (not charged) | NOT VERIFIED | Run stopped before a second mill attempt |
| Corn sells +2g via Q and via shop S | PARTIAL | Mill crafted and shop S sold strange corn for 35g (25g + Bram's +10g quest bonus) in the same run; a plain-corn Q sell at the new 10g price was not screenshot-verified |
| Bram's quest done (+10g first strange corn) | PASS | Log "[quest] Bram's quest done: first strange corn sold (+10g bonus)."; "[shop] Sold strange corn for 35g. Gold now 48g." |
| Villagers spread apart (no knot) | PASS | `feel4-392` at Influence 30: Pip by the plots, Bram east of them, Mabel elsewhere — E picks the intended villager's area |
| Farm loop at Influence 30 | PASS | `feel4-392`: Energy 50/100, Gold 28g, Bag 3 corn + 2 strange corn, "Something stirs", plots readable with diamond borders |
| Fenced south-area ground (Mines) | PASS | `feel4-361`: player at the fence line, dark-green clear colour past it, no void |
| Decor vs gatherable starbloom distinction | NOT VERIFIED | No grove screenshot pair in this run; the code change (0.6x scale + dull grey-violet) is in, the visual side-by-side is owed to Darnell's playtest |
| 165px interact range, E-priority edge case at spawn | NOT VERIFIED | Run stopped before the spawn E-priority check (NPC 150px vs plot 165px) |
| Exotic grove south-edge pin | NOT VERIFIED | South screenshots in this run are the Mines, not the grove |
| HUD fits at 1280x720 | PASS | Craft hint "1 / 2 / 3 / 5 craft", Mill line, and the full key list render without clipping in every screenshot checked |

## Notes / observations (not failures)

1. **The log's ERROR lines are environment noise.** 13 ERROR lines:
   a Vulkan `VK_KHR_surface` extension missing at startup under
   llvmpipe (the game still ran fine) and the usual exit-time
   unreferenced-static-string / thread-destroyed / RID-leak /
   PagedAllocator lines — the same VM teardown artifact as every
   earlier slice. No game-logic error appeared mid-run.
2. **The run was long and slow, not stuck.** Screenshots were still
   landing every few seconds at 15:41 (latest `feel4-392-mabel6`),
   and Godot had 33 minutes of CPU time — llvmpipe software
   rendering, same as the earlier slices. It was stopped by
   direction, not by a hang.
3. **What Darnell's playtest should cover:** the three NOT VERIFIED
   items above, plus the standing real-machine checks (feel at real
   frame rates, window-close quit on Windows, Influence tiers 2–3).

# fix/ui-pass — round-1 playtest (2026-12-09)

First playtest of the UI pass on branch `fix/ui-pass`: HUD, help
overlay, feed show/fade, shop buy, Mabel dialogue advance, craft
panel, Esc quit. Screenshots `ui5-01`–`ui5-20` (plus a separate
relaunch for the intro message, `ui5-20-intro.png`), log
`playtest/ui5-godot.log` (37 lines), exit `playtest/ui5-exit.txt`.
Build 0 warnings/errors; headless smoke exit 0 before the run.

## Verdict: the consolidation works, but the bar and the shop/craft panels are wider than the 1280px viewport — right edges cut off. Fixed on the same branch before merge (see round-2 section below)

## Pass / fail

| Check | Result | Evidence |
|---|---|---|
| Spawn: one status bar, 3 rows, 20–22px, no hint line, "H — help" affordance | PARTIAL — bar overflows right edge | `ui5-01-spawn.png`: row C truncated ("Helper: none — feed a wild critter a strange corn" runs off; "(T) · Hoe: plain" invisible); Influence bar track cut off top-right |
| H help overlay open / close | PASS (minor overlap note) | `ui5-02-help.png`, `ui5-03-help-closed.png`: opens/closes with H, controls legible; top edge covered the middle of bar row C |
| Plant → harvest, feed shows in one spot and fades | PASS | `ui5-04-planted.png`, `ui5-05-harvested.png`, `ui5-06-feed-faded.png`: "Planted a corn seed." / "Harvested corn." top-right, right-aligned 18px with outline; gone 6s later. Intro message verified on relaunch (`ui5-20-intro.png`) |
| Bram's shop: buy seed 5g, Esc close | PASS functionally; FAIL on panel width | `ui5-08-shop.png`, `ui5-09-shop-bought.png`: Gold 10g→5g, Seeds 0→1, green "Bought a corn seed for 5g."; bottom gold/bag line cut after "Ore:" — everything past it off-screen |
| Mabel dialogue: bottom-centre, E advances, Esc closes | PASS | `ui5-16-mabel-dialogue.png`, `ui5-17-mabel-line2.png`: name + text + "E — next line · Esc — close" footer; E advanced to the quest line ("Bring me 3 corn… 30g") |
| Crafting panel, Esc close | PASS functionally; FAIL on panel width | `ui5-18-craft.png`, `ui5-19-craft-closed.png`: bag line cut mid-line ("…Meals: 0 · Fertiliser: 0 · Preserves" — value missing) |
| Esc quit | PASS — exit 0 | `ui5-exit.txt` contains `0`; no Godot process remains |
| Log: no new error patterns | PASS | `ui5-godot.log`: 9 "error" matches, all known VM noise (6 ALSA, 3 Vulkan `VK_KHR_surface`); intro re-check log `ui5-intro-godot.log` also exit 0 |

## Defect found (fixed on the same branch, re-verified in round 2)

HBox rows do not wrap or shrink, and a panel sizes to its widest
child — so one over-long line (row C, the shop/craft bag line) made
the whole panel wider than the viewport. Fix: bar split into FOUR
rows with a shorter helper line and no tier name at tier 0; shop
gold line split in two, craft bag line in three; shop/craft/help
panels shifted down to clear the taller bar.

## Notes (not failures)

1. NPC name tags ("Bram", "Pip") float well above their sprites and
   can render on top of the status bar area — pre-existing cosmetic.
2. The title repeated "Sunny Acres" twice in row A ("Sunny Acres" +
   "Influence: 0 / 100 — Sunny Acres") — fixed by omitting the tier
   name at tier 0.

# fix/ui-pass — round-2 re-playtest (2026-12-09)

Focused re-check of the layout fix on branch `fix/ui-pass`: status bar
is now FOUR rows (A title/area/Influence+bar, B energy/bag/plots,
C resources/consumables, D helper/hoe+swing) with a shorter helper
line and no tier name at tier 0; shop gold line split in two, craft
bag line in three; shop/craft/help panels shifted down to clear the
taller bar. Screenshots `ui5b-01`–`ui5b-07`, log `playtest/ui5b-godot.log`,
exit `playtest/ui5b-exit.txt`.

## Verdict: the layout fix works — all four bar rows and both split bag lines fit inside the 1280px window; no panel overlaps the status bar

## Pass / fail

| Check | Result | Evidence |
|---|---|---|
| Spawn: all FOUR status-bar rows fully visible, nothing cut at the right edge | PASS | `ui5b-01-spawn.png`: row A (title + "Influence: 0 / 100" + bar), row B (Energy/Gold/Corn/Seeds/Plots), row C (Wood/Berries/Stone/Ore/Meals/Fertiliser/Preserves), row D ("Helper: none · Hoe: plain · Swing: READY") all inside the window |
| Influence bar full track with right edge inside the window | PASS | `ui5b-01-spawn.png`, pixel scan: bar spans x≈1100–1262 at y=30, right edge 18px inside the 1280px window |
| Help overlay top clear of the status bar (bar ends ~y=170) | PASS | `ui5b-02-help.png`: panel top edge at y≈192; H again closes it (`ui5b-03-help-closed.png`) |
| Shop: BOTH bag lines fully visible, Ore value shown | PASS | `ui5b-06-shop.png`: "Gold: 10g · Corn: 0 · Strange corn: 0 · Seeds: 1 · Strange seeds: 0" and "Wood: 0 · Berries: 0 · Stone: 0 · Ore: 0" — Ore: 0 visible; panel top y≈192, clear of the bar |
| Craft: all THREE bag lines fully visible | PASS | `ui5b-07-craft.png`: "Bag: 0 corn · 0 strange corn · Wood: 0 · Berries: 0" / "Stone: 0 · Ore: 0 · Meals: 0 · Fertiliser: 0 · Preserves: 0" / "Hoe: plain · Mill: none"; panel top y≈192, clear of the bar |
| Esc quit | PASS | `ui5b-exit.txt` contains `0`; no Godot process remains |
| Log: no new error patterns | PASS | `ui5b-godot.log` (30 lines): only the known Vulkan `VK_KHR_surface` / ALSA no-device / audio-driver noise, same class as round 1 (`ui5-godot.log`, 9 error lines) |

## Notes (not failures)

1. The intro feed message ("Forest lies west, mines north — and
   something stirs to the south.") renders right-aligned below the
   bar in the spawn shot and fades after ~5s; it is the feed, not
   part of the status bar.
2. NPC name tags ("Pip", "Bram") sit half-hidden behind the
   translucent status-bar panel when the NPC walks near the top of
   the screen — pre-existing cosmetic, not part of this fix.
3. No "E talk to Bram" hint was visible in the approach shots, but E
   opened the shop on the first press (log: `[shop] Bram's shop
   opened.`); the player was standing behind Bram's tall sprite.

# farm-expansion - owner playtest (2026-12-13)

## Verdict: confirmed working by the owner

The owner ran the `farm-expansion` build and reported it working
("Looks like it's working"). This entry records that confirmation only;
no screenshot set or per-check table was captured for this slice.

## Verified mechanically

- `dotnet build`: build succeeded, 0 warnings, 0 errors.
- Headless smoke (`--headless --quit-after 180`): exit 0, no errors
  beyond the normal startup line.

## Checks the slice was built against (re-run if behaviour is questioned)

| Area | What to check |
|---|---|
| World | 20x20 farm, forest trail west, village with three homes, mines/exotic unchanged |
| Tilling | E on "Bare ground" spends 5 energy and creates a plot; plant/harvest works |
| Build mode | N opens the palette; 1-5 pick; ghost follows the mouse; click places and spends materials |
| Refusals | path / reserved / off-farm / standing-on-cell refused with a reason; not enough materials is reported |
| Demolish | X + click frees the footprint and refunds half (floored) |
| Save v3 | save, quit, load: tilled plots at their cells, buildings restored, starter plots intact |
| Migration | a version-2 save loads, old seed counts unchanged, plots at starter cells |