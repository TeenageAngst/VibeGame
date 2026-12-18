using System;
using Godot;

/// <summary>
/// BRYCE maximalist backdrop layer host. Task 1 laid the scaffold: the
/// MORE/LESS BRYCE toggle, the accent-tinted fade wipe that swaps the layer
/// in and out, and LayerRoot for the content. Task 2 added the first element
/// (mirror water under LayerRoot); Task 3 the marble colonnade; Task 4 the
/// orbiting orbs + spiral crystal staircase; Task 5 the hovering toroidals
/// with sloshing water bowls. The mirror-chrome upgrade ("Upgrade to real
/// mirrors") added the layer's ReflectionProbe: every chrome family's opaque
/// core is a shaded StandardMaterial3D mirror whose engine IBL samples the
/// probe's cubemap (BryceShapes.ChromeShaderCode is only the low-alpha style
/// veil over it - it carries no sampler). SetEnabled gates the probe on
/// layer visibility so it burns no per-frame captures while off.
///
/// Everything BRYCE tints reads MenuWorld.AccentCurrent (the single accent
/// source) every frame into Accent, so the layer always matches the live
/// screen palette. MenuDemo is never touched: the toggle handles its own
/// input and this node owns its own CanvasLayer wipe.
/// </summary>
public partial class MenuBryce : Node3D
{
	private MenuWorld _world = null!;
	private Node3D _root = null!;    // layer content root; visible only when enabled
	private BryceWater _water = null!; // Task 2: mirror water, first element
	private BryceColumns _columns = null!; // Task 3: marble colonnade
	private BryceOrnaments _ornaments = null!; // Task 4: orbs + crystal staircase
	private BryceToroidal _toroidal = null!; // Task 5: hovering slosh-bowl toroidals
	private BryceGrids _grids = null!;       // Wave B: wireframe grid horizon
	private BrycePrisms _prisms = null!;     // Wave B: revolving prism field
	private BryceStatues _statues = null!;   // Wave B: SMK marble statues
	private BryceMeta _meta = null!;         // Meta: shapes out of shapes (gear pair, lattice, starburst)
	private BryceClock _clock = null!;       // Owner add: crystal clock, REAL time, BOTH states
	private ColorRect _fade = null!; // full-screen accent wipe
	private Camera3D? _cam;          // cached at _Ready; drives the toggle anchor
	private Tween? _wipe;

	// Real mirror chrome (owner decision "Upgrade to real mirrors"): the
	// layer's single ReflectionProbe. Godot 4.7 exposes NO script-side probe
	// texture (no get_texture in the 4.7.2 API dump), and the built-in
	// `refprobe1_texture` scene sampler binds ONLY the engine's standard-
	// material programs - a custom ShaderMaterial that declares it reads
	// Godot's default WHITE sampler (verified by capture: flat-white balls,
	// reverted). The shipped mirror is therefore NATIVE: every chrome core
	// (orb cores, free balls, toroidal rings) is a shaded StandardMaterial3D
	// (Metallic 1 / Roughness 0.06) whose engine IBL (reflection_process)
	// samples this probe's cubemap; BryceShapes.ChromeShaderCode is only the
	// low-alpha style veil blended over the cores and carries no sampler.
	// Volume from the placement constants: chrome balls drift x [1.45, 5.65]
	// y [-1.82, 4.82] z [-3.0, 1.6] (BryceOrnaments BallBase +/- BallDrift/
	// BobAmp), orb rings sweep +/-4.6, toroidals sit at z=-1, statues flank
	// at x +/-4.2, water/floor at y=-3.35, and the prism field rings to
	// +/-6.9 (BrycePrisms ring radius + Lissajous drift) - the box below
	// contains every chrome element plus margin. The box USED to stop at
	// z +/-4.8 and miss the prism field's outer ring: metal outside a probe
	// falls back to the dark environment background color, so the
	// white-card fix's mirror-shaded prisms presented as flat DARK navy
	// cards (bryce-09-meta mid-right) until the box was sized to the prism
	// field. MaxDistance 140 reaches the r=120 sky sphere so upward
	// reflections capture the painted sky mesh (fog-exempt,
	// menu_starfield.gdshader) instead of the flat background color.
	// UpdateMode: Always (real-time, the brief's preferred mode) while the
	// layer is on; SetEnabled flips it to Once + invisible while off so the
	// probe burns zero per-frame captures in the default off state (Once =
	// one capture then idle; Always re-captures every frame the moment it is
	// flipped back on, before the wipe reveals the layer). The sanctioned
	// fps fallback, if Always ever fails the 55 gate, is staying on Once
	// permanently + a small position nudge per SetEnabled (4.7 docs: moving
	// the probe forces an update). One probe only (docs: at most one
	// UPDATE_ALWAYS per scene).
	private ReflectionProbe? _probe;

