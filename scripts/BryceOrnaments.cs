using Godot;

/// <summary>
/// BRYCE Task 4 ornaments: sixteen hue-shifted gel orbs on tilted orbits and
/// a 32-slab spiral crystal staircase, both living under the MenuBryce
/// LayerRoot so they inherit enabled-visibility.
///
/// ORBS: each orb i rides a ring of radius 3.0 + (i%3)*0.8 tilted by rotZ
/// of i*0.4 rad, at speed 0.25 + i*0.05 and phase i*0.9 (brief). Every orb
/// is the same three-piece stack: a gel sphere (r=0.3, unshaded alpha 0.75
/// after the chrome treatment pass - was 0.9, which buried the core), a
/// real-mirror chrome core (r=0.19 - enlarged from 0.12, which never read;
/// OPAQUE shaded StandardMaterial3D Metallic 1 / Roughness 0.06 whose
/// engine IBL samples MenuBryce's live ReflectionProbe, so it renders in
/// the opaque pass and shows through the gel), and a 1.4
/// halo quad carrying the shared radial-glow texture. The gel/halo colors
/// are the live MenuBryce Accent hue-rotated by i*0.13 per orb via
/// Color.ToHsv/FromHsv - full-strength accent value/saturation, so the
/// orbs read saturated rather than pastel under Filmic (review focus #3);
/// unshaded-mode EMISSION is ignored (BryceColumns round-3 probe), so the
/// saturation rides the albedo itself. The halo sits +0.05 toward the
/// camera of its gel so the transparent sort distance is unambiguous
/// frame-to-frame (halo always blends over gel), and BOTH gel and halo
/// carry DepthDrawMode.Disabled (sort-lock, review focus #2): with the
/// water OPAQUE, halos over water can never swap blend order. A near-camera
/// fade (HaloFadeNear/HaloFadeFar) ramps halo alpha to zero as a ring
/// sweeps within ~3 units of the camera, so the 1.4-unit quad can never
/// present as a blob in the owner's face; the far-field look is untouched.
///
/// STAIRCASE: 32 quartz slabs (BryceShapes.QuartzMesh(0.35, 0.5)) spiral
/// up at angle i*0.55, radius 2.2, y = -1.8 + i*0.16, yaw = angle; the
/// whole group spins 0.05 rad/s and each slab bobs sin(t*1.2 + i*0.3)*0.06
/// around its stored base y (brief). One shared Mesh + one shared fluid
/// Material (fillUp=1, low boost) across all 32 slabs - the fluid's own
/// meniscus/sparkle/flow shading plus the ordered-dither-free accent fill
/// keeps the slabs reading as disjointed faceted crystals, not a blob,
/// because the spiral gaps (0.55 rad at r=2.2 ~= 1.2 units between slab
/// centers vs 0.7 slab width) stay open at every height.
///
/// CHROME BALLS (chrome treatment pass, front 3): seven free-floating
/// real-mirror spheres (r 0.25-0.5, one shared unit-sphere mesh scaled per
/// instance; the SAME shared mirror material as the orb cores, plus a 1.04x
/// inline ChromeShaderCode style-shell node per ball) drifting and
/// bobbing in the scene's empty zones - right half of the screen, above the
/// tunnel mouth, flanking the right statue. Every position passes through
/// BryceShapes.MenuKeepOut in Tick, so no ball can ever cover the menu bars
/// or the footer crystals (owner rule).
///
/// Perf (60fps constraint): all meshes shared across the family, all
/// orbit/spiral parameters precomputed once in _Ready, and Tick only
/// writes struct transforms + material colors/uniforms - zero per-frame
/// heap allocations.
/// </summary>
public partial class BryceOrnaments : Node3D
{
	private const int OrbCount = 16;
	private const int SlabCount = 32;

