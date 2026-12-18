using System;
using System.Collections.Generic;
using Godot;

/// <summary>One screen's color scheme, verbatim from the reference palette
/// table (§2): sky top / horizon, accent, floor tint, fog color, tagline.
/// Colors are stored as sRGB-fraction values; the renderer converts them
/// (spatial ALBEDO output and source_color shader uniforms are sRGB in,
/// linear on the GPU), matching the values the HTML demo feeds Three.js.</summary>
public readonly record struct MenuPalette(Color Top, Color Horizon, Color Accent, Color FloorTint, Color Fog, string Tagline)
{
	/// <summary>Pack an 0xRRGGBB literal into sRGB-fraction Color components.</summary>
	public static Color Hex(int rgb) => new(
		((rgb >> 16) & 0xFF) / 255f,
		((rgb >> 8) & 0xFF) / 255f,
		(rgb & 0xFF) / 255f);
}

/// <summary>§1 layout, computed from the camera frustum width at z=0.</summary>
public readonly record struct MenuLayout(float BarX, float TopY, float HeroX, float OrbX);

/// <summary>
/// Procedural Y2K menu environment per the reference spec: shader sky sphere
/// (§2 math, 0.045/frame crossfade), painted 512x256 env map for chrome IBL,
/// depth fog (near 14 / far 34), checkerboard floor, flat-shaded cone
/// mountains and 420 dust points (§5), key/accent/fill lights (§2), and a
/// camera that sits at (0, 0.4, 9.4) fov 55 looking at (0, 0.1, 0) with the
/// §6 sway formula. Decor sets and floaters live in MenuDecor.cs (partial).
/// Everything is primitives + shaders - no external assets.
/// </summary>
public partial class MenuWorld : Node3D
{
	// Reference palettes (§2), exact hexes. Boot reuses main's palette.
	public static readonly MenuPalette Main =
		new(MenuPalette.Hex(0x06164a), MenuPalette.Hex(0x1fb6ff), MenuPalette.Hex(0x00e5ff),
			MenuPalette.Hex(0x9fd8ff), MenuPalette.Hex(0x0a2a66), "");
	public static readonly MenuPalette NewGame =
		new(MenuPalette.Hex(0x02180a), MenuPalette.Hex(0x1fe05a), MenuPalette.Hex(0x52ff6a),
			MenuPalette.Hex(0xb6ffc4), MenuPalette.Hex(0x063d1c), "Choose your punishment");
	public static readonly MenuPalette Load =
		new(MenuPalette.Hex(0x1c0538), MenuPalette.Hex(0x9b3dff), MenuPalette.Hex(0xc86bff),
			MenuPalette.Hex(0xe2c2ff), MenuPalette.Hex(0x2c0a52), "Memory card · slot 1");
	public static readonly MenuPalette Settings =
		new(MenuPalette.Hex(0x2e1002), MenuPalette.Hex(0xff8a1a), MenuPalette.Hex(0xffb02e),
			MenuPalette.Hex(0xffd9a3), MenuPalette.Hex(0x4a2004), "Adjust the machine");
	public static readonly MenuPalette Credits =
		new(MenuPalette.Hex(0x2b0a3d), MenuPalette.Hex(0xff7a3c), MenuPalette.Hex(0xffc84d),
			MenuPalette.Hex(0xffe3ae), MenuPalette.Hex(0x47184a), "The beautiful people");
	public static readonly MenuPalette About =
		new(MenuPalette.Hex(0x012a33), MenuPalette.Hex(0x00c9b8), MenuPalette.Hex(0x2ee6d6),
			MenuPalette.Hex(0xb2fff4), MenuPalette.Hex(0x06424a), "What is this thing");

	// Camera constants (§1): fov 55, (0, 0.4, 9.4), look at (0, 0.1, 0).
	private const float CamFov = 55f;
	private static readonly Vector3 CamBase = new(0f, 0.4f, 9.4f);
	private static readonly Vector3 LookTarget = new(0f, 0.1f, 0f);
	private const float BarW = 4.7f; // §4 BAR_W, only needed for the barX formula.

	private Camera3D _camera = null!;
	private ShaderMaterial _skyMat = null!;
	private StandardMaterial3D _floorMat = null!;
	private Godot.Environment _env = null!;
	private OmniLight3D _accentLight = null!;

