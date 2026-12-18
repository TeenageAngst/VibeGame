using System.Collections.Generic;
using Godot;

/// <summary>
/// BRYCE meta family ("make some shapes out of the shapes - like the gear
/// for settings does"): composite constructs, each assembled from shared
/// primitives into one bigger recognizable figure, in the spirit of the
/// settings decor gear (MenuDecor.BuildSettingsDecor: chrome torus rim +
/// radially-placed box teeth + accent sphere hub, spinning face-on).
///
/// THE GRAND GEAR (the anchor, owner's named motif): a BIG face-on gear -
/// TorusMesh ring + 14 radially-placed BoxMesh teeth (computed placement,
/// ONE shared tooth mesh per module) + floating accent-gel hub sphere -
/// rotating slowly about its axis in the empty left field. A smaller gear
/// (same ring+teeth recipe, 9 teeth, module-matched pitch) meshes against
/// its LEFT flank - the right side is the bar/crystal column - and
/// counter-rotates at the exact ratio -N1/N2 with an interleave phase
/// computed once in _Ready so the teeth mesh instead of clipping: the
/// maximalist pair. Mirror-chrome treatment (opaque StandardMaterial3D
/// metallic core - the engine IBL samples MenuBryce's live ReflectionProbe -
/// plus the shared ChromeShaderCode style veil on both rings).
///
/// GEODESIC NODE-SPHERE: an icosahedron lattice - 12 vertices, 30 edges as a
/// Lines mesh (BryceGrids' AddSurfaceFromArrays primitive-lines technique,
/// 1px, accent glow shader) with a small mirror-chrome sphere at every
/// vertex - a molecule/constellation figure tumbling lazily on two axes.
///
/// PRISM STARBURST: a flat sun figure - 12 flat-shaded hex cone rays
/// (BryceShapes.ConeMesh) radiating from a mirror hub sphere with an accent
/// gel core, facing the camera, slow spin - parked BEHIND the grand gear so
/// its rays and a glow corona read around the gear silhouette (one composed
/// machine skyline in the left field, never a blob).
///
/// Placement / keep-out (owner rule: never occlude the menu furniture):
/// every construct's root position runs through BryceShapes.MenuKeepOut
/// EVERY frame (Tick), AND each placement sits behind the bars' back plane
/// (z <= -4.6; bar faces start at z >= -0.25, BarKeepZ = -0.6) so the guard
/// is a no-op by construction margin - the same depth-occlusion mechanism
/// the toroidals and statues use. Where a construct's silhouette crosses the
/// bar column on screen the BARS occlude it (bars are in front), keeping the
/// furniture legible by depth, not luck.
///
/// Perf (60fps constraint): one shared mesh per primitive role (tooth box
/// per gear module, hub sphere, node sphere, ray cone, ring torus per gear),
/// materials shared per family, every tooth/vertex/ray transform precomputed
/// in _Ready; Tick writes four root rotations + four guarded positions +
/// uniform pushes only - zero per-frame heap allocations. Accent flows in
/// from MenuBryce (hubs/corona/lines/mirror tint from it every frame).
/// </summary>
public partial class BryceMeta : Node3D
{
	// ---- Grand gear pair ------------------------------------------------------
	// Big gear: settings-gear proportions x1.15 - torus (1.05, 1.70), 13 box
	// teeth (0.30, 0.55, 0.30) at radius 1.78 (long axis radial, rotZ =
	// angle - 90deg, MenuDecor precedent), floating accent hub r 0.55 in the
	// hole. Tip radius 2.06: sized against the MEASURED capture projection
	// (the first cut at tip 2.43 / y 4.35 rendered with the top teeth off the
	// screen edge and the hub buried behind the NEW GAME bar) - at y 3.9 the
	// whole tooth circle clears the top edge while the ring's lower arc ducks
	// behind the bar stack (depth layering, toroidal precedent).
	private const int BigTeeth = 13;
	private const float BigToothRadius = 1.78f;
	private const float BigSpin = 0.22f; // rad/s about the gear axis
	// Small gear: x0.72 of the big recipe, 9 teeth. Tooth-pitch arc lengths
	// match (2pi*1.78/13 = 0.860 vs 2pi*1.26/9 = 0.879, ~2% - reads as meshed
	// at menu distance), so the counter-rotation ratio is -N1/N2. Meshed on
	// the BIG gear's LEFT (phi = pi): the right side is the bar/crystal
	// column, the left strip over the water is the only calm window.
	private const int SmallTeeth = 9;
	private const float SmallToothRadius = 1.26f;
	private const float MeshAngle = Mathf.Pi; // rad, big->small direction, gear plane
	// The mesh window, from real-gear clearance rules: a tooth tip must clear
	// the OTHER gear's root circle (here the ring outer) while reaching into
	// its tooth band. tip1+root2 = 2.055+1.18 = 3.235 and tip2+root1 =
	// 1.46+1.70 = 3.16 bound it below; tip1+tip2 = 3.515 above (teeth meeting
	// tip-to-tip). 3.32 sits inside: big tip lands 1.265 from the small
	// center (0.085 clear of its 1.18 root, 0.205 deep in its 1.06..1.46 tooth
	// band), small tip 1.86 from the big center (0.16 clear of its 1.70 root,
	// 0.355 deep in its band) - the teeth visibly interleave across the mesh
	// zone, and the phase invariant puts each tooth in the other's gap at
	// every crossing instant so nothing ever clips. (3.42 read as parked side
	// by side; 3.15 drove the tips through the ring tori.)
	private const float MeshDistance = 3.32f;

