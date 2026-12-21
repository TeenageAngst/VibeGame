# Style Bibles — Four Family Art Direction

Gospel prompt blocks for the family-based art plan
(`~/.opencode/plan/2026-12-16-family-art-plan.md`). Every generation
workflow for a family asset pulls its style sentence, palette, and negatives
from the matching section here. Anchors are the barn style tests plus the
canonical barn — all four sit on the same 2:1 isometric camera, green-screen
background, so families stay comparable and keyable.

**Family set (locked 2026-12-16):** Cute · High Fantasy · Sci-Fi · Diablo.
Pixel test dropped. Diablo is the canon the others mutate from.

## Universal rules (all families)

- Camera: 2:1 isometric, three-quarter view matching the barn anchors
  (front-left face + right gable visible). No top-down, no straight-on.
  Pin the phrasing in every building prompt: "front-left face and the right
  gable end" — left unsaid, rolls mirror (A2 lesson).
- Background: flat pure green `#00FF00` for anything keyed (buildings,
  characters, props). Full-bleed texture (no background) for ground tiles —
  they get script-masked to the 256x139 diamond instead of keyed.
- **The backdrop is lit neutrally and independently of the subject's mood
  lighting**: captions must say "flat neutral studio-lit pure green #00FF00
  backdrop, background brightness not affected by scene lighting". Moody
  scene lighting otherwise drags the key color down (C2 lesson); if a roll
  still comes back tinted, key it with `cleanup.py:key_out_tolerant()`
  (border-connected flood), not the pure-green ramp.
- Name every glow explicitly with its hue ("glowing orange eyes"), never
  "hollow glowing" or "glowing" alone.
- Every prompt template carries the isolation block verbatim: "isolated
  game asset, standing alone centered on a completely flat pure green
  chroma-key background #00FF00 filling the entire frame, no ground, no
  shadow cast on the background, no vignette, no speckles, single object
  only" — plus a pre-negative for the subject's implied extras (no
  chickens / no smoke / no water / no fire beyond the named glow).
- Painterly/matte emphasis goes EARLY in the caption for metal and glossy
  subjects; trailing negatives alone lose the fight (A1 silo lesson).
- No text, no watermarks, no UI, no people/animals unless the asset is one.
- Never cute/chibi/mobile stylization **except in the Cute family** — that
  rule is a Diablo-family rule.
- Iterate at 4MP, hero roll at 8MP, never resize outputs (toolkit hard rule).
- One asset = one style family. Mixing family cues in a single prompt is a
  defect, not a variant.

---

## 1. Diablo (canon)

**Mood:** the land is curdling. A working farm seen through Diablo-III eyes —
real, weathered, faintly wrong.

**Anchor:** `art/buildings/barn/views/barn-view1.png` (canon),
`art/compare-barn-styles.html` (original reference direction).

**Base style sentence:**
> gritty painterly dark-fantasy game asset, isometric 2:1 three-quarter view,
> weathered aged materials, desaturated earth tones, heavy overcast moody
> lighting, Diablo-style realism, hand-painted texture detail

**Palette:** desaturated grays and browns; faded oxblood/dark-red accents;
black iron; moss green only as decay.
**Materials:** cracked gray weathered wood, splintered shingles, rusted and
black wrought iron straps with rivets, rough-hewn gray stone, moss and lichen
in the crevices.
**Lighting:** flat overcast, muted shadows, no warm glow; the world looks
cold and old.
**Negatives:** cute, chibi, toy-like, saturated colors, clean new materials,
cartoon outlines, warm sunny lighting, glow effects.

---

## 2. Cute

**Mood:** the wholesome farm sim baseline — before anything goes wrong.

**Anchor:** `art/buildings/barn/_scratch/barn-style-cute.png`.

**Base style sentence:**
> cozy stylized farm game asset, isometric 2:1 three-quarter view, soft
> rounded toy-like shapes, plump hand-painted cartoon outlines, warm
> saturated colors, bright cheerful ambient lighting, Stardew-Valley warmth