	private MenuPalette _target = Main;
	private MenuPalette _current = Main;
	private Color _skyTop = Main.Top;   // lerped toward _target.Top (§6: 0.045/frame)
	private Color _skyHorizon = Main.Horizon;
	private float _punch;
	private float _punchTarget;

	// Shared across the MenuWorld partials (MenuDecor.cs).
	private readonly Dictionary<string, (Node3D Group, Action<float, float> Animate)> _signatures = new();
	private string _activeSignature = "main";
	private Node3D _decorRoot = null!;
	private StandardMaterial3D _chromeMat = null!, _darkChromeMat = null!, _accentMat = null!, _gelMat = null!;
	private ShaderMaterial _wireMat = null!; // §5 wireframe via menu_wire.gdshader (render_mode wireframe)
	private readonly List<(MeshInstance3D Node, Vector3 Origin, float Phase)> _floaters = new();

	/// <summary>When false the camera holds still regardless of SwayAmount
	/// (MenuDemo's SWAY settings row toggles this).</summary>
	public bool SwayEnabled = true;

	/// <summary>§6 sway amplitude: 0 = OFF, 0.42 = LOW, 1 = HIGH. The
	/// orchestrator sets this from the CAMERA SWAY setting; effective sway is
	/// SwayEnabled ? SwayAmount : 0.</summary>
	public float SwayAmount { get; set; } = 0.42f;

	/// <summary>Where tile layouts are parented; positioned at (barX, topY)
	/// so MenuTiles3D can lay rows straight down from the first-bar slot.</summary>
	public Node3D TileAnchor { get; private set; } = null!;

	/// <summary>Current screen layout (§1); recomputed every frame.</summary>
	public MenuLayout Layout { get; private set; }

	/// <summary>Live accent color (snaps per §6 - only the sky crossfades).</summary>
	public Color AccentCurrent => _current.Accent;

	public void SetPalette(MenuPalette palette)
	{
		_target = palette;
		// §6: sky top/horizon lerp at 0.045/frame; everything else snaps.
		_current = palette;
		_env.FogLightColor = palette.Fog;
		_floorMat.AlbedoColor = palette.FloorTint;
		_accentLight.LightColor = palette.Accent;
		RetintAccentMaterials();
	}

	public override void _Ready()
	{
		TileAnchor = new Node3D { Name = "TileAnchor" };
		AddChild(TileAnchor);

		_camera = new Camera3D
		{
			Name = "Camera",
			Fov = CamFov,
			Position = CamBase,
			// Near 0.05 + far 600 gives a brutal near/far ratio and poor
			// depth precision at the mountains' distance (~20 units) - the
			// cone bases jittered against the floor under camera sway.
			// Near 0.1 is still far closer than any geometry.
			Near = 0.1f,
			Far = 600f, // sky sphere radius 120 + camera z must stay inside
		};
		AddChild(_camera);
		_camera.LookAt(LookTarget);
		AddChild(new MenuBryce { Name = "Bryce" }); // BRYCE maximalist layer (self-contained; root starts hidden)

		_env = new Godot.Environment
		{
			BackgroundMode = Godot.Environment.BGMode.Color,
			BackgroundColor = MenuPalette.Hex(0x020617), // reference body background
			// §2 tone mapping: the reference uses ACESFilmic @ exposure 1.12.
			// Godot 4.7 ships no ACES operator, so Filmic @ 1.12 is the
			// documented approximation (per plan Task 3).
			TonemapMode = Godot.Environment.ToneMapper.Filmic,
			TonemapExposure = 1.12f,
			// §2 fog: near 14, far 34, per-screen color. Depth mode with
			// density 1.0 = "fully obscured at fog_depth_end".
			FogEnabled = true,
			FogMode = Godot.Environment.FogModeEnum.Depth,
			FogDepthBegin = 14f,
			FogDepthEnd = 34f,
			FogDepthCurve = 1f,
			FogDensity = 1f,
			FogLightColor = Main.Fog,
			FogSkyAffect = 0f,
			// §2 ambient: 0x8899bb @ 0.55.
			AmbientLightSource = Godot.Environment.AmbientSource.Color,
			AmbientLightColor = MenuPalette.Hex(0x8899bb),
			AmbientLightEnergy = 0.55f,
			// §2 env map drives chrome/metal reflections even though the
			// visible sky is the shader sphere mesh below.
			ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
			// EnergyMultiplier scales the painted env's IBL: at 1.0 the env's
			// white equator band mirrors off every metal surface and blows the
			// chrome bars/face text out to white-cyan. 0.45 keeps the chrome
			// reading as dark chrome with legible faces (visual-match choice).
			Sky = new Sky { SkyMaterial = new PanoramaSkyMaterial { Panorama = MakeEnvMapTexture(), EnergyMultiplier = 0.45f } },
			// The reference's Y2K glow is CSS text-shadow only - no scene
			// bloom. Any screen-space bloom bled the selected bar's 2.8
			// emissive strip and glow plate across its face and erased the
			// label; the emissive strips/glow plates carry the look on their
			// own, so scene bloom stays off for parity.
			GlowEnabled = false,
		};
		AddChild(new WorldEnvironment { Environment = _env });

		AddSky();
		AddFloor();
		AddMountains();
		AddStars();
		AddLights();
		BuildSharedMaterials();
		BuildDecor();
		AddFloaters();
		SetSignature("main");
	}