	/// <summary>Whether the BRYCE layer is currently shown.</summary>
	public bool Enabled { get; private set; }

	/// <summary>Live MenuWorld accent, pushed every _Process. Later BRYCE
	/// elements tint with this.</summary>
	public Color Accent { get; private set; }

	/// <summary>The in-world toggle button (also the driver's aim target).</summary>
	public BryceToggle? Toggle { get; private set; }

	public override void _Ready()
	{
		_world = GetParent() as MenuWorld
			?? throw new InvalidOperationException("MenuBryce must be hosted under MenuWorld");

		// Layer content root: hidden until the layer is enabled.
		_root = new Node3D { Name = "LayerRoot", Visible = false };
		AddChild(_root);

		// Task 2: mirror water is the first element, live under the root so
		// it is only visible while BRYCE is enabled.
		_water = new BryceWater { Name = "Water" };
		_root.AddChild(_water);

		// Task 3: the marble colonnade rings the scene under the same root
		// (inherits enabled-visibility per the controller ruling).
		_columns = new BryceColumns { Name = "Columns" };
		_root.AddChild(_columns);

		// Task 4: orbiting gel orbs + spiral crystal staircase under the
		// same root (inherits enabled-visibility per the controller ruling).
		_ornaments = new BryceOrnaments { Name = "Ornaments" };
		_root.AddChild(_ornaments);

		// Task 5: hovering toroidals with sloshing water bowls under the
		// same root (inherits enabled-visibility per the controller ruling).
		_toroidal = new BryceToroidal { Name = "Toroidal" };
		_root.AddChild(_toroidal);

		// Wave B: the swarm shapes - the wireframe grid horizon and the
		// revolving prism field - plus the SMK marble statues framing the
		// staircase, all under the same root (enabled-visibility).
		_grids = new BryceGrids { Name = "Grids" };
		_root.AddChild(_grids);
		_prisms = new BrycePrisms { Name = "Prisms" };
		_root.AddChild(_prisms);
		_statues = new BryceStatues { Name = "Statues" };
		_root.AddChild(_statues);

		// Meta family ("shapes out of shapes"): the grand gear pair, the
		// geodesic node-sphere and the prism starburst under the same root
		// (enabled-visibility per the controller ruling).
		_meta = new BryceMeta { Name = "Meta" };
		_root.AddChild(_meta);

		// Owner addition: the crystal clock tells real local time in AND out
		// of Bryce mode, so it is hosted HERE (MenuBryce level, sibling of
		// LayerRoot and of the toggle) - never under the hidden layer root.
		// Static furniture placement on the z=2.2 plane (see BryceClock doc);
		// mesh-only, so it cannot eat menu clicks.
		_clock = new BryceClock { Name = "Clock", Position = new Vector3(3.92f, 0.77f, 2.2f) };
		AddChild(_clock);

		// Real mirror chrome: the layer's ReflectionProbe (see field doc).
		// Sibling of LayerRoot, NOT under it: the probe's own gate (Visible +
		// UpdateMode, flipped in SetEnabled) is the single switch - LayerRoot's
		// visibility must not double-gate it. Starts Once + invisible because
		// the layer boots OFF: no per-frame captures before the first toggle,
		// and SetEnabled(true) flips it to Always BEFORE the wipe tween starts,
		// so by the wipe midpoint (root reveal) the cubemap is already fresh -
		// no stale/black first frame. BlendDistance 0 = no edge fade (the box
		// already covers the whole volume); shadows stay off (probe-rendered
		// shadows every frame are the docs' explicit perf trap).
		_probe = new ReflectionProbe
		{
			Name = "ChromeProbe",
			UpdateMode = ReflectionProbe.UpdateModeEnum.Once,
			Visible = false,
			Size = new Vector3(16f, 12f, 16f),
			MaxDistance = 140f,
			BlendDistance = 0f,
			EnableShadows = false,
		};
		_probe.Position = new Vector3(0f, 0.6f, 0f);
		AddChild(_probe);

		// Fade wipe: full-screen accent ColorRect on its own CanvasLayer,
		// above every HUD layer (MenuDemo's topmost is Flash at 31) so the
		// swap is fully covered. Never eats clicks.
		var fadeLayer = new CanvasLayer { Name = "Fade", Layer = 32 };
		AddChild(fadeLayer);
		_fade = new ColorRect
		{
			Name = "Wipe",
			Color = Colors.White, // retinted to Accent every _Process
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Modulate = new Color(1f, 1f, 1f, 0f),
			Visible = false,
		};
		_fade.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		fadeLayer.AddChild(_fade);

		// Toggle: a sibling of the root, never hidden with it (it is the
		// control, not the content). Anchored to screen (72, 64) - top-left,
		// under the MEMORY CARD line - on the z=2.2 plane. The camera is
		// never still (punch z 9.4<->7.7 per screen change, plus sway and
		// mouse parallax), so a one-shot unprojection would drift off-screen;
		// _Process re-anchors it every frame instead.
		_cam = GetViewport().GetCamera3D();
		Toggle = new BryceToggle { Name = "Toggle" };
		Toggle.Toggled += () => SetEnabled(Toggle.Enabled);
		AddChild(Toggle);
		PlaceToggle();
	}

