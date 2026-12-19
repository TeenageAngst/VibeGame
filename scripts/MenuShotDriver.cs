using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>DEBUG-ONLY verification harness. Boots MenuDemo windowed at
/// 1920x1080, replays a fixed input script, and saves one PNG per state to
/// playtest/menu-shots/godot/ so changes can be visually verified without a
/// human at the keyboard. Not referenced by any game scene.</summary>
public partial class MenuShotDriver : Node3D
{
	// Project-relative (controller ruling): captures must land inside the
	// repo running the driver, not a hardcoded absolute path.
	private static readonly string OutDir = ProjectSettings.GlobalizePath("res://playtest/menu-shots/godot");

	public override async void _Ready()
	{
		System.IO.Directory.CreateDirectory(OutDir);
		var demo = GD.Load<PackedScene>("res://scenes/menu/MenuDemo.tscn").Instantiate();
		AddChild(demo);

		await Settle(2.5f); // title/banner/footer bakes + boot screen
		await Shoot("01-boot");

		Press(Key.Enter); // boot gate -> loading bar
		await Shoot("02-loading", 0.35f);
		await Settle(2.8f); // load fill + transition + main bars bake
		// 03-main is the TRUE pre-BRYCE reference frame for the off-state
		// purity gate below: it MUST be captured before BRYCE is ever
		// toggled on (the toggle click is the next step) - do not reorder.
		// Log the parallax anchor at the reference frame (see
		// LogMouseAnchor): it must match the bryce-04-off print below.
		LogMouseAnchor("03-main");
		await Shoot("03-main");

		// BRYCE toggle (Task 1): synthetic-click the in-world toggle through
		// the same _UnhandledInput path a real mouse press takes; MenuBryce
		// must print [MenuBryce] state=on. The flip is asserted (final-review
		// finding 2a): a dead click FAILS the gate instead of passing silent.
		var bryce = demo.GetNodeOrNull<MenuBryce>("World/Bryce");
		if (bryce?.Toggle == null)
		{
			_toggleOk = false; // no toggle = no click = nothing verified
			GD.PrintErr("[MenuShotDriver] BRYCE toggle missing - layer toggle untested");
		}
		else
		{
			Vector2 brycePos = bryce.Toggle.ScreenPosition();
			GD.Print($"[MenuShotDriver] bryce toggle screen pos: {brycePos}");
			Click(brycePos);
			await Settle(0.6f); // covers the 0.4 s wipe; state flips on click
			if (!bryce.Enabled)
			{
				_toggleOk = false;
				GD.PrintErr("[MenuShotDriver] VERIFY FAIL: toggle click did not enable the BRYCE layer");
			}
		}
		await Shoot("bryce-01-main-on");

		// Task 2: the water element itself (toggle on, main screen), plus the
		// flicker probe later tasks re-assert (review focus #2): three frames
		// 120 ms apart while the water runs - no blend-order swap allowed.
		// Shoot() records each name, so all four land in the VERIFY gate.
		await Settle(0.15f);
		await Shoot("bryce-02-water");
		for (int f = 0; f < 3; f++)
		{
			await Settle(0.12f);
			await Shoot($"bryce-flicker{f}");
		}

		// Task 3: the marble colonnade itself (toggle on, main screen): six
		// fake-lit columns ringing the scene, accent-tinted speculars.
		await Settle(0.15f);
		await Shoot("bryce-03-columns");

		// Task 4: orbiting orbs + spiral crystal staircase (toggle on, main
		// screen), plus the re-asserted flicker probe (review focus #2):
		// three frames 120 ms apart - the halos over the water must not
		// blend-order swap. Shoot() records each name, so all four land in
		// the VERIFY gate.
		await Settle(0.15f);
		await Shoot("bryce-05-ornaments");
		for (int f = 0; f < 3; f++)
		{
			await Settle(0.12f);
			await Shoot($"bryce-05-flicker{f}");
		}

		// Task 5: the hovering toroidals mid-drift (toggle on, main screen),
		// plus the re-asserted flicker probe (review focus #2) and the dt-
		// spike slosh guard re-assert (review focus #4): four frames 120 ms
		// apart - no blend-order swap and no bowl surface pop allowed.
		// Shoot() records each name, so all four land in the VERIFY gate.
		await Settle(0.15f);
		await Shoot("bryce-05-slosh");
		for (int f = 0; f < 3; f++)
		{
			await Settle(0.12f);
			await Shoot($"bryce-05-slosh-flicker{f}");
		}

		// Wave B: the whole swarm live at once (grid + tunnel + prisms +
		// statues + density-bumped orbs/slabs/toroidals), main screen with
		// BRYCE on, plus the re-asserted flicker probe (review focus #2).
		// Shoot() records each name, so all four land in the VERIFY gate.
		await Settle(0.15f);
		await Shoot("bryce-06-swarm");
		for (int f = 0; f < 3; f++)
		{
			await Settle(0.12f);
			await Shoot($"bryce-06-flicker{f}");
		}

		// FPS probe (wave-B task 6): average Engine.GetFramesPerSecond() over
		// ~2 s and print once. Placed HERE - right after the swarm captures,
		// while BRYCE is on and everything is live - because the <55 fps cut
		// rule (orbs/slabs) is about this layer; at the end of the run BRYCE
		// is toggled off and the measurement would be of an empty scene.
		double fpsSum = 0.0;
		const int fpsSamples = 20;
		for (int i = 0; i < fpsSamples; i++)
		{
			await Settle(0.1f);
			fpsSum += Engine.GetFramesPerSecond();
		}
		double fpsAvg = fpsSum / fpsSamples;
		GD.Print($"[MenuShotDriver] fps={fpsAvg:F1}");
		// Finding 2b: the probe is a gate input, not just a print - the
		// <55 fps cut rule applies to this exact measurement (BRYCE live).
		if (fpsAvg < 55)
		{
			_fpsOk = false;
			GD.PrintErr($"[MenuShotDriver] VERIFY FAIL: fps {fpsAvg:F1} < 55 with BRYCE live");
		}

		// Finding 2c: sub-screen accent capture - the spec's tint-per-screen-
		// accent headline needs one frame of BRYCE on a non-main screen.
		// SETTINGS carries the 0xffb02e orange accent (vs main-screen
		// 0x00e5ff teal) and MenuBryce re-reads MenuWorld's accent every
		// frame, so this frame is the first visual evidence the layer
		// re-tints per screen. Navigation mirrors the existing SETTINGS
		// visit below (index 2 = Down Down + Enter); Escape returns to main
		// with the selection reset, so the rest of the script is unchanged.
		// BRYCE is still on here - it is toggled off later in the run.
		Press(Key.Down); Press(Key.Down);
		await Settle(0.5f);
		Press(Key.Enter);
		await Settle(2.8f);
		await Shoot("bryce-07-settings-accent");
		Press(Key.Escape);
		await Settle(2.8f);

		// Owner-rule interop proof (BRYCE still ON here; toggled off later):
		// (a) geometric - the toggle's collider must not intersect any menu
		// furniture collider nor sit on any camera->furniture click ray
		// (MenuDemo.Raycast has NO collision mask, so a stray Bryce body in
		// front of a bar would silently eat the click); (b) functional - the
		// full menu interaction sequence replayed through BOTH real input
		// paths (keyboard nav + synthetic mouse clicks on the 3D colliders,
		// mirroring captures 04/05/08-12), asserting the menu state actually
		// changed at every step. Folded into the VERIFY gate via _interopOk.
		await InteropProbe(demo, bryce);

		// Meta family ("shapes out of shapes"): the grand gear pair + geodesic
		// node-sphere + prism starburst, main screen with BRYCE on (the
		// interop probe ends back on main). Shoot() records the name, so it
		// lands in the VERIFY gate.
		await Settle(0.3f);
		await Shoot("bryce-09-meta");

		// GUI routing probe: synthetic click on the DnB pad button (index 4,
		// bottom center). If [PadDbg] fires, synthetic GUI input reaches the
		// controls and the bug is real-mouse-specific; if not, the whole GUI
		// input path is dead.
		GD.Print("[MenuShotDriver] GUI probe: clicking DnB pad");
		Click(new Vector2(1550, 1032));
		await Settle(0.4f);

		// Flicker probe: three frames 120ms apart while the camera sways.
		for (int f = 0; f < 3; f++)
		{
			await Settle(0.12f);
			await Shoot($"flicker{f}");
		}

		Press(Key.Down);
		await Settle(0.5f);
		await Shoot("04-main-sel2");

		Press(Key.Up); // selection back to index 0 so Enter = NEW GAME
		await Settle(0.3f);
		Press(Key.Enter); // NEW GAME
		await Settle(2.8f);
		await Shoot("05-newgame");
		Press(Key.Down);
		await Settle(0.4f);
		await Shoot("06-newgame-diff2");

		Press(Key.Escape); // back to main
		await Settle(2.8f);
		await Shoot("07-back-main");

		// BRYCE off again: same click path; MenuBryce must print state=off.
		// Asserted like the first click (finding 2a): a dead click FAILS.
		if (bryce?.Toggle != null)
		{
			Click(bryce.Toggle.ScreenPosition());
			await Settle(0.6f);
			if (bryce.Enabled)
			{
				_toggleOk = false;
				GD.PrintErr("[MenuShotDriver] VERIFY FAIL: toggle click did not disable the BRYCE layer");
			}
		}
		// Owner addition (crystal clock): it survives the toggle, so with
		// BRYCE OFF the clock node must still exist and be visible - the
		// graph-side half of the both-states contract (the visual half is
		// bryce-04-off / bryce-09-meta, reviewed against the captures).
		BryceClock? clock = bryce?.GetNodeOrNull<BryceClock>("Clock");
		Expect(clock != null && clock.Visible,
			"crystal clock present and visible with BRYCE off");

		// Log the parallax anchor at the purity frame; must match the
		// 03-main print (synthetic clicks cannot move it - see
		// LogMouseAnchor).
		LogMouseAnchor("bryce-04-off");
		await Shoot("bryce-04-off");

		// Owner contract B (off-state purity, machine-checked): with BRYCE
		// off the menu must be EXACTLY the pre-BRYCE menu - the toggle
		// control is the only allowed addition. 03-main (captured above,
		// before BRYCE was ever toggled on) is the reference; this frame
		// may differ from it only by the base menu's own animation (camera
		// sway, decor floaters, accent-light pulse, banner text) plus the
		// top-left toggle crystal/label mask. Mean absolute RGB difference;
		// the measured diff prints every run and the threshold carries the
		// animation noise with headroom (set from the first measured run).
		_purityOk = CheckOffStatePurity();

		// SETTINGS is the 3rd bar (index 2).
		Press(Key.Down); Press(Key.Down);
		await Settle(0.5f);
		await Shoot("08-main-sel-settings");
		Press(Key.Enter);
		await Settle(2.8f);
		await Shoot("09-settings");

		Press(Key.Enter); // toggle MUSIC row
		await Settle(0.6f);
		await Shoot("10-settings-toggled");

		Press(Key.Escape);
		await Settle(2.8f);

		// LOAD GAME is the 2nd bar (index 1).
		Press(Key.Down);
		await Settle(0.4f);
		Press(Key.Enter);
		await Settle(2.8f);
		await Shoot("11-load");

		Press(Key.Enter); // SLOT 1 -> toast
		await Settle(0.5f);
		await Shoot("12-load-toast");

		Press(Key.Escape);
		await Settle(2.8f);

		// CREDITS is the 4th bar (index 3).
		Press(Key.Down); Press(Key.Down); Press(Key.Down);
		await Settle(0.4f);
		Press(Key.Enter);
		await Settle(1.5f);
		await Shoot("13-credits");
		await Settle(3.0f); // let the scroll run
		await Shoot("14-credits-scrolled");

		Press(Key.Escape);
		await Settle(2.8f);

		// ABOUT is the 5th bar (index 4).
		Press(Key.Down); Press(Key.Down); Press(Key.Down); Press(Key.Down);
		await Settle(0.4f);
		Press(Key.Enter);
		await Settle(2.8f);
		await Shoot("15-about");

		GD.Print("[MenuShotDriver] done");
		if (GetNodeOrNull<MenuDemo>("MenuDemo") is MenuDemo demoNode)
			demoNode.GetNodeOrNull<MenuAudio>("Audio")?.ExportWavs(ProjectSettings.GlobalizePath("res://playtest/menu-shots/audio"));

		// Lock-in gate (DDT): every state we claimed to capture must exist and
		// be a real frame, AND the behavioral asserts must have held - the
		// toggle clicks flipped the layer (both ways), the fps probe read
		// >= 55, the BRYCE-on interop probe (toggle clearance + full
		// menu interaction through both input paths) passed, and the
		// off-state purity check (owner contract B) held. Godot's process
		// exit code is unreliable here (benign teardown noise makes it
		// non-zero even on clean runs), so the gate is the printed
		// VERIFY PASS/FAIL marker.
		bool ok = _toggleOk && _fpsOk && _interopOk && _purityOk;
		foreach (var name in _shots)
		{
			var path = $"{OutDir}/{name}.png";
			var fi = new System.IO.FileInfo(path);
			if (!fi.Exists || fi.Length < 1024)
			{
				ok = false;
				GD.PrintErr($"[MenuShotDriver] VERIFY FAIL: missing or blank {path}");
			}
		}
		GD.Print(ok ? "[MenuShotDriver] VERIFY PASS" : "[MenuShotDriver] VERIFY FAIL");
		GetTree().Quit(ok ? 0 : 1);
	}