	// ---------------------------------------------------------------- sky

	private void AddSky()
	{
		_skyMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_starfield.gdshader") };
		AddChild(new MeshInstance3D
		{
			Name = "Sky",
			Mesh = new SphereMesh { Radius = 120f, Height = 240f, RadialSegments = 48, Rings = 24 },
			MaterialOverride = _skyMat,
		});
	}

	/// <summary>§2 painted environment map: 512x256 vertical gradient
	/// #0a2a7a -> #37c8ff (42%) -> #ffffff (52%) -> #123a66 (58%) -> #04102e,
	/// radial white sun at (370,105) r90, pink streak rgba(255,46,136,.55)
	/// rect(40,118,90,10), cyan streak rgba(0,229,255,.6) rect(300,132,150,8).
	/// Used as PanoramaSky for IBL (chrome bars, decor).</summary>
	private static ImageTexture MakeEnvMapTexture()
	{
		const int W = 512, H = 256;
		var img = Image.CreateEmpty(W, H, false, Image.Format.Rgba8);
		(float Pos, Color Col)[] stops =
		{
			(0f, MenuPalette.Hex(0x0a2a7a)), (0.42f, MenuPalette.Hex(0x37c8ff)),
			(0.52f, Colors.White), (0.58f, MenuPalette.Hex(0x123a66)), (1f, MenuPalette.Hex(0x04102e)),
		};
		for (int y = 0; y < H; y++)
		{
			float t = y / (float)(H - 1);
			Color c = stops[^1].Col;
			for (int s = 0; s < stops.Length - 1; s++)
			{
				if (t <= stops[s + 1].Pos)
				{
					float f = (t - stops[s].Pos) / (stops[s + 1].Pos - stops[s].Pos);
					c = stops[s].Col.Lerp(stops[s + 1].Col, Mathf.Clamp(f, 0f, 1f));
					break;
				}
			}
			for (int x = 0; x < W; x++)
				img.SetPixel(x, y, c);
		}
		// Radial white sun.
		var sun = new Vector2(370f, 105f);
		for (int y = 15; y < 195; y++)
			for (int x = 280; x < 460; x++)
			{
				float d = (new Vector2(x, y) - sun).Length() / 90f;
				if (d >= 1f) continue;
				Color p = img.GetPixel(x, y);
				img.SetPixel(x, y, p.Lerp(Colors.White, 1f - d));
			}
		BlendRect(img, 40, 118, 90, 10, new Color(1f, 46f / 255f, 136f / 255f, 0.55f));
		BlendRect(img, 300, 132, 150, 8, new Color(0f, 229f / 255f, 1f, 0.6f));
		return ImageTexture.CreateFromImage(img);
	}

	private static void BlendRect(Image img, int x0, int y0, int w, int h, Color c)
	{
		for (int y = y0; y < y0 + h; y++)
			for (int x = x0; x < x0 + w; x++)
			{
				if (x < 0 || y < 0 || x >= img.GetWidth() || y >= img.GetHeight()) continue;
				img.SetPixel(x, y, img.GetPixel(x, y).Lerp(c, c.A));
			}
	}

