using Godot;

/// <summary>
/// BRYCE Task 5 hovering toroidals: six chrome-white tori drifting on
/// slow sine paths, each cradling a small inverted-cone fluid bowl whose
/// surface sloshes against the container's motion via BryceShapes.SloshSim
/// (spring 26 / damper 5.5 / tilt clamp +/-0.35, dt clamped <= 0.05 inside
/// Step - review focus #4's anti-pop guard, verbatim CrystalButton physics).
///
/// Per toroidal i (brief formulas): center drifts
/// x = sin(t*0.35 + i*2.1) * 1.6, y = 0.6 + sin(t*0.9 + i) * 0.15, on a
/// fixed z behind the menu bars. The shell is one shared TorusMesh
/// (inner 0.5, outer 0.72 - the MenuDemo chrome-ring proportions) under one
/// shared OPAQUE real-mirror material (shaded StandardMaterial3D, Metallic 1
/// / Roughness 0.06 - the engine IBL on it samples MenuBryce's live
/// ReflectionProbe; the mirror-chrome upgrade replaced the fake-chrome env
/// shader, which only ever painted a sky ramp) plus a 1.03x inline
/// ChromeShaderCode style veil (ramp + sun + accent + fresnel + dither, low
/// alpha) over it. Opaque means default depth write, and the water/bowl
/// stack still can't blend-order-swap: the bowl blends over the opaque
/// depth-writing mirror shell (and over the depth-draw-never veil).
/// The bowl is the shared ConeMesh(0.45, 0.3) rotated
/// tip-down, carrying the FluidShaderCode with fillUp=0 so the liquid pools
/// at the tip end - the bottom of the inverted bowl - and a per-toroidal
/// tilt uniform from its own SloshSim. The bowl sits +0.05 toward the
/// camera of its shell so the transparent sort distance is unambiguous
/// frame-to-frame (halo precedent).
///
/// Slosh axis + gain (documented deviation, see task report): the brief
/// names the node's y, but the verification gate is "surface leans OPPOSITE
/// the DRIFT direction" and the drift is on x; a y-fed tilt oscillates at
/// the bob frequency with zero correlation to drift direction. The drift
/// axis (x) is fed into the UNMODIFIED SloshSim instead, keeping its sign
/// convention (target = -acc * 0.02: the surface leans against container
/// acceleration, like liquid in a moving cup). TiltGain scales the pushed
/// Tilt because SloshSim's raw target for a pure sinusoid peaks at ~0.004 -
/// sub-perceptual in-shader (CrystalButton's visible slosh rides click
/// jolts, which toroidals don't have); x40 lands the peak lean at ~0.16,
/// ~4x the shader's base surface ripple (+/-0.035), still well under the
/// +/-0.35 clamp so nothing clips.
///
/// Perf (60fps constraint): meshes + shell material shared across the
/// family, motion constants precomputed, Tick writes struct transforms and
/// uniform floats/structs only - zero per-frame heap allocations.
/// </summary>
public partial class BryceToroidal : Node3D
{
	private const int Count = 6;

	// Brief motion constants: x drift amp/speed/phase step, y base/amp/speed.
	private const float DriftAmp = 1.6f;
	private const float DriftSpeed = 0.35f;
	private const float DriftPhaseStep = 2.1f;
	private const float BaseY = 0.6f;
	private const float BobAmp = 0.15f;
	private const float BobSpeed = 0.9f;

	// Chrome treatment pass (owner feedback: "I don't see the chrome"): the
	// shell is OPAQUE fake chrome now (BryceShapes.ChromeShaderCode) - the
	// old alpha-0.5 ghost ring never read as metal. No alpha constant left.

	// Fixed depth behind the menu bars (bars sit on the z=0 anchor plane,
	// the toggle plane is z=2.2): the toroidals read as backdrop garnish.
	// The near side of the crystal staircase ring (slabs closer to the
	// camera than z=-1) can still pass in front of a bowl now and then -
	// accepted crowding of the maximalist stack; x/y are brief-fixed and
	// the slab ring encloses the origin at every depth behind the bars, so
	// no z escapes it (see task report).
	private const float RootZ = -1.0f;

	// Presentation tilt: the camera sits nearly level with the drift height
	// (y 0.4 vs 0.6). A flat XZ torus is an invisible edge-on sliver (first
	// capture proved it), but tipping the hole axis ALL the way at the
	// camera is just as bad in reverse: the bowl's liquid walls then read
	// edge-on and the surface vanishes (isolation capture with the liquid
	// tinted off-accent). ~49 degrees
	// is the sweet spot - the ring stays a readable ellipse AND the camera
	// looks ~41 degrees into the bowl, so the liquid surface shows as an
	// ellipse with its slosh lean along world X. rotX leaves world X
	// untouched, so the shader's UV.x lean maps to world-x drift.
	private const float FaceTilt = 0.85f;

