# Y2K Menu 1:1 Parity Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (native) or superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.
>
> **Testing methodology:** DDT (per owner's AGENTS.md). No tests are written during construction. Every task ends with the owner playtesting or the dual-agent screenshot comparison. Lock-in tests are written only AFTER behavior is confirmed.

**Goal:** Make the Godot Y2K menu (`scenes/menu/MenuDemo.tscn`) a 1:1 adaptation of the owner's HTML reference, and make the game/menu run fullscreen at proper resolution.

**Architecture:** Keep the existing structure — `MenuDemo.cs` (screen flow + HUD), `MenuWorld.cs` (environment/palettes/decor), `MenuTiles3D.cs` (bar grid), `MenuBaker.cs` (baked face textures), new `MenuAudio.cs` (synthesized audio). All reference values come verbatim from the spec; where spec and current code disagree, the spec wins.

**Tech Stack:** Godot 4.7.2 (C#/.NET), `C:\Users\wooho\Downloads\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe`

**Spec:** `docs/superpowers/specs/2026-12-17-y2k-menu-reference.md` (all §N references below point at it)

## Global Constraints

- Every numeric/color/timing value must come from the spec — never eyeballed or "close enough".
- Do NOT touch `scripts/Main.*.cs` game logic except the one-line fullscreen hook (Task 1).
- Do NOT commit; owner commits after playtest confirmation. (Workspace has unrelated dirty files.)
- Build check after every task: `dotnet build D:\VibeGame\VibeGame.csproj` → 0 errors.
- The `›` `●` `○` `▶` `▲` `▼` `△` `♪` glyphs must render — Godot's default font may lack some; if a glyph is missing, bake it as a drawn shape instead and note it.
- Audio is synthesized to `AudioStreamWAV` at load on a background thread (no runtime WebAudio equivalent needed).

## Review Focus

Most-likely-to-bite failure modes the comparison must cover (each pinned to a task):
1. Textures/text look blurry or mispositioned at 1920×1080+ windows (Task 1, 4).
2. Selection/hover states desynced between mouse and keyboard paths (Task 5, 9).
3. Screen transitions that flash but never finish (`_busy` stuck) (Task 9).
4. Audio clicks/pops from WAV edge discontinuities or clipping at volume 100 (Task 10).
5. Orbs/BAR labels unreadable against bright palettes (Task 6, 7).

---

### Task 1: Resolution & fullscreen foundation

**Files:**
- Modify: `project.godot` (`[display]` section)
- Modify: `scripts/MenuDemo.cs` (HUD layout in `BuildHud`, `_crt`/`_flash` sizes)
- Modify: `scripts/Main.cs` (`_Ready` only — add one line)

**Interfaces:**
- Produces: `MenuHud.Layout(Vector2 viewportSize)` helper pattern used by later HUD tasks; all HUD coordinates become viewport-relative.

- [ ] **Step 1:** In `project.godot`, set `window/size/viewport_width=1920`, `viewport_height=1080`, keep `window/stretch/mode="canvas_items"`, add `window/stretch/aspect="expand"`.
- [ ] **Step 2:** Fullscreen on boot: in `MenuDemo._Ready` (start) and `Main._Ready` (start), call `DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen)` (borderless). Owner can still Alt-Tab.
- [ ] **Step 3:** De-hardcode `MenuDemo.BuildHud`: replace all fixed 1280×720 positions/sizes with values computed from `GetViewport().GetVisibleRect().Size()` (store as fields; recompute on `SIZE_CHANGED`). CRT/flash rects: anchor FullRect instead of fixed `Size(1280,720)`.
- [ ] **Step 4:** `dotnet build` → 0 errors. Run the game: it opens borderless fullscreen at native resolution, HUD corners land in corners.
- [ ] **Step 5:** Owner eyeballs menu + game at full res. Confirm, then move on.

### Task 2: Camera & 3D layout parity

**Files:**
- Modify: `scripts/MenuWorld.cs` (camera setup, sway), `scripts/MenuDemo.cs` (title/banner placement → layout formulas)

**Interfaces:**
- Consumes: viewport-relative HUD from Task 1.
- Produces: `MenuWorld.LayoutLandscape()` computing `barX`, hero `x/y`, orb positions per §1; `MenuTiles3D` reads `barX`/`topY`/spacing from it.

- [ ] **Step 1:** Camera: fov 55, position `(0, 0.4, 9.4)`, `lookAt(0, 0.1, 0)` every frame (§1, §6).
- [ ] **Step 2:** Layout formulas verbatim from §1: `barX = -min(2.55, visW/2 − BAR_W/2 − 0.55)`; hero `x = min(3.35, visW/2 − 2.2)`, `y = 0.15`, `z = −0.6`; orbs `±min(visW/2−0.85, 6.4)`, `y = −2.92`; bar spacing `0.84` if >4 items else `0.92`; `topY = 1.05`. `visW` from camera frustum width at `z=0`.
- [ ] **Step 3:** Camera sway per §6: `swayAmt` ∈ {0, 0.42, 1} from the CAMERA SWAY setting; `x = mouseNX*0.55*sway + sin(t*0.4)*0.16*sway`, `y = 0.4 − mouseNY*0.34*sway + sin(t*0.55)*0.10*sway`.
- [ ] **Step 4:** Move title block, banner, footer pad out of world-center positions into their §1/§8 DOM-equivalent screen regions (title top-left, footer bottom-center) — implemented as camera-locked HUD planes or CanvasLayer controls, not free-floating world meshes.
- [ ] **Step 5:** Build + owner playtest: bars sit left-of-center, decor right, nothing overlaps HUD.

### Task 3: Palette, sky, environment parity

**Files:**
- Modify: `scripts/MenuWorld.cs`, `shaders/menu_iridescent.gdshader` (or sky shader used), `shaders/menu_floor.gdshader`

**Interfaces:**
- Produces: `MenuPalette` fields `SkyTop, SkyHorizon, Accent, FloorTint, Fog, Tagline` populated with the exact §2 hexes for all six screens.

- [ ] **Step 1:** Replace palette values with §2 table verbatim (all six screens; note reference has no separate "boot" palette — Boot reuses main's).
- [ ] **Step 2:** Sky shader: `c = mix(horizon, top, pow(h,0.75))`, `h = clamp(normalize(vP).y*1.6 + 0.28, 0, 1)`, horizon glow `+0.35*smoothstep(0.035,0,|y+0.06|)`; lerp top/horizon toward target at 0.045/frame (§2, §6).
- [ ] **Step 3:** Fog `near 14, far 34` with per-screen fog color; floor tint per screen; tone mapping ACES exposure 1.12 (set `WorldEnvironment`/`Environment.Tonemapper` + `ApcExposure`… use Godot's `Environment.TonemapMode.Filmic`? No — use `TonemapMode` ACES equivalent: Godot 4 has `ENVIRONMENT_TONEMAP_FILMIC`; set `TonemapMode = Filmic` and exposure 1.12, and note the approximation in a code comment).
- [ ] **Step 4:** Lights per §2: key directional white 2.6 @(5,8,7); accent point (accent color, dist 26, decay 1.6) @(3.4,2.2,3.5) pulsing `52 + sin(t*2.4)*14`; fill point `0x88bbff` 22/24/1.8 @(−6,−1,5); ambient `0x8899bb` 0.55. (Scale Godot light units to match visually during playtest.)
- [ ] **Step 5:** Env map: paint the §2 512×256 gradient+sun+streaks procedurally into an `ImageTexture`, apply as `environment.Background`/`EnvEnergy` reflection source for chrome materials.
- [ ] **Step 6:** Floor/mountains/stars per §5 (checkerboard `#e8f4ff`/`#10233f` 16×16 repeat, plane 60×44 @ y−3.35 z−6; 9 cones `0x0d2148` heights 2.6–5.8; 420 dust points `0xcfeaff` size 0.16 opacity 0.85) — keep existing implementations if already matching, fix values if not.
- [ ] **Step 7:** Build + owner playtest: cycle all screens, palettes/sky/fog/floor retint correctly, sky crossfade visible.

### Task 4: Bar face texture parity (`MenuBaker`)

**Files:**
- Modify: `scripts/MenuBaker.cs`

**Interfaces:**
- Produces: `BakeBarFace(label, sub, value, accentColor, hasValue) -> ImageTexture` (1024×140), `BakeOrbLabel(text, color) -> ImageTexture`, existing `BakeAsync` retained for title styles but restyled per §3.

- [ ] **Step 1:** Bar face: 1024×140 SubViewport bake with §4 composition — chrome gradient stops `#ffffff → #c3d9e8(30%) → #6d8aa3(49%) → #eef9ff(53%) → #93b4ca(78%) → #e6f5ff`; accent wash 16% alpha over all; 18px accent stripe left + 3px white highlight; rivets r16 radial white→`#8fb2c9`→`#3d5a73` at x=52, x=972; 30×30 diamond (45° rotated, accent fill, `rgba(4,32,56,.75)` 4px stroke) at (112,70).
- [ ] **Step 2:** Text per §3 canvas spec: label italic-black 56px emboss (white `rgba(255,255,255,.9)` at y+4 under `#06263f`); sub 700 25px Verdana `rgba(6,38,63,.78)`; value italic-black 40px right-aligned emboss `#8a0050`; no-value → `›` chevron 58px in accent color right side. Use `ThemeFont` italic via `FontVariation` (style Bold + synthetic oblique via `Font.CreateFromData`? Simplest: `FontVariation` with `Style = FontVariation.Variation.BOLD` and shear via label `Skew` — Godot Label has no skew; bake italic by drawing text with `Font.GetGlyphPosition`? Pragmatic: use bold font + per-glyph shear when drawing custom, else accept upright bold and flag in review).
- [ ] **Step 3:** Orb labels: 62px italic-black white with glow in orb color (draw glow via shadow-blur approximation: draw text 3× at offsets with low alpha in orb color, then white on top).
- [ ] **Step 4:** Title/chrome-text gradient stops per §3 `.chromeText` (`#ffffff 0%, #d9f3ff 28%, #5f87a3 49%, #eaf9ff 53%, #7fb6d9 72%, #ffffff 100%`) replacing current `TitleStops` approximations; keep drop-shadow equivalents (offset dark copy + cyan glow copies).
- [ ] **Step 5:** Build + owner playtest: bar faces legible, chrome ramp reads as brushed metal, diamonds/rivets present.

### Task 5: 3D bar geometry & motion parity

**Files:**
- Modify: `scripts/MenuTiles3D.cs` (Tile3D class), `scripts/MenuDemo.cs` (hover/click routing)

**Interfaces:**
- Consumes: `MenuBaker.BakeBarFace` (Task 4), layout values (Task 2).
- Produces: `Tile3D.Build(...)` signature gains `string value, bool hasValue, Color accent`; `MenuTiles3D.SetSelected(int)`, `MoveVertical(int)`, `MoveHorizontal(int)` unchanged.

- [ ] **Step 1:** Body: rounded box 4.7×0.64×0.34 (use `PrismMesh`? No — approximate radius 0.09 via beveled `BoxMesh` substitute: use `CapsuleMesh`? Correct Godot 4 primitive: no rounded-box builtin; use a slightly-scaled `BoxMesh` + note, or generate a rounded box mesh in code (few dozen lines, segments 3, radius 0.09)). Material `0x5d7d99`, roughness 0.22, metalness 1.0.
- [ ] **Step 2:** Face plane 4.58×0.54 at `z=+0.185` with baked texture (roughness .24, metalness .55 → `StandardMaterial3D` equivalents). End-cap chrome spheres r0.21 at both ends.
- [ ] **Step 3:** Selection glow plate 5.45×1.26 at `z=−0.28`, accent-tinted radial glow, opacity `selAmt*(0.62+sin(t*5)*0.14)`. Under-light strip 4.2×0.055×0.055 at `y=−BAR_H/2−0.045, z=0.1`, emissive intensity 0.7→2.8 on select.
- [ ] **Step 4:** Motion per §4: `selAmt` lerp `dt*11`; selected offset `x+0.38, z+0.55, scale 1.055, rotY −0.07`; idle bob `sin(t*1.7+i*0.85)*0.045`, sway `sin(t*0.9+i)*0.035` (y-rot), `sin(t*1.2+i*1.3)*0.02` (x-rot); entry `easeOutBack(c=1.70158)` 0.55s stagger `i*0.09s` from `(x−7, y−0.6, rotY−0.9)`.
- [ ] **Step 5:** Hover sets selection + tick (audio hooked in Task 10; no-op until then). Cursor `pointer` over interactives (`Input.SetCustomMouseCursor`).
- [ ] **Step 6:** Build + owner playtest: select/hover feel matches HTML slide-forward motion; entry cascade visible on screen change.

### Task 6: Hero decor & floaters parity

**Files:**
- Modify: `scripts/MenuWorld.cs` (decor section), possibly new `scripts/MenuDecor.cs` if MenuWorld gets unwieldy

**Interfaces:**
- Produces: `MenuWorld.SetSignature(string)` rebuilds decor group per §5 per-screen lists; shared materials `chromeMat/darkChromeMat/accentMat/gelMat/wireMat` with §5 params, retinted on palette change.

- [ ] **Step 1:** Shared materials with exact §5 params (chrome `0xf2f8ff` r.08 m1.0; dark chrome `0x5d7d99` r.22 m1.0; accent r.18 m.35 emissive .55; gel opacity .62 r.12 emissive .28; wire opacity .5).
- [ ] **Step 2:** Per-screen decor sets verbatim from §5 (main/newgame/load/settings/credits/about), each mesh `spin` rad/s + float `sin(t*1.25+phase)*0.13`. Godot primitives: `TorusMesh` (torus knot → approximate with `TorusKnotMesh.cs` which already exists in scripts/), `PrismMesh` cones/spheres, `IcosahedronMesh`? — Godot has `SphereMesh`, `PrismMesh`(3 = cone/cylinder), `TorusMesh`; for icosahedron/octahedron/capsule use `PrismMesh` variants or generated meshes; note approximations.
- [ ] **Step 3:** 7 ambient floaters (§5): cycle sphere/octahedron/torus/cone, x −6.4…+6.4 step 2.05, y≈2.7+, z −3.4…−5.4, spin 0.9.
- [ ] **Step 4:** Build + owner playtest: each screen's hero reads as the reference shape set; spins/floats present.

### Task 7: Corner orb parity

**Files:**
- Modify: `scripts/MenuDemo.cs` (Orb class)

**Interfaces:**
- Consumes: orb positions from Task 2 layout; `MenuBaker.BakeOrbLabel` (Task 4).
- Produces: BACK orb hidden on main screen; `Orb.ClickAction` unchanged; MUSIC orb cycles music style (wired in Task 10).

- [ ] **Step 1:** Reposition to bottom corners `±min(visW/2−0.85, 6.4), y=−2.92` (§1). BACK hidden when screen == main (§6).
- [ ] **Step 2:** Orb anatomy per §5: sphere r0.42 (color, opacity .92, emissive .45) + chrome icosahedron core r0.2 (spin 2.2/1.3) + chrome torus ring (0.62, 0.045, rotX 1.25, z-spin 1.6) + 1.9×1.9 halo plane (base opacity .55) + label sprite 1.55×0.39 offset inward `x ±1.18`. Colors: BACK `#ff2e88`, MUSIC `#00c8ff`.
- [ ] **Step 3:** Motion: idle bob `sin(t*2.1+i*2.4)*0.09`; hover: `z+0.4`, scale `+0.22`, halo `+0.45`, emissive `.4→1.3`.
- [ ] **Step 4:** Build + owner playtest: orbs in bottom corners, BACK gone on main, hover states obvious.

### Task 8: DOM-style HUD parity (title, heads, panel, toast, boot, loading, footer)

**Files:**
- Modify: `scripts/MenuDemo.cs` (`BuildHud`, `UpdatePanel`, `PressStart`, toast, loading)

**Interfaces:**
- Consumes: viewport-relative layout (Task 1); palette taglines (Task 3).
- Produces: `Toast(string)` = bottom-center chrome pill auto-hide 2400ms; `ShowScreenHead(name, tagline)` top-left with slide-in; boot overlay with pulsing PRESS START; footer pad with `▲ PREV ▼ NEXT ○ SELECT △ BACK ♪ <style>` glyphs.

- [ ] **Step 1:** Title block (§1): "VIBEGAME" chrome title at `left:4.5vw, top:7.5vh` (as vw/vh of viewport), sub "Y2K Menu System · Demo Disc" ls .52em `#aee9ff` uppercase; hidden (fade+translateX −30px, .35s) on non-main screens.
- [ ] **Step 2:** Screen head (§1): name + tagline from §2 palette table at `left:4.5vw, top:8vh`, slide-in .35s, chrome-text styling (§3 sizes).
- [ ] **Step 3:** HUD bar (§1): left `● MEMORY CARD · 8 MB` dot `#3dff8f`; right `"<SCREEN> · 60Hz"`; 11px-equivalent, ls .18em, `#cfefff` with glow shadow.
- [ ] **Step 4:** Panel (§1): right side `right:4vw, top:24vh, width:min(430px,42vw)`; credits role/name styling (§3), 16s infinite scroll loop; about = static paragraphs; enter animation translateY(18px)+rotateX(6deg)→none .4s.
- [ ] **Step 5:** Toast (§5): bottom-center pill, chrome gradient `#f4fbff → #9fc6dc(48%) → #e8f7ff(52%) → #6f93ad`, text `#06263f`, show/hide .25s from `translate(-50%,16px)`, auto-hide 2400ms.
- [ ] **Step 6:** Boot (§5): full overlay gradient, PRESS START chrome button bottom (`padding-bottom:15vh`), pulse brightness 1→1.18 / 1.15s infinite, note lines; fade-out .55s on start. Loading overlay (§5): `rgba(0,2,16,.72)`, striped fill `#19e3ff 0 18px / #0a7fd6 18px 24px`, fake progress every 70ms `+4+rand*11`%, hold 260ms at 100%.
- [ ] **Step 7:** Footer pad (§6): five chrome-ish buttons with glyphs, glyph color `#c4006b`; ♪ button label shows current music style.
- [ ] **Step 8:** Flash + vignette + CRT per §5 (flash radial white→cyan snap .55 then .45s fade; vignette radial ellipse 52%→rgba(0,0,10,.55); scanlines `rgba(0,0,10,.22)` 1px/3px opacity .85).
- [ ] **Step 9:** Build + owner playtest: every HUD element in the right place; boot→main transition reads like the HTML.

### Task 9: Screen content & flow parity

**Files:**
- Modify: `scripts/MenuDemo.cs` (`BarsFor`, `EnterScreen`, input handling), `scripts/MenuTiles3D.cs` (radio values if needed)

**Interfaces:**
- Consumes: `MenuAudio` stub methods from Task 10 ordering (Task 10 may land before or after; use `GD.Print` placeholders if audio absent).
- Produces: exact §6 item tables; `GoBack()` semantics ("ALREADY HOME" error on main).

- [ ] **Step 1:** Item tables verbatim from §6: main (5 items + subs), newgame (EASY "cozy mode" / NORMAL / HARD / INSANE "you will die farming" as radio `●`/`○` + START GAME `▶` sub `difficulty · <current>` → fake load "GENERATING WORLD…" → toast "DEMO ENDS HERE · INSERT DISC 2"), load (SLOT 01 "day 42 · corn fields · 12:04", SLOT 02 "— empty —" → error+toast, SLOT 03 "day 07 · barn saved · 03:37"), settings (five cycling rows per §6 with live label regen), credits/about (no bars, panel only).
- [ ] **Step 2:** Radio behavior: selecting difficulty plays forward sfx + toast `DIFFICULTY · <d>` + regenerates that bar's face (● selected / ○ unselected).
- [ ] **Step 3:** Back semantics (§6): main → error sfx + toast "ALREADY HOME"; else back sfx + silent go('main'). Keyboard: Arrows/W/S wrap selection with tick, Enter/Space activate (or goBack when no bars), Escape/Backspace back, M cycle music. Any key/click on boot starts + welcome toast "WELCOME TO VIBEGAME".
- [ ] **Step 4:** Settings rows: MUSIC STYLE cycle DnB→GABBA→OFF; MUSIC VOLUME +20 mod 120; SFX VOLUME +15 mod 105; CRT FILTER ON/OFF; CAMERA SWAY LOW→HIGH→OFF. Each change regenerates only that bar's texture.
- [ ] **Step 5:** Build + owner playtest: click through every screen/row; behavior matches §6 exactly.

### Task 10: Audio engine parity (`MenuAudio.cs`)

**Files:**
- Create: `scripts/MenuAudio.cs`
- Modify: `scripts/MenuDemo.cs` (wire sfx triggers, music style/volume from settings + M key + ♪ button)

**Interfaces:**
- Produces: `MenuAudio` (Node) with: `Task PrebakeAsync()`; `void PlayTick()`, `PlayForward()`, `PlayBack()`, `PlayError()`, `PlayStart()`; `void SetMusicStyle(MusicStyle)` (`Dnb|Gabba|Off`), `SetMusicVolume(int 0-100)`, `SetSfxVolume(int 0-105)`; music loops seamlessly via `AudioStreamPlayer`.

- [ ] **Step 1:** Synthesis core: C# DSP helpers rendering float PCM → `AudioStreamWAV` (44.1k, 16-bit): `Square(freq,dur)`, `Sine`, `Saw`, noise, `Tanh` waveshaper, one-pole lowpass/bandpass (biquad acceptable), ADSR envelope. All renders on background thread (`Task.Run`) at startup; SFX prebaked once, music prebaked per style.
- [ ] **Step 2:** SFX per §7: tick (35ms square 1560Hz + noise click, peak .05/.06); forward (bandpass sweep 420→2600→1500 + organ A-add9 440/554.37/659.25/987.77/1318.5 harmonics 1–6 + brass saws 220/277/329 LP 700→3400 + timpani sine 130→62 + shimmer); back (bandpass 2100→320, glissandi 659→392 / 554→330 / 440→262, falling sine 196→82, breathy noise); error (square beats 164.8/155.6Hz at t and t+0.13); start (forward + triangle arp 880/1108.7/1318.5/1760 @90ms).
- [ ] **Step 3:** Music per §7: 64-step loop, chords Am–F–C–G (roots 55/43.65/65.41/49 Hz). DnB 174 BPM: kick steps 0,10; snare 4,12; hats evens w/ accents; reese bass stabs; pad; square arp through delay (`delayTime=60/174*0.75s`, fb .34, LP 3200, wet .5). Gabba 185 BPM: four-on-floor tanh-distorted kicks; hoover stabs steps 6/11/14. Render full loops (DnB ≈ 5.52s, Gabba ≈ 5.19s) and loop via `AudioStreamWAV.LoopMode = Forward` with loop offsets at sample boundaries to avoid clicks.
- [ ] **Step 4:** Mix: master gain .9 → soft compressor approximation (or DynamicsCompressor-like limiter in DSP) → out; `musicGain = vol/100*.62`, `sfxGain = vol/100`. Volumes driven by Task 9 settings rows.
- [ ] **Step 5:** Build + owner listens: boot→start sfx; navigation sfx; both music styles; volume steps; no clicks/pops at loop points or volume 100.

### Task 11: Dual-agent 1:1 verification

**Files:**
- Create: `scripts/MenuShotDriver.cs` (debug-only; excluded from game scenes)
- Create: `playtest/menu-shots/godot/`, `playtest/menu-shots/html/` (PNG output dirs)

**Interfaces:**
- Produces: paired screenshots for every state: `boot`, `main`, `newgame`, `newgame-selected`, `load`, `settings`, `credits`, `about`, `toast`, `orb-hover`, `loading`, plus panel scroll mid-states.

- [ ] **Step 1:** Godot side: `MenuShotDriver` (autoload or `--script` runnable) boots MenuDemo, replays a fixed input script (`Input.ParseInputEvent` with synthetic mouse/key events at scripted timestamps, advancing `Engine.Time` via `--fixed-fps` or manual `SceneTree.ProcessFrame` awaits), and after each state saves `GetViewport().GetTexture().GetImage().SavePng("res://../playtest/menu-shots/godot/<state>.png")`. Run headful with `--resolution 1920x1080`, capture, quit.
- [ ] **Step 2:** HTML side: browser agent opens `.superpowers/y2k-menu-demo.html`, executes the SAME interaction script (clicks/keys per state list above), screenshots each state at 1920×1080 into `playtest/menu-shots/html/`.
- [ ] **Step 3:** Compare pairs side-by-side (agent reads both images per state); log every divergence as `state: <godot-observed> vs <html-observed>`; fix values against the spec (not against the screenshot's vibe) and re-capture until pairs match. Known acceptable approximations to document, not chase: exact chrome reflection quality, font metrics (Arial Black vs Godot bold), WebAudio timbre nuances.
- [ ] **Step 4:** Audio check: export DnB/Gabba loop WAVs + each SFX from MenuAudio to `playtest/menu-shots/audio/`; verify durations (§7: loop lengths, tick 35ms), peak < 1.0 (no clipping), and loop-boundary sample delta ≈ 0 (no click). Owner listens for final accept.
- [ ] **Step 5:** Owner final playtest + confirm. Only then write lock-in DDT tests for high-level behavior (screen flow, item tables, settings cycles) per AGENTS.md.