	private readonly List<string> _shots = new();

	// Folded into the VERIFY gate (final-review finding 2a/2b): every toggle
	// click must have actually flipped MenuBryce.Enabled, and the fps probe
	// (taken with BRYCE live) must average >= 55. Both start true so a clean
	// run passes unchanged; a dead click or slow frame now FAILS the gate.
	private bool _toggleOk = true;
	private bool _fpsOk = true;

	// Owner-rule interop gate (BRYCE must not interfere with menu function):
	// set false by InteropProbe / AssertToggleClear on any failed assert.
	private bool _interopOk = true;

	// Owner contract B gate (off-state purity): false when bryce-04-off
	// drifts from the pre-BRYCE 03-main reference beyond the threshold.
	private bool _purityOk = true;

	// Purity comparison constants. The mask covers the BRYCE toggle - the
	// one persistent BRYCE addition the owner allows in the off state: the
	// crystal sits at the (72, 64) screen anchor with a <= ~50 px
	// half-extent and its label rides ~111 px below it (the "MORE BRYCE"
	// line spans to x ~ 320 / y ~ 205). Everything outside the mask must
	// match the pre-BRYCE frame up to base-menu animation. Sampling stride
	// 2 (every other pixel per axis) keeps the one-shot comparison ~1 s;
	// the mean over ~0.5M samples is stable far below the threshold.
	// Threshold calibration (2026-12-18 vista pass): a FULL BRYCE-layer
	// leak (03-main vs bryce-01-main-on) measures ~0.226 mean |diff| on
	// the 0-1 scale; the off-state animation noise (sway phase, decor
	// floaters, banner/headline animation, accent-light pulse; parallax
	// is constant across the run - see LogMouseAnchor) measured 0.0564
	// and 0.0613 over two runs, and the threshold carries ~2.3x headroom
	// over the worst measurement while staying ~1.6x under the leak
	// signal (a leaked layer is the only realistic failure mode: one
	// root visibility flip).
	private const int PurityMaskW = 340;
	private const int PurityMaskH = 230;
	private const int PurityStride = 2;
	private const float PurityThreshold = 0.14f;