	// Brief motion constants (orbs): radius 3.0 + (i%3)*0.8, speed
	// 0.25 + i*0.05, phase i*0.9, tilt rotZ of i*0.4 rad.
	private const float OrbRadiusBase = 3.0f;
	private const float OrbRadiusStep = 0.8f;
	private const float OrbSpeedBase = 0.25f;
	private const float OrbSpeedStep = 0.05f;
	private const float OrbPhaseStep = 0.9f;
	private const float OrbTiltStep = 0.4f;

	// Brief material constants: gel alpha 0.9, hue shift i*0.13, halo
	// alpha (soft bloom, not a solid card), staircase spin/bob.
	// Chrome treatment pass (owner feedback "I don't see the chrome"): gel
	// alpha dropped 0.9 -> 0.75 so the enlarged chrome core actually reads
	// through the shell, and the core material is the shared fake-chrome
	// env shader (BryceShapes.ChromeShaderCode) instead of flat white.
	private const float GelAlpha = 0.75f;
	private const float OrbHueStep = 0.13f;
	private const float HaloAlpha = 0.55f;

	// Near-camera halo fade (white-card artifact review): the rings sweep to
	// z +4.6 against a camera at z 7.7-9.4, so an orb can pass within ~3
	// units and its 1.4-unit halo quad would present as a big soft blob in
	// the owner's face. Halo alpha ramps to zero inside [HaloFadeNear,
	// HaloFadeFar] and stays at full HaloAlpha past HaloFadeFar - the
	// far-field halo look (part of the excess) is untouched. Struct math
	// only; camera cached once in _Ready.
	private const float HaloFadeNear = 3.0f;
	private const float HaloFadeFar = 5.0f;
	private Camera3D? _cam;
	private const float StairSpin = 0.05f;    // rad/s around Y
	private const float BobSpeed = 1.2f;
	private const float BobAmp = 0.06f;
	private const float BobPhase = 0.3f;

	// Brief staircase constants: radius 2.2, angle step 0.55, y = -1.8 + i*0.16.
	private const float StairRadius = 2.2f;
	private const float StairAngleStep = 0.55f;
	private const float StairBaseY = -1.8f;
	private const float StairRiseStep = 0.16f;

	// Chrome treatment pass, front 3: free-floating chrome balls - the
	// "where is the chrome" answer in your face. Seven unit-sphere instances
	// (shared mesh, scaled per ball, one shared chrome material with the orb
	// cores) drifting/bobbing in the scene's empty zones: the right half
	// (clear of the bars' x <= 0.9 keep-out column), above the tunnel mouth,
	// and flanking the right statue. Every position runs through
	// BryceShapes.MenuKeepOut in Tick, so even a drifted ball can never
	// cover the bars or the footer crystals.
	private const int BallCount = 7;
	private const float BallDriftAmp = 0.35f;   // x drift, world units
	private const float BallDriftSpeed = 0.22f; // rad/s
	private const float BallBobAmp = 0.22f;     // y bob, world units
	private const float BallBobSpeed = 0.45f;   // rad/s
	private static readonly Vector3[] BallBase =
	{
		new(2.4f, 2.6f, 1.2f),    // right half, high - the headline ball
		new(4.0f, 1.4f, 0.8f),    // right half, mid
		new(5.3f, 2.9f, 0.2f),    // far right, above the statue's head line
		new(3.4f, -0.4f, 1.6f),   // right half, level with the toroidals
		new(4.8f, -1.6f, 1.2f),   // right of the footer keep-out (x > 4)
		new(1.8f, 3.6f, 0.6f),    // above the tunnel mouth, right of the bars
		new(2.6f, 4.6f, -3.0f),   // high above the tunnel, deep backdrop
	};
	private static readonly float[] BallRadius = { 0.5f, 0.35f, 0.28f, 0.3f, 0.42f, 0.25f, 0.4f };

	/// <summary>Live accent, pushed in from MenuBryce._Process every frame
	/// while enabled (struct property, no allocations). Tick hue-rotates it
	/// per orb and writes the shared fluid accent uniform.</summary>
	public Color Accent { get; set; }

