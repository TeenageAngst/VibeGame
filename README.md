# VibeGame

A small local desktop farming sim built with **Godot 4 + C#**.
Stardew Valley meets Diablo: farm at home, fight at the edges, and watch
the farm start to reflect the strange stuff you bring back.

> Branch note: this is the wild-expansion branch, built as a sandbox fork
> in the Muse VM off `TeenageAngst/VibeGame` @ `d76d57e`. It holds the
> first wild expansion (farm loop, biomes, NPCs, crafting, automation)
> plus the second build-out (code split, tier-2 unlock, villager quests,
> feel pass). Slices were playtested under Xvfb in the VM — see
> `playtest/PLAYTEST.md`. See "Still needs a real playtest" below.

## Vision (big picture)
- Farm-as-home-base: build it up, head out while it keeps ticking, come back to maintain/unlock.
- Tiered world areas (forest/plains -> mines/mountains -> exotic) gated by resources and upgrades.
- Real-time combat that starts rough (farm tools) and improves.
- Tame/study monsters that can live on the farm and produce resources or do jobs.
- Busywork/social are optional; chores should become automatable over time.

## First playable slice (what is in this fork)
- **Multi-plot farming:** six plots in a 3x2 block (grid rows 1-2, columns
  0-2). Each plot has its own Empty / Growing / Ready state. Walk up to a
  plot and press E to plant or harvest the nearest one.
- **Economy:** gold is in the HUD. Sell corn with Q, buy a corn seed with B.
- **First Diablo touch:** a wild critter wanders the dark thicket at the
  north-east corner of the farm (dark tile + tall fence). Walk up close and
  press Space to swing the farm tool. It has 3 HP, gets knocked back a
  little per hit, and on defeat it drops a strange seed and respawns after
  20 seconds.
- **Strange seeds:** planting a strange seed (E plants one first if you
  carry one) grows a dark purple exotic corn (Kenney `cornDouble` sprite,
  tinted via `modulate` — no invented sprite files). Harvesting exotic corn
  raises Influence.
- **Influence:** 0-100, shown in the HUD. Harvesting exotic corn gives
  +10. As it rises the farm itself changes — title, ground/plot/home tint,
  and a message at each threshold:
  - 0-24 **Sunny Acres** — cheery, untinted.
  - 25-49 **Something stirs** — faint purple tint, "The corn hums faintly at dusk."
  - 50-74 **The farm is changing** — stronger purple, "Shadows linger a little longer here now."
  - 75-100 **Gloom Hollow** — deep purple, "The farm hums with strange light. The village will notice."
- **Energy:** farm actions cost energy; eating restores energy (unchanged).
- **Villagers:** three NPCs live on the dirt east of the plots — Mabel
  (elder farmer), Bram (shopkeeper), Pip (gardener). They wander slowly
  around their home patch and have floating name tags. Walk up and press
  E to talk; each has a few lines, and Mabel's opener and one of Pip's
  lines change once Influence reaches 25 (the farm changing is village
  news). Talking to Bram opens his shop instead of a dialogue.
- **Bram's shop:** 1 buys a corn seed (5g), 2 buys a strange seed
  (30g), 3 buys corn to eat (10g). S sells: corn 8g, strange corn 25g,
  then wood 3g, berries 2g, stone 3g, ore 6g. While the shop is open,
  Esc closes it (it does not quit the game) and Q/B/R/E/Space and
  movement do nothing until it is closed.
- **Crafting:** press C to open the workbench panel. Three recipes,
  all from things you already gather: 1 — hearty meal (1 corn +
  2 berries), eat it with F for +60 energy; 2 — strange fertiliser
  (1 strange corn + 1 ore), use it with G near a growing plot and the
  crop is ready at once; 3 — sturdy hoe (2 ore + 3 wood, one-time),
  every harvest yields +1 from then on. Refusals cost nothing.
  Bram does not sell tools — crafting is your own workbench.
- **Automation:** press T near a living wild critter while carrying a
  strange corn to tame it (consumes 1, one helper at a time). The
  tamed critter (gold-tinted) walks to the nearest ready plot and
  harvests it, at most once per 10s, and cannot be hit by Space
  swings. Its status shows in the HUD Helper line.