	/// <summary>Screen anchor for the toggle: top-left, under the MEMORY CARD
	/// line. Was (28, 48); now (72, 64) per final-review finding 3. The
	/// centered label overflowed the left edge at x=28, so the label is
	/// left-aligned from the node origin (see BryceToggle) and the anchor
	/// moved right/down until the crystal itself clears every edge: the
	/// label sits 0.55 world units below the crystal and its observed
	/// screen offset (~111 px) puts px/world at ~150-200 on this plane, so
	/// the 0.22-radius / 0.5-tall crystal spans ~37-50 px half-extent.
	/// (72, 64) keeps >= ~13 px margin on the top/left for every estimate
	/// while staying in the owner's corner (MEMORY CARD line is x 16..~185,
	/// y 14..35) and clear of the first menu bar (top ~y 225).</summary>
	private static readonly Vector2 ToggleAnchor = new(72f, 64f);

	private void PlaceToggle()
	{
		if (_cam == null || Toggle == null) return;
		Toggle.Position = BryceShapes.UnprojectToZ22(_cam, ToggleAnchor);
	}

	/// <summary>Flip the layer. The root visibility swaps at the midpoint of
	/// a 0.4 s accent wipe (alpha 0 -> 0.8 -> 0), so the change wipes instead
	/// of cutting. Prints the state flag the shot driver verifies.</summary>
	public void SetEnabled(bool on)
	{
		if (Enabled == on) return;
		Enabled = on;
		if (Toggle != null) Toggle.Enabled = on;
		GD.Print($"[MenuBryce] state={(on ? "on" : "off")}");

		// Mirror-probe gate (fix round 1, Important #2): the probe updates
		// only while the layer is on. UpdateMode Always costs six full scene
		// renders per frame - pure waste in the default off state - so this
		// flips it to Once + invisible on the way out and back to Always +
		// visible on the way in, BEFORE the wipe tween starts: Always
		// re-captures every frame from this instant, so the cubemap is fresh
		// by the wipe midpoint that reveals the layer (no stale first frame),
		// and off-state frames burn no probe captures at all.
		if (_probe != null)
		{
			_probe.Visible = on;
			_probe.UpdateMode = on
				? ReflectionProbe.UpdateModeEnum.Always
				: ReflectionProbe.UpdateModeEnum.Once;
		}

		// Kill any in-flight wipe so rapid toggles can't interleave two
		// midpoints and leave the root visibility desynced.
		_wipe?.Kill();
		_fade.Visible = true;
		_wipe = CreateTween();
		_wipe.TweenProperty(_fade, "modulate:a", 0.8f, 0.2f);
		_wipe.TweenCallback(Callable.From(() => _root.Visible = on));
		_wipe.TweenProperty(_fade, "modulate:a", 0f, 0.2f);
		_wipe.TweenCallback(Callable.From(() => _fade.Visible = false));
	}