	// Shared geometry: one mesh per family (60fps constraint).
	private Mesh _gelMesh = null!;          // sphere r=0.3, all 16 orbs
	private Mesh _coreMesh = null!;         // sphere r=0.19, all 16 orbs (+ chrome balls' template)
	private Mesh _haloMesh = null!;         // 1.4 quad, all 16 orbs
	private ArrayMesh _quartzMesh = null!;  // BryceShapes.QuartzMesh(0.35, 0.5), all 32 slabs
	private Mesh _ballMesh = null!;         // unit sphere r=1, all chrome balls (scaled per instance)

	// Shared materials: the mirror-chrome pair (owner decision "Upgrade to
	// real mirrors"). _mirrorMat is the OPAQUE core every chrome family
	// shares: a shaded StandardMaterial3D (Metallic 1 / Roughness 0.06)
	// whose engine IBL samples MenuBryce's live ReflectionProbe - Godot 4.7
	// feeds probes ONLY through the standard-material path (reflection_
	// process), so the real reflection rides here. _shellMat is the inline
	// ChromeShaderCode style veil (painted ramp + sun + accent streak +
	// fresnel rim + dither at low alpha) blended over the mirror; it
	// carries no sampler (a custom ShaderMaterial cannot see the probe -
	// see BryceShapes.ChromeShaderCode doc). One instance of each covers
	// cores AND free balls AND (via BryceToroidal's own pair) the rings.
	private StandardMaterial3D _mirrorMat = null!;
	private ShaderMaterial _shellMat = null!;
	private ShaderMaterial _fluidMat = null!;

	// Per-orb state: root holder + precomputed orbit parameters + the
	// per-orb gel/halo materials (each orb's hue shift differs).
	private readonly Node3D[] _orbRoots = new Node3D[OrbCount];
	private readonly float[] _orbRadius = new float[OrbCount];
	private readonly float[] _orbSpeed = new float[OrbCount];
	private readonly float[] _orbPhase = new float[OrbCount];
	private readonly Basis[] _orbTilt = new Basis[OrbCount];
	private readonly StandardMaterial3D[] _gelMats = new StandardMaterial3D[OrbCount];
	private readonly StandardMaterial3D[] _haloMats = new StandardMaterial3D[OrbCount];

	// Per-slab state: the spinning group root, the slab instances and their
	// precomputed base positions (bob is a slab-local y offset).
	private Node3D _stairRoot = null!;
	private readonly MeshInstance3D[] _slabs = new MeshInstance3D[SlabCount];
	private readonly Vector3[] _slabBase = new Vector3[SlabCount];

	// Per-ball state: the drifting instance (shared mesh, per-instance scale
	// = BallRadius) and its drift phase (index-derived, precomputed). The
	// mirror-chrome upgrade added a style-shell node per ball (same mesh at
	// 1.04x, ChromeShaderCode veil over the mirror core); both share the
	// guarded position, written together in Tick.
	private readonly MeshInstance3D[] _balls = new MeshInstance3D[BallCount];
	private readonly MeshInstance3D[] _ballShells = new MeshInstance3D[BallCount];
	private readonly float[] _ballPhase = new float[BallCount];

	// Glow texture cached once (MenuTiles3D pattern) - never per-node.
	private static ImageTexture? _glowTex;

	public override void _Ready()
	{
		_glowTex ??= MenuWorld.MakeGlowTexture();

		// Near-camera halo fade reference: the scene camera, cached once
		// (MenuBryce._cam pattern). Null-safe in Tick.
		_cam = GetViewport().GetCamera3D();

		// ---- Shared geometry -------------------------------------------------
		_gelMesh = new SphereMesh { Radius = 0.3f, Height = 0.6f, RadialSegments = 24 };
		// Chrome treatment pass: core radius 0.12 -> 0.19 (the r=0.12 ball
		// inside alpha-0.9 gel was invisible - "I don't see the chrome");
		// 16 radial segments keep the env-reflection highlights smooth.
		_coreMesh = new SphereMesh { Radius = 0.19f, Height = 0.38f, RadialSegments = 16 };
		_haloMesh = new QuadMesh { Size = new Vector2(1.4f, 1.4f) }; // faces +Z (camera side)
		_quartzMesh = BryceShapes.QuartzMesh(0.35f, 0.5f);
		// Chrome balls: ONE unit sphere for the whole family, scaled per
		// instance (BallRadius) - shared mesh, 60fps constraint.
		_ballMesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 24 };