	// ------------------------------------------------------------------
	// Interop probe (owner rule: "the BRYCE mode additions must not
	// interfere with the visibility or function of the menu buttons").
	//
	// Function half: the menu's activation paths are keyboard
	// (_UnhandledInput: arrows/WASD move, Enter/E activate, Esc back) and
	// mouse (MenuDemo.Raycast -> DirectSpaceState.IntersectRay with
	// CollideWithBodies and NO collision mask, so any physics body in front
	// of a bar/crystal eats the click). The probe replays navigation through
	// BOTH paths with BRYCE live and asserts the menu's own state changed -
	// Tile3D.Focused / Index / LabelText and the tile-row count, i.e. the
	// same state the 04/05/08-12 captures verify visually. Pixel-diffing was
	// considered and rejected: with BRYCE on, orbs/slabs/fluids animate every
	// frame, so idle-frame noise would swamp a selection-only change; node
	// state is the deterministic equivalent of "the screen changed".
	//
	// Visibility half, geometric: AssertToggleClear proves BryceToggle's
	// sphere never intersects a furniture collider and never sits on a
	// camera->furniture-corner ray (the only BRYCE body; audit confirmed all
	// other Bryce elements are MeshInstance3D-only). BryceShapes.MenuKeepOut
	// keeps the moving ornaments/prisms out of the furniture screen column
	// at render time; this assert covers the one collider BRYCE ships.
	// ------------------------------------------------------------------