	// ---- Geodesic node-sphere ---------------------------------------------------
	private const float NodeRadius = 1.15f;
	private const float NodeSize = 0.085f; // chrome sphere at each vertex
	private const float NodeTumbleX = 0.13f; // rad/s lazy tumble
	private const float NodeTumbleY = 0.21f;

	// ---- Prism starburst ---------------------------------------------------------
	private const int RayCount = 12;
	private const float RayInner = 0.8f;  // rays span [RayInner, RayInner+RayLen]
	private const float RayLen = 1.5f;    // tip 2.3: clears the screen top at the
	                                     // gear's height (measured, see GearBigPos)
	private const float BurstSpin = 0.12f; // rad/s

	// ---- Placements (class doc: all behind the bars' back plane) ------------------
	private static readonly Vector3 GearBigPos = new(-6.05f, 3.9f, -4.6f);
	private static readonly Vector3 GearSmallPos = new(
		GearBigPos.X + Mathf.Cos(MeshAngle) * MeshDistance,
		GearBigPos.Y + Mathf.Sin(MeshAngle) * MeshDistance,
		GearBigPos.Z);
	private static readonly Vector3 NodePos = new(0.7f, 5.1f, -6.2f);
	private static readonly Vector3 BurstPos = new(GearBigPos.X, GearBigPos.Y, -9.0f);

	/// <summary>Live accent, pushed in from MenuBryce._Process every frame
	/// while enabled. Tick tints the gel hubs, corona, line glow and the
	/// mirror albedo from it - struct writes only.</summary>
	public Color Accent { get; set; }

	// Roots (guarded every frame) and spin nodes (the only rotating parts).
	private Node3D _gearBigRoot = null!;
	private Node3D _gearSmallRoot = null!;
	private Node3D _gearBigSpin = null!;
	private Node3D _gearSmallSpin = null!;
	private Node3D _nodeRoot = null!;
	private Node3D _burstRoot = null!;

	// Meshing constants computed once in _Ready (see Tick).
	private float _meshRatio; // N1/N2; small spin = -big spin * ratio + phase
	private float _meshPhase;

	// Shared geometry (one mesh per primitive role).
	private Mesh _hubMesh = null!;   // unit sphere, scaled per hub (gears + burst)
	private Mesh _nodeMesh = null!;  // unit sphere, scaled per vertex node

	// Shared materials (one instance per family role).
	private StandardMaterial3D _mirrorMat = null!; // opaque mirror core, all chrome
	private StandardMaterial3D _gelMat = null!;    // accent gel hubs (unshaded alpha)
	private StandardMaterial3D _haloMat = null!;   // starburst corona glow quad
	private ShaderMaterial _shellMat = null!;      // ChromeShaderCode style veil
	private ShaderMaterial _lineMat = null!;       // node-sphere edge glow

