using System.Collections.Generic;
using Godot;

/// <summary>One screen's color scheme, from the reference demo's palette
/// table (top / horizon / accent).</summary>
public readonly record struct MenuPalette(Vector3 Top, Vector3 Horizon, Vector3 Accent)
{
	public Color TopColor => new(Top.X, Top.Y, Top.Z);
	public Color HorizonColor => new(Horizon.X, Horizon.Y, Horizon.Z);
	public Color AccentColor => new(Accent.X, Accent.Y, Accent.Z);
}

/// <summary>
/// Procedural Bryce-style menu environment: painted sky gradient with a
/// horizon band and sparkle stars, checkerboard floor fading into the
/// horizon color, flat cone mountains, a chrome torus-knot hero, floating
/// chrome primitives, and a palette system that crossfades sky/floor/accent
/// per screen. Camera: idle drift, mouse parallax, punch impulses, and a
/// showcase orbit. Everything is primitives + shaders - no external assets.
/// </summary>
public partial class MenuWorld : Node3D
{
	// Reference demo palettes: main / newgame / load / settings / credits / about.
	public static readonly MenuPalette Main =
		new(new(0.024f, 0.086f, 0.29f), new(0.122f, 0.714f, 1f), new(0f, 0.898f, 1f));
	public static readonly MenuPalette NewGame =
		new(new(0.008f, 0.094f, 0.039f), new(0.122f, 0.878f, 0.353f), new(0.322f, 1f, 0.416f));
	public static readonly MenuPalette Load =
		new(new(0.11f, 0.02f, 0.22f), new(0.608f, 0.239f, 1f), new(0.784f, 0.42f, 1f));
	public static readonly MenuPalette Settings =
		new(new(0.18f, 0.063f, 0.008f), new(1f, 0.541f, 0.102f), new(1f, 0.69f, 0.18f));
	public static readonly MenuPalette Credits =
		new(new(0.169f, 0.039f, 0.239f), new(1f, 0.478f, 0.235f), new(1f, 0.784f, 0.302f));
	public static readonly MenuPalette About =
		new(new(0.004f, 0.165f, 0.2f), new(0f, 0.788f, 0.722f), new(0.18f, 0.902f, 0.839f));

	private Camera3D _camera = null!;
	private Node3D _focus = null!;
	private ShaderMaterial _skyMat = null!;
	private ShaderMaterial _floorMat = null!;
	private MeshInstance3D _knot = null!;

	private readonly List<(MeshInstance3D Node, Vector3 Origin, float Phase, float Speed, float Spin)> _floaters = new();
	private readonly List<MeshInstance3D> _spinning = new();

	private MenuPalette _target = Main;
	private MenuPalette _current = Main;
	private Vector3 _camBase = new(0, 0, 8);
	private float _punch;
	private float _punchTarget;
	private float _orbit;

	/// <summary>When true the camera drifts with the mouse (settings toggle).</summary>
	public bool SwayEnabled = true;

	/// <summary>Where tile layouts are parented (world origin, in front of camera).</summary>
	public Node3D TileAnchor { get; private set; } = null!;

	/// <summary>When true the camera slowly orbits the scene.</summary>
	public bool ShowcaseActive { get; set; }

	/// <summary>Crossfaded accent color, for tile glows and strips.</summary>
	public Color AccentCurrent => _current.AccentColor;

	public void SetPalette(MenuPalette palette) => _target = palette;

	public override void _Ready()
	{
		TileAnchor = new Node3D { Name = "TileAnchor" };
		AddChild(TileAnchor);

		_focus = new Node3D { Name = "Focus", Position = new Vector3(0, 0.1f, 0) };
		AddChild(_focus);

		_camera = new Camera3D { Name = "Camera", Position = _camBase };
		AddChild(_camera);
		_camera.LookAt(_focus.GlobalPosition);

		// Painted sky backdrop.
		_skyMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_starfield.gdshader") };
		var sky = new MeshInstance3D
		{
			Name = "Sky",
			Mesh = new PlaneMesh { Size = new Vector2(240, 140) },
			Position = new Vector3(0, 0, -60),
			RotationDegrees = new Vector3(90, 0, 0),
			MaterialOverride = _skyMat,
		};
		AddChild(sky);

		// Checkerboard floor.
		_floorMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_floor.gdshader") };
		var floor = new MeshInstance3D
		{
			Name = "Floor",
			Mesh = new PlaneMesh { Size = new Vector2(240, 240) },
			Position = new Vector3(0, -1.6f, 0),
			MaterialOverride = _floorMat,
		};
		AddChild(floor);

		AddMountains();
		AddKnot();
		AddFloaters();
	}