	private async Task InteropProbe(Node demo, MenuBryce? bryce)
	{
		var cam = GetViewport().GetCamera3D();
		var tilesNode = demo.GetNodeOrNull<MenuTiles3D>("World/TileAnchor/Tiles");
		if (cam == null || tilesNode == null)
		{
			_interopOk = false;
			GD.PrintErr("[MenuShotDriver] VERIFY FAIL: interop probe - camera/tiles node missing, menu function untested");
			return;
		}

		// (a) Negative space: toggle collider clearance, enforced geometrically.
		if (bryce?.Toggle != null) AssertToggleClear(bryce.Toggle, cam, tilesNode, demo);
		else GD.PrintErr("[MenuShotDriver] interop: toggle missing - clearance assert skipped (toggle gate already failed)");

		// (b1) Keyboard path: Down/Up move the selection, Enter-equivalent
		// activation happens through the mouse step below.
		Tile3D? f = tilesNode.Focused;
		Expect(f != null && f.Index == 0 && f.LabelText == "NEW GAME",
			$"main screen opens with NEW GAME focused (got '{f?.LabelText}' #{f?.Index})");
		Press(Key.Down);
		await Settle(0.3f);
		f = tilesNode.Focused;
		Expect(f != null && f.Index == 1, $"keyboard Down moves selection to LOAD GAME (got #{f?.Index})");
		Press(Key.Up);
		await Settle(0.3f);
		f = tilesNode.Focused;
		Expect(f != null && f.Index == 0, $"keyboard Up returns selection to NEW GAME (got #{f?.Index})");

		// (b2) Mouse path on a bar's 3D collider: click NEW GAME at its
		// projected center - the exact path a real cursor click takes, and
		// the path a stray BRYCE collider would break first.
		int mainCount = tilesNode.Tiles.Count;
		Click(cam.UnprojectPosition(tilesNode.Tiles[0].GlobalPosition));
		await Settle(2.8f);
		// NewGame carries 5 rows too (same count as Main), so the row count
		// can't prove entry - the focused row's label can: EASY is NewGame's
		// first row, NEW GAME's is Main's.
		Expect(tilesNode.Focused?.LabelText == "EASY" && tilesNode.Tiles.Count == mainCount,
			$"mouse click on the NEW GAME bar enters its sub-screen (focused '{tilesNode.Focused?.LabelText}')");
		await Shoot("bryce-08-functional");
		int subIdx = tilesNode.Focused?.Index ?? -1;
		Press(Key.Down);
		await Settle(0.3f);
		Expect(tilesNode.Focused != null && tilesNode.Focused.Index != subIdx,
			"keyboard nav works inside the sub-screen with BRYCE on");
		Press(Key.Escape);
		await Settle(2.8f);
		Expect(tilesNode.Tiles.Count == mainCount && tilesNode.Focused?.Index == 0,
			"Escape returns to main with the selection reset");

		// (b3) Footer crystal path: PREV/NEXT click the z=2.2 crystal row
		// (world x -1.6 / +1.6 per MenuDemo.BuildCrystalFooter spacing).
		Node3D? next = FindFooterCrystal(demo, 1.6f);
		Node3D? prev = FindFooterCrystal(demo, -1.6f);
		if (next == null || prev == null)
		{
			_interopOk = false;
			GD.PrintErr("[MenuShotDriver] VERIFY FAIL: interop - footer crystal row not found, PREV/NEXT path untested");
			return;
		}
		Click(cam.UnprojectPosition(next.GlobalPosition));
		await Settle(0.3f);
		Expect(tilesNode.Focused?.Index == 1, $"NEXT crystal moves selection down (got #{tilesNode.Focused?.Index})");
		Click(cam.UnprojectPosition(prev.GlobalPosition));
		await Settle(0.3f);
		Expect(tilesNode.Focused?.Index == 0, $"PREV crystal moves selection up (got #{tilesNode.Focused?.Index})");
	}