	public override void _Process(double delta)
	{
		// Keep the toggle on its screen anchor while the camera moves (see
		// _Ready). Same per-frame transform pattern as MenuDemo's orbs and
		// crystal buttons; no allocations.
		PlaceToggle();
		// Single accent source (controller ruling): read MenuWorld every
		// frame; struct assignment, no per-frame allocations.
		Accent = _world.AccentCurrent;
		_fade.Color = Accent;

		// The crystal clock ticks in BOTH states (it survives the toggle):
		// hands from DateTime.Now, accent tint - struct writes only.
		_clock.Accent = Accent;
		_clock.Tick();

		// Drive the water swell + accent. Controller ruling: pass the Accent
		// components as-is (sRGB treated as linear, CrystalButton precedent).
		// Uniform writes only - no per-frame allocations.
		_water.Tick((float)Time.GetTicksMsec() / 1000f);
		_water.WaterMat.SetShaderParameter("accent", new Vector3(Accent.R, Accent.G, Accent.B));

		// Task 3: the columns' fake key light IS the accent - same pass-as-is
		// ruling, uniform write only (struct, no allocations).
		_columns.MarbleMat.SetShaderParameter("lightTint", new Vector3(Accent.R, Accent.G, Accent.B));

		// Wave B: the statues share the columns' marble shader, so they ride
		// the same accent lightTint push (their own material instance).
		_statues.MarbleMat.SetShaderParameter("lightTint", new Vector3(Accent.R, Accent.G, Accent.B));

		// Task 4: ornaments tick only while the layer is shown (the brief
		// gates them on Enabled). Accent flows in as a struct property;
		// Tick does the per-orb hue shifts + fluid uniforms + transforms,
		// no per-frame allocations.
		if (Enabled)
		{
			_ornaments.Accent = Accent;
			_ornaments.Tick((float)Time.GetTicksMsec() / 1000f);

			// Task 5: toroidals tick on the same clock; Tick integrates each
			// bowl's SloshSim (dt clamped inside) and pushes the fluid
			// uniforms + drift transforms, no per-frame allocations.
			_toroidal.Accent = Accent;
			_toroidal.Tick((float)Time.GetTicksMsec() / 1000f);

			// Wave B: the grid horizon and the prism field tick on the same
			// clock. Both Ticks are allocation-free (struct transform writes
			// + string-keyed uniform pushes); the prisms' Accent setter
			// change-guards, so per-frame cost is a compare unless the
			// palette moved.
			_grids.Accent = Accent;
			_grids.Tick((float)Time.GetTicksMsec() / 1000f);
			_prisms.Accent = Accent;
			_prisms.Tick((float)Time.GetTicksMsec() / 1000f);

			// Meta: the composite constructs tick on the same clock. Tick is
			// allocation-free (four root rotations + four guarded positions +
			// uniform pushes); the Accent setter is a struct property.
			_meta.Accent = Accent;
			_meta.Tick((float)Time.GetTicksMsec() / 1000f);
		}
	}
}