		// ---- Shared materials ------------------------------------------------
		// Mirror chrome (owner decision "Upgrade to real mirrors"): the
		// opaque core is a shaded StandardMaterial3D - Metallic 1 / Roughness
		// 0.06 polished metal whose engine IBL samples MenuBryce's live
		// ReflectionProbe cubemap (Godot 4.7 feeds probes only through the
		// standard-material path). The AlbedoColor tints the metal and rides
		// the live accent from Tick (metallic reflection = albedo * env).
		_mirrorMat = new StandardMaterial3D
		{
			Metallic = 1.0f,
			Roughness = 0.06f,
			AlbedoColor = new Color(0.85f, 0.92f, 1.0f),
		};
		// Style veil over every mirror core: the inline ChromeShaderCode
		// (painted ramp + sun glint + accent streak + fresnel rim + dither,
		// low alpha, depth_draw_never). One instance covers cores AND free
		// balls (no per-orb hue needed; the accent push retints all at
		// once). The orb cores keep no veil - at r=0.19 under the gel the
		// shell would only muddy the gel's read; balls and toroidals wear it.
		_shellMat = new ShaderMaterial { Shader = new Shader { Code = BryceShapes.ChromeShaderCode } };
		// Crystal fill: the CrystalButton fluid shader, one shared material
		// for all 32 slabs. fillUp=1 pools at the UV base; boost stays low
		// (brief) - the slabs are ambient garnish, not hover-reactive.
		_fluidMat = new ShaderMaterial { Shader = new Shader { Code = BryceShapes.FluidShaderCode } };
		_fluidMat.SetShaderParameter("fillUp", 1.0f);
		_fluidMat.SetShaderParameter("boost", 0.1f);

		// ---- Orbs ------------------------------------------------------------
		for (int i = 0; i < OrbCount; i++)
		{
			// Precomputed orbit parameters (brief formulas, verbatim).
			_orbRadius[i] = OrbRadiusBase + (i % 3) * OrbRadiusStep;
			_orbSpeed[i] = OrbSpeedBase + i * OrbSpeedStep;
			_orbPhase[i] = i * OrbPhaseStep;
			// Tilt ring: the orbit circle starts in the XZ plane (horizontal);
			// rotZ of i*0.4 rad tips each ring to its own gyroscopic lean.
			_orbTilt[i] = new Basis(new Vector3(0f, 0f, 1f), i * OrbTiltStep);

			var root = new Node3D { Name = $"Orb{i}" };
			_orbRoots[i] = root;
			AddChild(root);

			// Gel shell: unshaded alpha 0.9, depth-write OFF (sort-lock,
			// review focus #2). Per-orb material because the hue shift is
			// per-orb; the mesh is shared.
			var gelMat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
			};
			_gelMats[i] = gelMat;
			root.AddChild(new MeshInstance3D
			{
				Name = "Gel",
				Mesh = _gelMesh,
				MaterialOverride = gelMat,
			});

			// Chrome core: opaque mirror (shared mesh + shared StandardMaterial3D
			// mirror material), centered in gel. The engine IBL on the metallic
			// surface is what actually shows the ReflectionProbe's cubemap.
			root.AddChild(new MeshInstance3D
			{
				Name = "Core",
				Mesh = _coreMesh,
				MaterialOverride = _mirrorMat,
			});