	private void Expect(bool ok, string what)
	{
		if (ok) GD.Print($"[MenuShotDriver] interop ok: {what}");
		else
		{
			_interopOk = false;
			GD.PrintErr($"[MenuShotDriver] VERIFY FAIL: interop - {what}");
		}
	}

	/// <summary>Locates a footer CrystalButton by its world x (MenuDemo's
	/// private nested class is unreachable by type, and it sets no node name;
	/// the x slot is fixed by the frozen BuildCrystalFooter layout).</summary>
	private static Node3D? FindFooterCrystal(Node demo, float x)
	{
		foreach (Node c in demo.GetChildren())
		{
			if (c is Node3D n && n.GlobalPosition.DistanceTo(new Vector3(x, -1.75f, 2.2f)) < 0.05f)
				return n;
		}
		return null;
	}

	/// <summary>Geometric negative-space assert for the one BRYCE collider:
	/// BryceToggle's sphere must (1) not intersect any menu furniture
	/// collider (bar boxes + footer crystal/orb spheres) and (2) not sit on
	/// any camera->furniture ray (corner rays for boxes, center ray for
	/// spheres) - MenuDemo.Raycast is unmasked, so a ray clipped by the
	/// toggle sphere would die silently instead of activating the furniture.
	/// Prints the worst-case margin; any violation flips _interopOk.</summary>
	private void AssertToggleClear(BryceToggle toggle, Camera3D cam, MenuTiles3D tiles, Node demo)
	{
		float toggleR = 0.45f;
		foreach (Node c in toggle.GetChildren())
		{
			if (c is CollisionShape3D cs && cs.Shape is SphereShape3D sp) { toggleR = sp.Radius; break; }
		}
		Vector3 tc = toggle.GlobalPosition;
		Vector3 camPos = cam.GlobalPosition;

		float worstMargin = float.MaxValue;
		string worstWhat = "";

		// Bar tiles: axis-aligned boxes (tiles never rotate); extents read
		// from the live collider shapes, not hardcoded constants.
		foreach (Tile3D tile in tiles.Tiles)
		{
			foreach (Node c in tile.GetChildren())
			{
				if (c is not CollisionShape3D cs || cs.Shape is not BoxShape3D box) continue;
				// World AABB from the collider's live transform (handles any
				// scale/rotation; tiles are axis-aligned today either way).
				Transform3D xt = cs.GlobalTransform;
				Vector3 lh = box.Size * 0.5f;
				Vector3 wMin = new(float.MaxValue, float.MaxValue, float.MaxValue);
				Vector3 wMax = new(float.MinValue, float.MinValue, float.MinValue);
				for (int i = 0; i < 8; i++)
				{
					Vector3 w = xt * new Vector3(
						(i & 1) == 0 ? -lh.X : lh.X,
						(i & 2) == 0 ? -lh.Y : lh.Y,
						(i & 4) == 0 ? -lh.Z : lh.Z);
					wMin = new Vector3(Mathf.Min(wMin.X, w.X), Mathf.Min(wMin.Y, w.Y), Mathf.Min(wMin.Z, w.Z));
					wMax = new Vector3(Mathf.Max(wMax.X, w.X), Mathf.Max(wMax.Y, w.Y), Mathf.Max(wMax.Z, w.Z));
				}
				Vector3 center = (wMin + wMax) * 0.5f;
				Vector3 half = (wMax - wMin) * 0.5f;
				float margin = SphereBoxMargin(tc, toggleR, center, half);
				if (margin < worstMargin) { worstMargin = margin; worstWhat = $"bar '{tile.LabelText}' overlap"; }
				Expect(margin > 0f, $"toggle sphere clear of bar '{tile.LabelText}' collider (margin {margin:F2})");
				// Click-ray intercept: worst of the 8 corners + the center.
				float rayMargin = float.MaxValue;
				for (int i = 0; i < 9; i++)
				{
					Vector3 pt = i == 8 ? center : new Vector3(
						(i & 1) == 0 ? wMin.X : wMax.X,
						(i & 2) == 0 ? wMin.Y : wMax.Y,
						(i & 4) == 0 ? wMin.Z : wMax.Z);
					rayMargin = Mathf.Min(rayMargin, PointSegmentDist(camPos, pt, tc) - toggleR);
				}
				if (rayMargin < worstMargin) { worstMargin = rayMargin; worstWhat = $"ray to bar '{tile.LabelText}'"; }
				Expect(rayMargin > 0.05f, $"camera->bar '{tile.LabelText}' rays miss toggle (margin {rayMargin:F2})");
			}
		}

		// Footer crystals + BACK/MUSIC orbs: spheres under the MenuDemo root.
		foreach (Node c in demo.GetChildren())
		{
			if (c is not Node3D n || n.GetType().Name != "CrystalButton" && n.GetType().Name != "Orb") continue;
			float r = 0.5f;
			foreach (Node cc in n.GetChildren())
			{
				if (cc is CollisionShape3D cs && cs.Shape is SphereShape3D sp)
				{
					// Uniform scale from the basis column length (no
					// GetScale in this binding); orbs are scaled 0.6.
					float s = n.GlobalTransform.Basis.X.Length();
					r = sp.Radius * Mathf.Max(s, 0.01f);
					break;
				}
			}
			float margin = (tc - n.GlobalPosition).Length() - toggleR - r;
			if (margin < worstMargin) { worstMargin = margin; worstWhat = $"{n.GetType().Name} overlap"; }
			Expect(margin > 0f, $"toggle sphere clear of footer '{n.GetType().Name}' (margin {margin:F2})");
			float rayMargin = PointSegmentDist(camPos, n.GlobalPosition, tc) - toggleR;
			if (rayMargin < worstMargin) { worstMargin = rayMargin; worstWhat = $"ray to footer {n.GetType().Name}"; }
			Expect(rayMargin > 0.05f, $"camera->footer '{n.GetType().Name}' ray misses toggle (margin {rayMargin:F2})");
		}

		GD.Print($"[MenuShotDriver] toggle clearance worst margin {worstMargin:F2} ({worstWhat})");
	}