	// Sort-lock bias: bowl +0.05 toward the camera of its shell so the pair
	// never trades blend order frame-to-frame (Task 4 halo precedent).
	private const float BowlZBias = 0.05f;

	// See class doc: SloshSim's raw sinusoidal tilt peaks ~0.004 (invisible);
	// x40 lands the peak lean at ~0.16 of the +/-0.35 clamp - a clearly
	// asymmetric waterline across the bowl (the base surface ripple is
	// +/-0.035, so the lean dominates it) without clipping.
	private const float TiltGain = 40f;

	// Ruled fix (reviewer Minor #1): the GAINED value pushed to the shader is
	// clamped to +/-0.3 as cheap insurance - a dt hitch the sim's internal
	// clamp can't fully absorb must never hand the bowl a wild lean.
	private const float TiltPushClamp = 0.3f;

	/// <summary>Live accent, pushed in from MenuBryce._Process every frame
	/// while enabled (struct property, no allocations). Tick passes the
	/// components through as-is into each bowl's fluid material.</summary>
	public Color Accent { get; set; }

	// Shared geometry: one torus + one bowl cone across all six.
	private Mesh _torusMesh = null!;
	private Mesh _bowlMesh = null!;

	// Shared mirror-chrome pair (the rings have no per-toroidal variation):
	// _shellMat is the OPAQUE mirror core - shaded StandardMaterial3D
	// (Metallic 1 / Roughness 0.06) whose engine IBL samples MenuBryce's
	// live ReflectionProbe (Godot 4.7 feeds probes only through the
	// standard-material path). _styleMat is the inline ChromeShaderCode
	// veil (ramp + sun + accent + fresnel + dither, low alpha,
	// depth_draw_never) on a 1.03x shell node over each ring. One instance
	// of each across all six.
	private StandardMaterial3D _shellMat = null!;
	private ShaderMaterial _styleMat = null!;

	// Per-toroidal state: drift root + own fluid material (each bowl's tilt
	// uniform differs) + own SloshSim (lazily seeded on first Tick so the
	// first Step can't spike - BryceShapes.SloshSim seeding contract).
	private readonly Node3D[] _roots = new Node3D[Count];
	private readonly ShaderMaterial[] _bowlMats = new ShaderMaterial[Count];
	private readonly BryceShapes.SloshSim?[] _slosh = new BryceShapes.SloshSim?[Count];

	// Tick clock for the SloshSim dt (SloshSim itself clamps <= 0.05).
	private float _lastT;
	private bool _haveLastT;