	public override void _Ready()
	{
		// ---- Shared geometry -------------------------------------------------
		// Ring tori: one per gear module (the gears differ in size); a torus
		// lies flat in XZ (hole along +Y, MenuDemo.cs:1073 precedent), rotX 90
		// inside the spin node faces it at the camera (MenuDecor gear).
		var bigRing = new TorusMesh { InnerRadius = 1.05f, OuterRadius = 1.70f, Rings = 40, RingSegments = 10 };
		var smallRing = new TorusMesh { InnerRadius = 0.72f, OuterRadius = 1.18f, Rings = 28, RingSegments = 8 };
		// ONE shared tooth mesh per gear module: every tooth of a gear is an
		// instance of the same BoxMesh, placed radially once in _Ready.
		var bigTooth = new BoxMesh { Size = new Vector3(0.30f, 0.55f, 0.30f) };
		var smallTooth = new BoxMesh { Size = new Vector3(0.22f, 0.40f, 0.22f) };
		_hubMesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 16 };
		_nodeMesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 10, Rings = 8 };
		var rayMesh = BryceShapes.ConeMesh(0.15f, RayLen); // flat-shaded hex prism ray

		// ---- Shared materials ----------------------------------------------------
		// Mirror chrome: same recipe as the orb cores / chrome balls / toroidal
		// shells - opaque shaded StandardMaterial3D whose engine IBL samples
		// MenuBryce's live ReflectionProbe; albedo rides the accent from Tick.
		_mirrorMat = new StandardMaterial3D
		{
			Metallic = 1.0f,
			Roughness = 0.06f,
			AlbedoColor = new Color(0.85f, 0.92f, 1.0f),
		};
		// Style veil over the two ring silhouettes only (the shapes that sell
		// chrome at a glance); teeth/rays/nodes stay mirror-only so the small
		// parts keep hard metal edges.
		_shellMat = new ShaderMaterial { Shader = new Shader { Code = BryceShapes.ChromeShaderCode } };
		// Accent gel hubs: unshaded alpha, depth-draw disabled (orb gel
		// sort-lock precedent), albedo tinted from the accent every Tick.
		_gelMat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
		};
		// Corona: shared radial-glow quad, accent-tinted, behind the hub.
		_haloMat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
			AlbedoTexture = MenuWorld.MakeGlowTexture(),
		};
		_lineMat = new ShaderMaterial { Shader = new Shader { Code = NodeLineShaderCode } };

		// ---- Grand gear pair ------------------------------------------------------
		_gearBigSpin = BuildGear("GearBig", GearBigPos, out _gearBigRoot,
			bigRing, bigTooth, BigTeeth, BigToothRadius, 0.55f);
		_gearSmallSpin = BuildGear("GearSmall", GearSmallPos, out _gearSmallRoot,
			smallRing, smallTooth, SmallTeeth, SmallToothRadius, 0.38f);
		// Meshing: exact counter-rotation ratio + interleave phase. With the
		// big gear's tooth k at angle spin + k*2pi/N1 and the small's tooth j
		// at spin2 + j*2pi/N2, mesh holds for all t iff N1*spin1 + N2*spin2
		// stays constant; solving the initial condition (a big tooth on the
		// MeshAngle direction meets a small tooth GAP facing back) gives
		// phase = MeshAngle*(1+N1/N2) + pi - pi/N2, wrapped into one pitch.
		_meshRatio = (float)BigTeeth / SmallTeeth;
		_meshPhase = Mathf.PosMod(
			MeshAngle * (1f + _meshRatio) + Mathf.Pi - Mathf.Pi / SmallTeeth,
			Mathf.Tau / SmallTeeth);

		// ---- Geodesic node-sphere --------------------------------------------------
		_nodeRoot = new Node3D { Name = "NodeSphere", Position = NodePos };
		AddChild(_nodeRoot);
		var nodeSpin = new Node3D { Name = "Spin" };
		_nodeRoot.AddChild(nodeSpin);
		_nodeSpinHolder = nodeSpin;
		// Canonical icosahedron vertices: (0, +/-1, +/-t), (+/-1, +/-t, 0),
		// (+/-t, 0, +/-1) with t the golden ratio; normalized to NodeRadius.
		float g = (1f + Mathf.Sqrt(5f)) / 2f;
		var raw = new Vector3[12];
		int vi = 0;
		foreach (var s in new[]
		{
			new Vector3(0f, 1f, g), new Vector3(0f, 1f, -g),
			new Vector3(0f, -1f, g), new Vector3(0f, -1f, -g),
			new Vector3(1f, g, 0f), new Vector3(-1f, g, 0f),
			new Vector3(1f, -g, 0f), new Vector3(-1f, -g, 0f),
			new Vector3(g, 0f, 1f), new Vector3(-g, 0f, 1f),
			new Vector3(g, 0f, -1f), new Vector3(-g, 0f, -1f),
		})
		{
			raw[vi++] = s.Normalized() * NodeRadius;
		}
		// Edges: the 30 vertex pairs at the icosahedron edge length. In the
		// raw golden-ratio coords that length is exactly 2; normalization
		// scales every distance by NodeRadius / |(0,1,t)|.
		float scale = NodeRadius / new Vector3(0f, 1f, g).Length();
		float edge = 2f * scale;
		var lineVerts = new List<Vector3>(60);
		for (int i = 0; i < 12; i++)
		{
			for (int j = i + 1; j < 12; j++)
			{
				if (Mathf.Abs(raw[i].DistanceTo(raw[j]) - edge) < 1e-3f)
				{
					lineVerts.Add(raw[i]);
					lineVerts.Add(raw[j]);
				}
			}
		}
		var lattice = new ArrayMesh();
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = lineVerts.ToArray();
		lattice.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
		nodeSpin.AddChild(new MeshInstance3D
		{
			Name = "Lattice",
			Mesh = lattice,
			MaterialOverride = _lineMat,
		});
		// Chrome sphere at every vertex (shared mesh, per-instance scale).
		for (int i = 0; i < 12; i++)
		{
			nodeSpin.AddChild(new MeshInstance3D
			{
				Name = $"Node{i}",
				Mesh = _nodeMesh,
				MaterialOverride = _mirrorMat,
				Position = raw[i],
				Scale = Vector3.One * NodeSize,
			});
		}

		// ---- Prism starburst ---------------------------------------------------------
		_burstRoot = new Node3D { Name = "Starburst", Position = BurstPos };
		AddChild(_burstRoot);
		var burstSpin = new Node3D { Name = "Spin" };
		_burstRoot.AddChild(burstSpin);
		_burstSpinHolder = burstSpin;
		// Corona first (furthest from the camera inside the figure: the glow
		// radiates from BEHIND the hub, so halo and hub never share a sort
		// distance - orb halo z-bias precedent inverted for a backdrop).
		burstSpin.AddChild(new MeshInstance3D
		{
			Name = "Corona",
			Mesh = new QuadMesh { Size = new Vector2(4.6f, 4.6f) },
			MaterialOverride = _haloMat,
			Position = new Vector3(0f, 0f, -0.2f),
		});
		for (int i = 0; i < RayCount; i++)
		{
			float a = i * Mathf.Tau / RayCount;
			// Cone apex +Y (BryceShapes.ConeMesh); rotZ a-90deg lays the ray
			// radially in the XY plane (MenuDecor tooth precedent).
			burstSpin.AddChild(new MeshInstance3D
			{
				Name = $"Ray{i}",
				Mesh = rayMesh,
				MaterialOverride = _mirrorMat,
				Position = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * (RayInner + RayLen * 0.5f),
				Rotation = new Vector3(0f, 0f, a - Mathf.Pi / 2f),
			});
		}
		// Mirror hub + accent gel core floating just in front of it.
		burstSpin.AddChild(new MeshInstance3D
		{
			Name = "Hub",
			Mesh = _hubMesh,
			MaterialOverride = _mirrorMat,
			Scale = Vector3.One * 0.55f,
		});
		burstSpin.AddChild(new MeshInstance3D
		{
			Name = "HubGel",
			Mesh = _hubMesh,
			MaterialOverride = _gelMat,
			Scale = Vector3.One * 0.34f,
			Position = new Vector3(0f, 0f, 0.05f),
		});
	}

	// Spin holders for the two non-gear constructs (roots above are the
	// guarded, static part; spins carry the per-frame rotation).
	private Node3D _nodeSpinHolder = null!;
	private Node3D _burstSpinHolder = null!;

	/// <summary>One gear: a positioned root carrying a spin node with the
	/// torus ring (rotX 90, face-on), its 1.03x style veil, N radially-placed
	/// box teeth (ONE shared tooth mesh) and the floating accent-gel hub in
	/// the ring hole (settings-gear motif). Returns the spin node - the only
	/// per-frame transform; the root is out-paramed for the keep-out guard.</summary>
	private Node3D BuildGear(string name, Vector3 pos, out Node3D root,
		TorusMesh ring, BoxMesh tooth, int teeth, float toothRadius, float hubRadius)
	{
		root = new Node3D { Name = name, Position = pos };
		AddChild(root);
		var spin = new Node3D { Name = $"{name}Spin" };
		root.AddChild(spin);

		spin.AddChild(new MeshInstance3D
		{
			Name = "Ring",
			Mesh = ring,
			MaterialOverride = _mirrorMat,
			Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f), // face the camera
		});
		// Style veil over the ring silhouette (1.03x, chrome-ball precedent).
		spin.AddChild(new MeshInstance3D
		{
			Name = "RingShell",
			Mesh = ring,
			MaterialOverride = _shellMat,
			Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f),
			Scale = Vector3.One * 1.03f,
		});

		for (int i = 0; i < teeth; i++)
		{
			float a = i * Mathf.Tau / teeth;
			spin.AddChild(new MeshInstance3D
			{
				Name = $"Tooth{i}",
				Mesh = tooth,
				MaterialOverride = _mirrorMat,
				Position = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * toothRadius,
				Rotation = new Vector3(0f, 0f, a - Mathf.Pi / 2f), // long axis radial
			});
		}

		spin.AddChild(new MeshInstance3D
		{
			Name = "Hub",
			Mesh = _hubMesh,
			MaterialOverride = _gelMat,
			Scale = Vector3.One * hubRadius,
		});
		return spin;
	}

	/// <summary>Advance the family: gear spins (small counter-rotating at the
	// exact mesh ratio + phase), node-sphere tumble, starburst spin, the
	// MenuKeepOut guard on every root position (owner rule), and the accent
	// uniform/albedo pushes. Struct writes and uniform pushes only - zero
	// per-frame allocations.</summary>
	public void Tick(float t)
	{
		// Grand gear pair: big spins about Z; small counter-rotates at the
		// meshed ratio with the interleave phase (computed in _Ready).
		float big = BigSpin * t;
		_gearBigSpin.Rotation = new Vector3(0f, 0f, big);
		_gearSmallSpin.Rotation = new Vector3(0f, 0f, -big * _meshRatio + _meshPhase);

		// Node-sphere: lazy two-axis tumble. Starburst: slow face-on spin.
		_nodeSpinHolder.Rotation = new Vector3(t * NodeTumbleX, t * NodeTumbleY, 0f);
		_burstSpinHolder.Rotation = new Vector3(0f, 0f, t * BurstSpin);

		// Menu keep-out (owner rule): every animated construct's root position
		// is guarded every frame. All four placements sit behind the bars'
		// back plane (z <= -4.6), so the guard passes them through untouched
		// by construction margin - the guard is the belt, the depth placement
		// the braces (toroidal/statue precedent).
		_gearBigRoot.Position = BryceShapes.MenuKeepOut(GearBigPos);
		_gearSmallRoot.Position = BryceShapes.MenuKeepOut(GearSmallPos);
		_nodeRoot.Position = BryceShapes.MenuKeepOut(NodePos);
		_burstRoot.Position = BryceShapes.MenuKeepOut(BurstPos);

		// Accent-aware pushes: mirror albedo tint (metallic reflection =
		// albedo * env), shell veil streak, gel hubs, corona, lattice glow.
		_mirrorMat.AlbedoColor = new Color(
			Mathf.Lerp(0.85f, Accent.R, 0.22f),
			Mathf.Lerp(0.92f, Accent.G, 0.22f),
			Mathf.Lerp(1.00f, Accent.B, 0.22f));
		_shellMat.SetShaderParameter("accent_tint", new Vector3(Accent.R, Accent.G, Accent.B));
		_gelMat.AlbedoColor = new Color(Accent.R, Accent.G, Accent.B, 0.8f);
		_haloMat.AlbedoColor = new Color(Accent.R, Accent.G, Accent.B, 0.5f);
		_lineMat.SetShaderParameter("accent", new Vector3(Accent.R, Accent.G, Accent.B));
		_lineMat.SetShaderParameter("time", t);
	}

	/// <summary>Node-sphere edge glow: accent pulse on the 1px lines (grid
	/// shader precedent; unshaded-mode EMISSION is ignored on this path, so
	/// the glow rides ALBEDO). No dissolve - the lattice is a compact figure,
	/// not an endless plane.</summary>
	public const string NodeLineShaderCode = @"
shader_type spatial;
render_mode unshaded;

uniform vec3 accent : source_color = vec3(0.77, 0.0, 0.42);
uniform float time = 0.0;

void fragment()
{
	float pulse = 0.85 + 0.15 * sin(time * 1.1);
	ALBEDO = accent * pulse;
}
";
}