	/// <summary>Signed distance between a sphere and an axis-aligned box
	/// (negative = intersection).</summary>
	private static float SphereBoxMargin(Vector3 sphereC, float sphereR, Vector3 boxC, Vector3 boxHalf)
	{
		Vector3 closest = new(
			Mathf.Clamp(sphereC.X, boxC.X - boxHalf.X, boxC.X + boxHalf.X),
			Mathf.Clamp(sphereC.Y, boxC.Y - boxHalf.Y, boxC.Y + boxHalf.Y),
			Mathf.Clamp(sphereC.Z, boxC.Z - boxHalf.Z, boxC.Z + boxHalf.Z));
		return (sphereC - closest).Length() - sphereR;
	}

	/// <summary>Distance from point p to the segment a-b.</summary>
	private static float PointSegmentDist(Vector3 a, Vector3 b, Vector3 p)
	{
		Vector3 ab = b - a;
		float len2 = ab.LengthSquared();
		float t = len2 > 0f ? Mathf.Clamp((p - a).Dot(ab) / len2, 0f, 1f) : 0f;
		return (a + ab * t - p).Length();
	}

	private async Task Settle(float seconds) =>
		await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

	private async Task Frames(int n)
	{
		for (int i = 0; i < n; i++)
			await ToSignal(Engine.GetMainLoop(), SceneTree.SignalName.ProcessFrame);
	}