			// Halo: shared glow-textured quad, DepthDrawMode.Disabled
			// (sort-lock). +0.05 z bias toward the camera pins the halo's
			// transparent sort distance ahead of its own gel so the pair
			// can never trade blend order frame-to-frame.
			var haloMat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
				AlbedoTexture = _glowTex,
			};
			_haloMats[i] = haloMat;
			root.AddChild(new MeshInstance3D
			{
				Name = "Halo",
				Mesh = _haloMesh,
				MaterialOverride = haloMat,
				Position = new Vector3(0f, 0f, 0.05f),
			});
		}

		// ---- Spiral crystal staircase ----------------------------------------
		_stairRoot = new Node3D { Name = "Staircase" };
		AddChild(_stairRoot);
		for (int i = 0; i < SlabCount; i++)
		{
			float angle = i * StairAngleStep;
			var basePos = new Vector3(
				Mathf.Cos(angle) * StairRadius,
				StairBaseY + i * StairRiseStep,
				Mathf.Sin(angle) * StairRadius);
			_slabBase[i] = basePos;
			var slab = new MeshInstance3D
			{
				Name = $"Slab{i}",
				Mesh = _quartzMesh,
				MaterialOverride = _fluidMat,
				Position = basePos,
				Rotation = new Vector3(0f, angle, 0f), // yaw = angle (brief)
			};
			_slabs[i] = slab;
			_stairRoot.AddChild(slab);
		}

		// ---- Free-floating chrome balls (chrome treatment pass, front 3) ----
		// One shared unit-sphere mesh; per-ball scale carries the radius,
		// per-ball phase spreads the drift. Mirror-chrome upgrade: each ball
		// is now a pair - the opaque mirror core (StandardMaterial3D, engine
		// IBL shows the live probe) + a 1.04x style-shell node (inline
		// ChromeShaderCode veil: ramp + sun + accent + fresnel + dither at
		// low alpha, depth_draw_never). The shell is the only transparent
		// chrome surface on a ball, so no sort tie exists; it follows the
		// core's guarded position every Tick.
		for (int i = 0; i < BallCount; i++)
		{
			_ballPhase[i] = i * 1.7f;
			var ball = new MeshInstance3D
			{
				Name = $"ChromeBall{i}",
				Mesh = _ballMesh,
				MaterialOverride = _mirrorMat,
				Position = BallBase[i],
				Scale = Vector3.One * BallRadius[i],
			};
			_balls[i] = ball;
			AddChild(ball);

			var shell = new MeshInstance3D
			{
				Name = $"ChromeBallShell{i}",
				Mesh = _ballMesh,
				MaterialOverride = _shellMat,
				Position = BallBase[i],
				Scale = Vector3.One * (BallRadius[i] * 1.04f),
			};
			_ballShells[i] = shell;
			AddChild(shell);
		}
	}

	/// <summary>Advance the ornaments: orb positions on their tilted rings,
	/// per-orb hue-shifted gel/halo colors from the live accent, the fluid
	/// time/accent uniforms and the staircase spin + per-slab bob. Called
	/// every frame from MenuBryce._Process while Enabled; struct writes and
	/// uniform pushes only, no per-frame allocations.</summary>
	public void Tick(float t)
	{
		// Shared fluid material: time + accent (pass-as-is ruling, sRGB
		// components treated as linear per CrystalButton precedent).
		_fluidMat.SetShaderParameter("time", t);
		_fluidMat.SetShaderParameter("accent", new Vector3(Accent.R, Accent.G, Accent.B));

		// Mirror chrome (cores + free balls + shells share the pair): tint
		// the metallic albedo (the mirror's reflection color) and the shell
		// veil's accent streak / fresnel rim once per frame. Struct Color /
		// uniform writes only - no per-frame allocations.
		_mirrorMat.AlbedoColor = new Color(
			Mathf.Lerp(0.85f, Accent.R, 0.22f),
			Mathf.Lerp(0.92f, Accent.G, 0.22f),
			Mathf.Lerp(1.00f, Accent.B, 0.22f));
		_shellMat.SetShaderParameter("accent_tint", new Vector3(Accent.R, Accent.G, Accent.B));

		// Orbs: one HSV decomposition of the accent, then a hue rotate per
		// orb (i*0.13). Full s/v kept from the accent - the gel albedo IS
		// the accent hue at full strength, so nothing washes toward pastel
		// under Filmic (review focus #3).
		Accent.ToHsv(out float h, out float s, out float v);
		// Camera position for the near-camera halo fade, read once per frame
		// (struct property, no alloc). Missing camera = no fade (full alpha).
		bool fadeHalo = _cam != null;
		Vector3 camPos = fadeHalo ? _cam!.GlobalPosition : Vector3.Zero;
		for (int i = 0; i < OrbCount; i++)
		{
			float a = _orbPhase[i] + _orbSpeed[i] * t;
			// Menu keep-out (owner rule): orbits sweep z +/-4.6 through the
			// bars' world column; anything in front of the bar plane there is
			// pushed behind it, so the bars stay legible by depth occlusion
			// while the orbit keeps its full radius elsewhere. Struct math,
			// no allocations.
			_orbRoots[i].Position = BryceShapes.MenuKeepOut(_orbTilt[i] *
				new Vector3(Mathf.Cos(a) * _orbRadius[i], 0f, Mathf.Sin(a) * _orbRadius[i]));

			Color shifted = Color.FromHsv(Mathf.PosMod(h + i * OrbHueStep, 1f), s, v);
			_gelMats[i].AlbedoColor = new Color(shifted.R, shifted.G, shifted.B, GelAlpha);
			// Halo alpha ramps down as the orb sweeps toward the camera
			// (see HaloFadeNear/Far): the glow vanishes before the quad can
			// present as a near-camera blob; past HaloFadeFar it is the full
			// HaloAlpha, so the far-field look never changes.
			float haloA = HaloAlpha;
			if (fadeHalo)
			{
				float d = _orbRoots[i].Position.DistanceTo(camPos);
				haloA *= Mathf.Clamp((d - HaloFadeNear) / (HaloFadeFar - HaloFadeNear), 0f, 1f);
			}
			_haloMats[i].AlbedoColor = new Color(shifted.R, shifted.G, shifted.B, haloA);
		}

		// Staircase: group spin about Y + per-slab bob around the stored
		// base y (slab-local offset, brief). Slab positions are clamped in
		// WORLD space (the spinning root rotates them): the spiral ring
		// reaches z +/-2.2, so front slabs crossing the bars' column get
		// pushed behind the bar plane via the root's affine inverse. Struct
		// math only - Basis/Transform ops, no per-frame allocations.
		_stairRoot.Rotation = new Vector3(0f, StairSpin * t, 0f);
		// Local Transform (not GlobalTransform: that propagates on tree
		// notification and can read stale mid-frame). The ancestor chain
		// (MenuWorld/MenuBryce/LayerRoot/BryceOrnaments) is all identity at
		// the origin, so local == world here.
		Transform3D stairXform = _stairRoot.Transform;
		for (int i = 0; i < SlabCount; i++)
		{
			Vector3 p = _slabBase[i];
			Vector3 world = stairXform * new Vector3(
				p.X,
				p.Y + Mathf.Sin(t * BobSpeed + i * BobPhase) * BobAmp,
				p.Z);
			_slabs[i].Position = stairXform.AffineInverse() * BryceShapes.MenuKeepOut(world);
		}

		// Chrome balls: slow x drift + y bob around each stored base, then
		// the MenuKeepOut guard (owner rule) - a drifted ball inside the
		// bars' or footer's screen column is pushed behind that furniture's
		// back plane, never in front of it. The style-shell node follows the
		// same guarded position (one struct write each, no allocations).
		for (int i = 0; i < BallCount; i++)
		{
			Vector3 b = BallBase[i];
			float ph = _ballPhase[i];
			Vector3 p = BryceShapes.MenuKeepOut(new Vector3(
				b.X + Mathf.Sin(t * BallDriftSpeed + ph) * BallDriftAmp,
				b.Y + Mathf.Sin(t * BallBobSpeed + ph * 1.7f) * BallBobAmp,
				b.Z));
			_balls[i].Position = p;
			_ballShells[i].Position = p;
		}
	}
}