	private void AddMountains()
	{
		var mat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.051f, 0.129f, 0.282f), // 0x0d2148
		};
		float[][] peaks =
		{
			new[] { -30f, -28f, 9f }, new[] { -18f, -33f, 12f }, new[] { -8f, -26f, 7f },
			new[] { 4f, -31f, 11f }, new[] { 14f, -27f, 8f }, new[] { 24f, -32f, 13f },
			new[] { 33f, -28f, 9f }, new[] { -24f, -38f, 14f }, new[] { 10f, -40f, 15f },
		};
		foreach (var p in peaks)
		{
			float x = p[0], z = p[1], h = p[2];
			var mountain = new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0, BottomRadius = h * 0.85f, Height = h, RadialSegments = 4 },
				Position = new Vector3(x, -1.6f + h / 2f, z),
				RotationDegrees = new Vector3(0, 45, 0),
				MaterialOverride = mat,
			};
			AddChild(mountain);
		}
	}

	private void AddKnot()
	{
		_knot = new MeshInstance3D
		{
			Name = "Knot",
			Mesh = TorusKnotMesh.Build(1.0f, 0.26f),
			Position = new Vector3(3.7f, 0.7f, -3.4f),
			Scale = Vector3.One * 1.15f,
			MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_chrome.gdshader") },
		};
		AddChild(_knot);
	}

	private void AddFloaters()
	{
		var chrome = GD.Load<Shader>("res://shaders/menu_chrome.gdshader");
		var iridescent = GD.Load<Shader>("res://shaders/menu_iridescent.gdshader");

		void Floater(MeshInstance3D node, float speed, float spin)
		{
			AddChild(node);
			_floaters.Add((node, node.Position, GD.Randf() * 6.28f, speed, spin));
			if (spin != 0) _spinning.Add(node);
		}

		Floater(ChromeSphere(-4.2f, 1.8f, -5f, 0.5f, chrome), 0.5f, 0.4f);
		Floater(ChromeSphere(4.6f, -1.2f, -4.5f, 0.35f, chrome), 0.65f, 0.5f);
		Floater(ChromeSphere(-2.8f, -1.4f, -3.5f, 0.28f, chrome), 0.8f, 0.6f);
		Floater(ChromeRing(2.6f, 2.2f, -4f, 0.3f, 0.42f, chrome), 0.55f, 0.8f);
		Floater(ChromeRing(-4.8f, -0.6f, -6f, 0.25f, 0.34f, chrome), 0.7f, 0.7f);
		Floater(ChromePyramid(3.2f, -1.5f, -2.8f, 0.35f, 0.8f, chrome), 0.6f, 0.9f);
		Floater(ChromeDiamond(-3.4f, 2.4f, -3f, 0.3f, chrome), 0.75f, 1.1f);
		Floater(ChromeDiamond(4.9f, 1.6f, -6f, 0.24f, chrome), 0.5f, 1.2f);
		Floater(new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = 0.4f, Height = 0.8f, RadialSegments = 48 },
			Position = new Vector3(0.8f, 2.6f, -5.5f),
			MaterialOverride = new ShaderMaterial { Shader = iridescent },
		}, 0.45f, 0.3f);
	}

	private MeshInstance3D ChromeSphere(float x, float y, float z, float r, Shader shader) => new()
	{
		Mesh = new SphereMesh { Radius = r, Height = r * 2, RadialSegments = 48 },
		Position = new Vector3(x, y, z),
		MaterialOverride = new ShaderMaterial { Shader = shader },
	};

	private MeshInstance3D ChromeRing(float x, float y, float z, float inner, float outer, Shader shader) => new()
	{
		Mesh = new TorusMesh { InnerRadius = inner, OuterRadius = outer },
		Position = new Vector3(x, y, z),
		RotationDegrees = new Vector3(60, 0, 20),
		MaterialOverride = new ShaderMaterial { Shader = shader },
	};

	private MeshInstance3D ChromePyramid(float x, float y, float z, float r, float h, Shader shader) => new()
	{
		Mesh = new CylinderMesh { TopRadius = 0, BottomRadius = r, Height = h, RadialSegments = 4 },
		Position = new Vector3(x, y, z),
		RotationDegrees = new Vector3(0, 45, 0),
		MaterialOverride = new ShaderMaterial { Shader = shader },
	};

	private MeshInstance3D ChromeDiamond(float x, float y, float z, float size, Shader shader) => new()
	{
		Mesh = new BoxMesh { Size = new Vector3(size, size, size) },
		Position = new Vector3(x, y, z),
		RotationDegrees = new Vector3(45, 45, 0),
		MaterialOverride = new ShaderMaterial { Shader = shader },
	};

	public void PunchIn() => _punchTarget = 1f;
	public void PunchOut() => _punchTarget = 0f;

	/// <summary>Soft radial white glow, tinted per use via albedo color.</summary>
	public static ImageTexture MakeGlowTexture(int size = 64)
	{
		var img = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
		float c = size / 2f;
		for (int y = 0; y < size; y++)
		{
			for (int x = 0; x < size; x++)
			{
				float d = (new Vector2(x, y) - new Vector2(c, c)).Length() / c;
				float a = Mathf.Clamp(1f - d, 0f, 1f);
				img.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * a));
			}
		}
		return ImageTexture.CreateFromImage(img);
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		float t = (float)Time.GetTicksMsec() / 1000f;

		// Palette crossfade (reference lerps ~0.045/frame at 60Hz).
		float pal = 1f - Mathf.Exp(-2.7f * dt);
		_current = LerpPalette(_current, _target, pal);
		_skyMat.SetShaderParameter("top_color", _current.TopColor);
		_skyMat.SetShaderParameter("horizon_color", _current.HorizonColor);
		_floorMat.SetShaderParameter("horizon", _current.HorizonColor);

		_punch = Mathf.Lerp(_punch, _punchTarget, 1f - Mathf.Exp(-8f * dt));
		_camBase.Z = 8f - 1.7f * _punch;

		// Mouse parallax sway.
		var vp = GetViewport();
		Vector2 mouse = vp.GetMousePosition() / vp.GetVisibleRect().Size - Vector2.One * 0.5f;

		Vector3 target;
		if (ShowcaseActive)
		{
			_orbit += dt * 0.35f;
			target = new Vector3(
				Mathf.Sin(_orbit) * 9.5f,
				1.6f + Mathf.Sin(t * 0.2f) * 0.4f,
				Mathf.Cos(_orbit) * 9.5f);
		}
		else
		{
			target = _camBase + new Vector3(
				Mathf.Sin(t * 0.31f) * 0.30f + (SwayEnabled ? mouse.X * 0.6f : 0f),
				Mathf.Sin(t * 0.23f) * 0.18f - (SwayEnabled ? mouse.Y * 0.35f : 0f),
				0);
		}

		_camera.GlobalPosition = _camera.GlobalPosition.Lerp(target, 1f - Mathf.Exp(-6f * dt));
		_camera.LookAt(_focus.GlobalPosition);

		foreach (var (node, origin, phase, speed, spin) in _floaters)
		{
			node.GlobalPosition = origin + new Vector3(
				Mathf.Sin(t * speed + phase) * 0.5f,
				Mathf.Sin(t * speed * 0.7f + phase * 2f) * 0.4f,
				Mathf.Cos(t * speed * 0.8f + phase) * 0.3f);
		}
		foreach (var node in _spinning)
			node.Rotate(Vector3.Up, 0.5f * dt);

		_knot.Rotate(Vector3.Up, 0.25f * dt);
		_knot.Rotate(Vector3.Right, 0.10f * dt);
	}

	private static MenuPalette LerpPalette(MenuPalette a, MenuPalette b, float f) => new(
		a.Top.Lerp(b.Top, f),
		a.Horizon.Lerp(b.Horizon, f),
		a.Accent.Lerp(b.Accent, f));
}