	private async Task Shoot(string name, float settle = 0f)
	{
		if (settle > 0f) await ToSignal(GetTree().CreateTimer(settle), SceneTreeTimer.SignalName.Timeout);
		await Frames(2);
		var img = GetViewport().GetTexture().GetImage();
		img.SavePng($"{OutDir}/{name}.png");
		_shots.Add(name);
		GD.Print($"[MenuShotDriver] captured {name}");
	}

	/// <summary>Purity-gate diagnostic: prints the viewport mouse position
	/// at a reference capture. MenuWorld's camera parallax keys off
	/// GetMousePosition every frame, so a mid-run OS cursor move would
	/// shift both reference frames' parallax and add a large constant to
	/// the purity diff. Synthetic input cannot move the tracked position
	/// (verified in-run 2026-12-18: ParseInputEvent'd motion AND button
	/// events leave GetMousePosition untouched - a "park the mouse"
	/// injection proved to be a no-op and was removed), so parallax
	/// constancy across the run rests on the OS cursor staying put; these
	/// two prints are the run-log evidence that it did.</summary>
	private void LogMouseAnchor(string when) =>
		GD.Print($"[MenuShotDriver] purity mouse ({when}) = {GetViewport().GetMousePosition()}");

	/// <summary>Owner contract B, machine-checked: mean absolute RGB
	/// difference between the pre-BRYCE 03-main reference and the
	/// BRYCE-off bryce-04-off frame, over the whole image minus the
	/// top-left toggle mask (the one allowed persistent addition),
	/// sampled at stride 2. Prints the measured diff every run; fails the
	/// VERIFY gate when it exceeds PurityThreshold (animation noise plus
	/// headroom - see the constants). A leaked BRYCE layer measures ~10x
	/// the threshold, so the gate stays meaningful.</summary>
	private bool CheckOffStatePurity()
	{
		var a = Image.LoadFromFile($"{OutDir}/03-main.png");
		var b = Image.LoadFromFile($"{OutDir}/bryce-04-off.png");
		if (a == null || b == null)
		{
			GD.PrintErr("[MenuShotDriver] VERIFY FAIL: purity - 03-main/bryce-04-off capture missing");
			return false;
		}
		if (a.GetSize() != b.GetSize())
		{
			GD.PrintErr("[MenuShotDriver] VERIFY FAIL: purity - reference and off-state frame sizes differ");
			return false;
		}
		Vector2I size = a.GetSize();
		double sum = 0.0;
		long n = 0;
		for (int y = 0; y < size.Y; y += PurityStride)
		{
			for (int x = 0; x < size.X; x += PurityStride)
			{
				if (x < PurityMaskW && y < PurityMaskH) continue;
				Color ca = a.GetPixel(x, y);
				Color cb = b.GetPixel(x, y);
				sum += Mathf.Abs(ca.R - cb.R) + Mathf.Abs(ca.G - cb.G) + Mathf.Abs(ca.B - cb.B);
				n += 3;
			}
		}
		double mean = sum / n;
		GD.Print($"[MenuShotDriver] off-state purity: mean|diff|={mean:F5} (threshold {PurityThreshold:F5}, mask {PurityMaskW}x{PurityMaskH}, stride {PurityStride})");
		if (mean > PurityThreshold)
		{
			GD.PrintErr($"[MenuShotDriver] VERIFY FAIL: off-state purity - bryce-04-off differs from pre-BRYCE 03-main by {mean:F5} > {PurityThreshold:F5} (BRYCE residue in the off state?)");
			return false;
		}
		return true;
	}

	private static void Press(Key keycode)
	{
		Input.ParseInputEvent(new InputEventKey { Keycode = keycode, Pressed = true });
		Input.ParseInputEvent(new InputEventKey { Keycode = keycode, Pressed = false });
	}

	private static void Click(Vector2 pos)
	{
		Input.ParseInputEvent(new InputEventMouseButton
		{
			ButtonIndex = MouseButton.Left, Pressed = true, Position = pos, GlobalPosition = pos,
		});
		Input.ParseInputEvent(new InputEventMouseButton
		{
			ButtonIndex = MouseButton.Left, Pressed = false, Position = pos, GlobalPosition = pos,
		});
	}
}