**Palette:** warm honey/orange woods, cherry-red roofs and accents
(**red roof is mandatory on barn-type assets** — owner note 2026-12-16),
sage and cream patches, soft greens.
**Materials:** smooth rounded planks, chunky clay-like shingles, rounded
stone with moss dots, soft straw.
**Lighting:** bright, warm, soft-shadowed, friendly midday glow.
**Negatives:** gritty, weathered, dark, desaturated, horror, sharp realistic
texture, moody lighting.

---

## 3. High Fantasy

**Mood:** the land is waking up to magic — enchanted but still pastoral.

**Anchor:** `art/buildings/barn/_scratch/barn-style-fantasy.png`.

**Base style sentence:**
> enchanted high-fantasy game asset, isometric 2:1 three-quarter view,
> ornate carved aged timber, painterly realism with magical accents,
> warm lantern light against cool dusk tones, elven-craftsmanship detail

**Palette:** aged brown timber, verdigris teal/sea-green shingles and
patina, warm amber lantern glow, soft blue magical rune glow, moss and
wildflower accents.
**Materials:** hand-carved scrolled woodwork, scalloped wooden shingles with
verdigris wash, wrought-iron lanterns, glowing runes worked into doors.
(Note: "elven-craftsmanship" wording is for BUILDINGS only — on human
characters it renders pointed elf ears, B2 lesson.)
**Lighting:** dusk ambience with warm point-light sources (lanterns, runes);
magic reads as gentle, not menacing.
**Negatives:** sci-fi, metal panels, neon, industrial, gritty decay, horror.

---

## 4. Sci-Fi

**Mood:** the farm went industrial-autonomous — the land tamed by machines.

**Anchor:** `art/buildings/barn/_scratch/barn-style-futuristic.png`.

**Base style sentence:**
> sleek sci-fi farm technology asset, isometric 2:1 three-quarter view,
> brushed metal paneling with visible rivets and seams, hard-surface
> industrial design, cool teal steel with warm functional glow accents,
> photoreal-leaning game render

**Palette:** gunmetal and brushed steel, teal-patinated trim, dark solar
glass, amber and green emissive strips, weathered gray concrete/stone base.
**Materials:** paneled metal with bolt lines, solar panels, antennae and
sensor masts, holographic display panels, sealed geometric doors.
**Lighting:** neutral industrial daylight plus emissive accents (amber
status lights, green readouts); glow is functional, never magical.
**Negatives:** wood, thatch, stone ornaments, magic, runes, lanterns,
organic decay, painterly softness.

---

## Villager sets (owner direction 2026-12-16)

Villagers are Overwatch-based characters and do NOT follow the four world
families:

- **Cute set** (`comfy-<char>-<seed>.png`): cozy farm reinterpretation,
  Cute family look. Owner-approved, frozen.
  Mature-character pin block (validated first-try on Widowmaker r2):
  "soft rounded cheerful cartoon face, big friendly eyes, gentle warm
  smile" + negatives "not scary, not seductive, thin linework" + swap any
  evening-gown/formal cue for farm wear in the character's palette.
- **Fantasy/medieval set** (`comfy-<char>-fantasy-<seed>.png`): Overwatch
  hero-render look — stylized 3D, smooth semi-realistic surfaces, heroic
  proportions, hero-shot lighting — wearing medieval-fantasy peasant
  hairstyles and attire. NOT storybook/painterly, NOT cutesy (owner
  correction: "it's not cutesy for them"). Identity pins (skin/eye/hair
  color) read from the ref first, every time.
- **Active recast (owner decision 2026-12-21):** Tracer, Mercy, D.Va,
  Widowmaker and Sombra are the in-game villagers, using the
  **fantasy/medieval** set as their identity anchors. Their sprite sets are
  fitted by `art/_scripts/fit_villager.py` (256×512 idle, 4-frame walk strip,
  feet at y=480). The Cute set stays a frozen alternate.

## Cross-family consistency checks (per batch review)

1. Silhouette: same asset in 4 families must share footprint and anchor
   (buildings, fences) — compare against the canon.
2. Family read: at 25% zoom, each asset must still read as its family.
3. Ground-contact: consistent base placement for iso grid wiring.
4. Diablo-family restyles specifically: check edit-restyle didn't soften the
   grit (plan Review Focus) — compare texture sharpness against the anchor.