	// ---------------------------------------------------------------- floor / mountains / stars

	/// <summary>§5 checkerboard floor: #e8f4ff base with #10233f squares,
	/// 16x16 repeat over a 60x44 plane at y=-3.35 z=-6; roughness .28
	/// metalness .55, albedo = floor tint. The full 16x16 square pattern is
	/// baked straight into a 2048x2048 texture mapped over PlaneMesh's 0..1
	/// UVs - no wrap/repeat settings involved (the previous UV-baked custom
	/// quad rendered as a flat sheet in captures).</summary>
	private void AddFloor()
	{
		const int S = 2048, Q = S / 16; // 128px per square = 16x16 squares
		var img = Image.CreateEmpty(S, S, false, Image.Format.Rgba8);
		Color light = MenuPalette.Hex(0xe8f4ff), dark = MenuPalette.Hex(0x10233f);
		for (int y = 0; y < S; y++)
		{
			int gy = y / Q;
			for (int x = 0; x < S; x++)
				img.SetPixel(x, y, ((x / Q) + gy) % 2 == 0 ? dark : light);
		}
		_floorMat = new StandardMaterial3D
		{
			AlbedoTexture = ImageTexture.CreateFromImage(img),
			AlbedoColor = Main.FloorTint,
			Roughness = 0.28f,
			Metallic = 0.55f,
		};
		AddChild(new MeshInstance3D
		{
			Name = "Floor",
			Mesh = new PlaneMesh { Size = new Vector2(60f, 44f) },
			Position = new Vector3(0f, -3.35f, -6f),
			MaterialOverride = _floorMat,
		});
	}

	/// <summary>§5 mountains: 9 flat-shaded cones, 0x0d2148 r.9 m.05, heights
	/// 2.6-5.8, bases at y=-3.35, x -15 -> +15.4 step 3.8, z -11..-14. The
	/// spec gives a height range but no per-peak list; these fixed values stay
	/// inside it. Cone base radius is unspecified in the reference - h*0.35
	/// (slender) keeps them reading as a small distant ridge instead of
	/// dominating mid-screen at h*0.55.</summary>
	private void AddMountains()
	{
		var mat = new StandardMaterial3D
		{
			AlbedoColor = MenuPalette.Hex(0x0d2148),
			Roughness = 0.9f,
			Metallic = 0.05f,
		};
		float[] heights = { 3.1f, 4.7f, 2.6f, 5.8f, 3.9f, 5.2f, 2.9f, 4.4f, 5.5f };
		float[] depths = { -11f, -12.5f, -14f, -11.8f, -13.2f, -11.4f, -13.8f, -12.2f, -14f };
		for (int i = 0; i < 9; i++)
		{
			float x = -15f + i * 3.8f;
			float h = heights[i];
			// Base sits 0.03 ABOVE the floor plane (y=-3.35): exactly
			// coplanar bases z-fight with the floor and jitter badly under
			// camera sway. 0.03 units is invisible at this distance.
			AddChild(new MeshInstance3D
			{
				Mesh = FlatConeMesh.Build(h * 0.35f, h, 24),
				Position = new Vector3(x, -3.35f + 0.03f + h / 2f, depths[i]),
				MaterialOverride = mat,
			});
		}
	}

	/// <summary>§5 stars/dust: 420 points, size 0.16, radial-glow sprite,
	/// 0xcfeaff @ 0.85 opacity, x ±22, y -2..11, z -8..-22. One
	/// MultiMeshInstance3D, deterministic layout (seeded RNG) so screenshots
	/// are stable.</summary>
	private void AddStars()
	{
		var mat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoTexture = MakeGlowTexture(64),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoColor = new Color(MenuPalette.Hex(0xcfeaff), 0.85f),
			// §5 depthWrite:false — transparent star quads must not write
			// depth or they occlude each other and decor behind them.
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
		};
		// Quad in the XY plane facing +Z (camera looks down -Z; sway keeps
		// this valid), 0.16 world units per §5.
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		float s = 0.16f * 0.5f;
		void V(Vector2 p, Vector2 uv) { st.SetUV(uv); st.SetNormal(Vector3.Forward); st.AddVertex(new Vector3(p.X, p.Y, 0)); }
		V(new(-s, -s), new(0, 1)); V(new(s, -s), new(1, 1)); V(new(s, s), new(1, 0));
		V(new(-s, -s), new(0, 1)); V(new(s, s), new(1, 0)); V(new(-s, s), new(0, 0));
		Mesh quad = st.Commit();