	public override void _Ready()
	{
		// ---- Shared geometry -------------------------------------------------
		// TorusMesh lies flat in XZ (hole along +Y, MenuDecor/BryceColumns
		// precedent), MenuDemo chrome-ring segment counts.
		_torusMesh = new TorusMesh { InnerRadius = 0.5f, OuterRadius = 0.72f, Rings = 24, RingSegments = 8 };
		_bowlMesh = BryceShapes.ConeMesh(0.45f, 0.3f);

		// ---- Shared materials ------------------------------------------------
		// Mirror chrome (owner decision "Upgrade to real mirrors"): the ring
		// is an OPAQUE shaded StandardMaterial3D - Metallic 1 / Roughness
		// 0.06 - whose engine IBL samples the layer's live ReflectionProbe
		// (no Transparency, default depth write: real metal reads only with
		// nothing blending over it, and the bowl can never blend-order-swap
		// against a depth-writing opaque). The style veil (_styleMat, inline
		// ChromeShaderCode, low alpha, depth_draw_never) rides a 1.03x shell
		// node over the ring; its +0 sort bias is the root's own, and the
		// bowl's +0.05 bias keeps the bowl last in the transparent pass.
		_shellMat = new StandardMaterial3D
		{
			Metallic = 1.0f,
			Roughness = 0.06f,
			AlbedoColor = new Color(0.85f, 0.92f, 1.0f),
		};
		_styleMat = new ShaderMaterial { Shader = new Shader { Code = BryceShapes.ChromeShaderCode } };

		for (int i = 0; i < Count; i++)
		{
			var root = new Node3D { Name = $"Toroidal{i}" };
			_roots[i] = root;
			AddChild(root);

			// Shell: shared mesh + shared mirror material, centered on the
			// root, tilted toward the camera (FaceTilt). The style veil is a
			// 1.03x node over it with the same tilt; both ride the root's
			// drift, so no per-frame sync is needed.
			root.AddChild(new MeshInstance3D
			{
				Name = "Shell",
				Mesh = _torusMesh,
				MaterialOverride = _shellMat,
				Rotation = new Vector3(FaceTilt, 0f, 0f),
			});
			root.AddChild(new MeshInstance3D
			{
				Name = "StyleShell",
				Mesh = _torusMesh,
				MaterialOverride = _styleMat,
				Rotation = new Vector3(FaceTilt, 0f, 0f),
				Scale = Vector3.One * 1.03f,
			});

			// Bowl: shared cone mesh, inverted (tip down) then tilted with
			// the shell so it reads as a basin cradled in the ring; own
			// fluid material per toroidal because the tilt uniform is
			// per-sim. fillUp=0 pools the liquid at the UV.y=1 (tip) end -
			// the bottom of the inverted bowl. The +z sort bias is applied
			// on the unrotated root, so it stays a true camera-side offset.
			var bowlMat = new ShaderMaterial { Shader = new Shader { Code = BryceShapes.FluidShaderCode } };
			bowlMat.SetShaderParameter("fillUp", 0.0f);
			bowlMat.SetShaderParameter("boost", 0.0f);
			_bowlMats[i] = bowlMat;
			root.AddChild(new MeshInstance3D
			{
				Name = "Bowl",
				Mesh = _bowlMesh,
				MaterialOverride = bowlMat,
				Rotation = new Vector3(FaceTilt + Mathf.Pi, 0f, 0f), // invert + face camera
				Position = new Vector3(0f, 0f, BowlZBias),
			});
		}
	}

	/// <summary>Advance the toroidals: drift transforms, per-bowl SloshSim
	/// integration of the drift axis, and the fluid time/accent/tilt
	/// uniforms. Called every frame from MenuBryce._Process while Enabled;
	/// struct writes and uniform pushes only, no per-frame allocations.</summary>
	public void Tick(float t)
	{
		// dt for the sim from the shared clock; SloshSim.Step clamps to
		// <= 0.05 internally (review focus #4), and the first frame seeds
		// instead of stepping so there is no startup spike.
		float dt = _haveLastT ? t - _lastT : 0f;
		_lastT = t;
		_haveLastT = true;
		if (dt <= 0f) dt = 1f / 60f;

		// Mirror chrome: tint the metallic albedo (the rings' reflection
		// color) and the style veil's accent streak / fresnel rim with the
		// live accent (pass-as-is, CrystalButton precedent). Struct Color /
		// uniform writes only; materials are shared by all six rings.
		_shellMat.AlbedoColor = new Color(
			Mathf.Lerp(0.85f, Accent.R, 0.22f),
			Mathf.Lerp(0.92f, Accent.G, 0.22f),
			Mathf.Lerp(1.00f, Accent.B, 0.22f));
		_styleMat.SetShaderParameter("accent_tint", new Vector3(Accent.R, Accent.G, Accent.B));

		for (int i = 0; i < Count; i++)
		{
			float x = Mathf.Sin(t * DriftSpeed + i * DriftPhaseStep) * DriftAmp;
			float y = BaseY + Mathf.Sin(t * BobSpeed + i) * BobAmp;
			// Menu keep-out guard: RootZ=-1 already sits behind the bars'
			// back plane, so this is a no-op today - it only fires if the
			// drift constants ever move a bowl into the furniture column.
			_roots[i].Position = BryceShapes.MenuKeepOut(new Vector3(x, y, RootZ));

			// Slosh: feed the DRIFT axis (see class doc) into the verbatim
			// spring-damper; the surface leans against container acceleration.
			if (_slosh[i] == null)
			{
				_slosh[i] = new BryceShapes.SloshSim(x); // seed with the start position
			}
			else
			{
				_slosh[i]!.Step(x, dt);
			}

			// Fluid uniforms: pass-as-is accent (sRGB treated as linear,
			// CrystalButton precedent), shared clock, gained tilt.
			_bowlMats[i].SetShaderParameter("time", t);
			_bowlMats[i].SetShaderParameter("accent", new Vector3(Accent.R, Accent.G, Accent.B));
			_bowlMats[i].SetShaderParameter("tilt", Mathf.Clamp(_slosh[i]!.Tilt * TiltGain, -TiltPushClamp, TiltPushClamp));
		}
	}
}