## Controls
- Arrows / WASD — move. (Blocked while Bram's shop or the crafting
  panel is open.)
- C — open the crafting panel. 1/2/3 craft (hearty meal / strange
  fertiliser / sturdy hoe); Esc closes it. Movement is blocked while
  it is open, same as the shop.
- F — eat a hearty meal: +60 energy. (Only works if you have one.)
- G — use one strange fertiliser on the nearest growing plot within
  140px: it becomes Ready at once.
- T — tame the nearest living wild critter within 140px, if you carry
  a strange corn (consumes 1). One helper at a time.
- E (near a villager) — talk to the nearest villager. Talk range is
  150px and beats plots/gather nodes: if a villager and a plot are both
  in range, E talks to the villager. E again advances the dialogue;
  after the last line E closes it. Esc closes a dialogue; walking away
  from the villager closes it too.
- E (near a plot) — plant the nearest empty plot / harvest the nearest ready plot.
  Plants a strange seed first if you have one, otherwise a normal seed.
- Q — sell one corn for 8g (normal corn first; strange corn sells for 25g
  once the ordinary stock is gone).
- B — buy one corn seed for 5g.
- R — eat one corn: +25 energy, +1 seed. (Works anywhere now; it used to
  require standing near a plot.)
- Space — swing the farm tool. Hits the nearest living wild critter
  within 120px, 0.4s cooldown. Tamed critters cannot be hit.
- Esc — close the shop if it is open, else close the crafting panel if
  it is open, else close a dialogue if one is open, else quit the game.

## Tuning (first slice, tune after playtesting)
- Start: 100 energy, 1 seed, 10 gold (enough for 2 seeds).
- Plant / harvest: 5 energy each. Corn grows in 5s.
- Eat: +25 energy, +1 seed.
- Sell corn 8g, sell strange corn 25g, buy seed 5g.
- Critter: 3 HP, wanders at ~40 px/s around the thicket, respawns 20s after defeat.
- Exotic harvest: +10 Influence.
- Crafting: hearty meal 1 corn + 2 berries (F eat: +60 energy);
  strange fertiliser 1 strange corn + 1 ore (G: nearest growing plot
  within 140px becomes Ready at once); sturdy hoe 2 ore + 3 wood,
  one-time, +1 yield on every harvest.
- Automation: taming costs 1 strange corn per critter, one helper at a
  time; helper harvests the nearest ready plot at most once per 10s,
  walks at 120 px/s, cannot be hit by Space swings.

## Dev notes
- Engine: Godot 4.7 (.NET/C#)
- Run: open the project in Godot 4 Mono, then Play.
- Build: `dotnet build` (after Godot has generated .NET project files/assemblies).
- Everything is in the single `Main` scene (`scenes/Main.tscn`,
  `scripts/Main.cs`). Extra plots, the thicket fence, and the critter are
  built at runtime in `Main.cs` (`BuildPlots`, `BuildThicket`,
  `BuildCritter`) so the scene file stays small.
- Sprites: only files that actually exist in the Kenney isometric miniature
  farm pack (`art/_packs/kenney-isometric-miniature-farm/Isometric/`).
  The critter has no sprite in that pack, so it is a dark `Polygon2D`
  with pale eyes, in the same style as the yellow-polygon player.

## Still needs a real playtest (on a machine with Godot)
- Open in Godot 4.7 Mono and Play: does it compile, do the six plots
  appear, does the critter wander, does Space hit it, does the strange
  seed -> exotic corn -> Influence chain work end to end?
- Check the HUD status line is not too long / clipped at 1280x720
  (the Panel is 520px wide in the scene).
- Check Space reaches `_UnhandledInput` (it can be swallowed if a UI
  control ever takes focus) and that E still only fires near a plot.
- Check the Influence tint reads well and the exotic corn is visibly
  different from normal corn at 0.75 camera zoom.

Status: early skeleton with a first wild slice — expect rough edges.