		var rng = new RandomNumberGenerator { Seed = 20261217 };
		// TransformFormat defaults to 2D in Godot 4.7 - SetInstanceTransform
		// with a Transform3D errors out and the dust never renders without
		// this being explicit. It also must be set while InstanceCount is 0:
		// the engine rejects format changes once instances exist, so the
		// count is assigned after the initializer (object-initializer order
		// is source order, which would otherwise set the count first).
		var mm = new MultiMesh
		{
			Mesh = quad,
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
		};
		mm.InstanceCount = 420;
		for (int i = 0; i < 420; i++)
		{
			var p = new Vector3(
				rng.Randf() * 44f - 22f,
				rng.Randf() * 13f - 2f,
				rng.Randf() * -14f - 8f);
			mm.SetInstanceTransform(i, new Transform3D(Basis.Identity, p));
		}
		AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat });
	}

	// ---------------------------------------------------------------- lights (§2)

	/// <summary>§2 lights. Godot units: directional energy maps ~1:1 to the
	/// reference's DirectionalLight intensity. Point lights: Godot 4.7
	/// OmniLight3D.OmniAttenuation mirrors the reference's Three.js decay
	/// exponent (1.6 / 1.8) and OmniRange mirrors the distance cutoff (26 /
	/// 24); LightEnergy is kept at the spec candela-ish values (52±14 pulsing,
	/// 22) - Godot's non-physical point units are candela-like like Three.js,
	/// so no rescale is applied. Tune here if playtest reads hot/dim.</summary>
	private void AddLights()
	{
		var key = new DirectionalLight3D
		{
			Name = "KeyLight",
			Position = new Vector3(5f, 8f, 7f),
			LightEnergy = 2.6f,
			ShadowEnabled = false,
		};
		AddChild(key);
		key.LookAt(LookTarget);

		_accentLight = new OmniLight3D
		{
			Name = "AccentLight",
			Position = new Vector3(3.4f, 2.2f, 3.5f),
			LightColor = Main.Accent,
			LightEnergy = 52f,
			OmniRange = 26f,
			OmniAttenuation = 1.6f,
			ShadowEnabled = false,
		};
		AddChild(_accentLight);

		var fill = new OmniLight3D
		{
			Name = "FillLight",
			Position = new Vector3(-6f, -1f, 5f),
			LightColor = MenuPalette.Hex(0x88bbff),
			LightEnergy = 22f,
			OmniRange = 24f,
			OmniAttenuation = 1.8f,
			ShadowEnabled = false,
		};
		AddChild(fill);
	}

	// ---------------------------------------------------------------- layout / camera

	/// <summary>§1 layout from the frustum width at z=0.</summary>
	private MenuLayout ComputeLayout()
	{
		var rect = GetViewport().GetVisibleRect();
		float aspect = rect.Size.Y > 0.5f ? rect.Size.X / rect.Size.Y : 16f / 9f;
		float visW = 2f * Mathf.Tan(Mathf.DegToRad(CamFov) * 0.5f) * CamBase.Z * aspect;
		return new MenuLayout(
			Mathf.Min(2.55f, visW / 2f - BarW / 2f - 0.55f) * -1f, // barX = -min(2.55, visW/2 - BAR_W/2 - 0.55)
			1.9f,                                                   // topY (raised: footer shapes live at the bottom)
			Mathf.Min(3.35f, visW / 2f - 2.2f),                     // hero x
			Mathf.Min(visW / 2f - 0.85f, 6.4f));                    // orb x
	}

	/// <summary>§6 bar spacing: 0.84 when more than 4 items, else 0.92.</summary>
	public float SpacingFor(int itemCount) => itemCount > 4 ? 0.84f : 0.92f;

	public void PunchIn() => _punchTarget = 1f;
	public void PunchOut() => _punchTarget = 0f;

	/// <summary>Soft radial white glow, tinted per use via albedo color.</summary>
	public static ImageTexture MakeGlowTexture(int size = 64)
	{
		var img = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
		float c = size / 2f;
		for (int y = 0; y < size; y++)
			for (int x = 0; x < size; x++)
			{
				float d = (new Vector2(x, y) - new Vector2(c, c)).Length() / c;
				float a = Mathf.Clamp(1f - d, 0f, 1f);
				img.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * a));
			}
		return ImageTexture.CreateFromImage(img);
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		float t = (float)Time.GetTicksMsec() / 1000f;

		// §6 sky crossfade: 0.045 per 60Hz frame toward the target palette.
		float k = Mathf.Clamp(0.045f * dt * 60f, 0f, 1f);
		_skyTop = _skyTop.Lerp(_target.Top, k);
		_skyHorizon = _skyHorizon.Lerp(_target.Horizon, k);
		_skyMat.SetShaderParameter("top_color", _skyTop);
		_skyMat.SetShaderParameter("horizon_color", _skyHorizon);

		// §2 accent light pulse: 52 + sin(t*2.4)*14.
		_accentLight.LightEnergy = 52f + Mathf.Sin(t * 2.4f) * 14f;

		// Punch transition flourish (kept from the previous build; MenuDemo
		// calls PunchOut/PunchIn around screen changes).
		_punch = Mathf.Lerp(_punch, _punchTarget, 1f - Mathf.Exp(-8f * dt));

		// §6 camera sway.
		var vp = GetViewport();
		Vector2 size = vp.GetVisibleRect().Size;
		Vector2 mouse = size.X > 0.5f && size.Y > 0.5f
			? vp.GetMousePosition() / size * 2f - Vector2.One // -1..1 both axes
			: Vector2.Zero;
		float sway = SwayEnabled ? SwayAmount : 0f;
		_camera.GlobalPosition = new Vector3(
			mouse.X * 0.55f * sway + Mathf.Sin(t * 0.4f) * 0.16f * sway,
			CamBase.Y - mouse.Y * 0.34f * sway + Mathf.Sin(t * 0.55f) * 0.10f * sway,
			CamBase.Z - 1.7f * _punch);
		_camera.LookAt(LookTarget); // every frame, per §1/§6

		// Layout drives the tile anchor (bars) and the decor root (hero set).
		Layout = ComputeLayout();
		TileAnchor.Position = new Vector3(Layout.BarX, Layout.TopY, 0f);
		_decorRoot.Position = new Vector3(Layout.HeroX, 0.15f, -0.6f);

		AnimateDecor(t, dt);
		AnimateFloaters(t, dt);
	}

	/// <summary>Flat-shaded cone (apex +Y): §5 mountains need faceted sides,
	/// which CylinderMesh's smooth normals can't give.</summary>
	private static class FlatConeMesh
	{
		public static Mesh Build(float radius, float height, int segments)
		{
			var st = new SurfaceTool();
			st.Begin(Mesh.PrimitiveType.Triangles);
			var apex = new Vector3(0, height / 2f, 0);
			var ring = new Vector3[segments];
			for (int i = 0; i < segments; i++)
			{
				float a = Mathf.Tau * i / segments;
				ring[i] = new Vector3(Mathf.Cos(a) * radius, -height / 2f, Mathf.Sin(a) * radius);
			}
			for (int i = 0; i < segments; i++)
			{
				Vector3 b = ring[i], c = ring[(i + 1) % segments];
				// (apex, c, b) winding so the face normal points outward.
				Vector3 n = (c - apex).Cross(b - apex).Normalized();
				st.SetNormal(n); st.AddVertex(apex);
				st.SetNormal(n); st.AddVertex(c);
				st.SetNormal(n); st.AddVertex(b);
			}
			// Base cap (downward normal) at the ring's y.
			Vector3 bn = Vector3.Down;
			Vector3 center = new(0, -height / 2f, 0);
			for (int i = 0; i < segments; i++)
			{
				st.SetNormal(bn); st.AddVertex(center);
				st.SetNormal(bn); st.AddVertex(ring[i]);
				st.SetNormal(bn); st.AddVertex(ring[(i + 1) % segments]);
			}
			return st.Commit();
		}
	}
}