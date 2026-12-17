using System;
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
	private Shader _chromeShader = null!;
	private readonly List<ShaderMaterial> _chromeMats = new();
	private readonly List<(StandardMaterial3D Mat, float Alpha)> _flareMats = new();
	private readonly List<StandardMaterial3D> _accentStdMats = new();
	private MeshInstance3D? _bigRing;
	private readonly Dictionary<string, (Node3D Group, Action<float, float> Animate)> _signatures = new();
	private string _activeSignature = "main";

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

		// Bloom: bright unshaded pixels (orbs, chrome rims, strips) glow.
		AddChild(new WorldEnvironment
		{
			Environment = new Godot.Environment
			{
				GlowEnabled = true,
				GlowIntensity = 0.85f,
				GlowBloom = 0.08f,
			},
		});

		// Lens-flare sun: layered glow quads high behind-left, tinted per palette.
		var flareTex = MakeGlowTexture(128);
		foreach (var (size, alpha) in new[] { (26f, 0.30f), (10f, 0.5f), (3.5f, 0.9f) })
		{
			var mat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoTexture = flareTex,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				AlbedoColor = new Color(0.8f, 0.95f, 1f, alpha),
			};
			_flareMats.Add((mat, alpha));
			AddChild(new MeshInstance3D
			{
				Mesh = new PlaneMesh { Size = new Vector2(size, size) },
				Position = new Vector3(-16f, 12f, -55f),
				RotationDegrees = new Vector3(90, 0, 0),
				MaterialOverride = mat,
			});
		}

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
		BuildSignatures(); // loads _chromeShader

		// Giant chrome portal ring framing the whole menu.
		_bigRing = ChromeMesh(
			new TorusMesh { InnerRadius = 4.6f, OuterRadius = 5.05f },
			new Vector3(0, 0.3f, -11f),
			new Vector3(78, 0, 0));
		AddChild(_bigRing);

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

	public void SetSignature(string key)
	{
		if (!_signatures.ContainsKey(key)) return;
		_activeSignature = key;
		foreach (var (k, v) in _signatures)
			v.Group.Visible = k == key;
	}

	/// <summary>Per-screen signature decor: a chrome shape with a colored gel
	/// orb at its heart, swapped and animated per screen (reference swaps its
	/// decor per screen too).</summary>
	private void BuildSignatures()
	{
		_chromeShader = GD.Load<Shader>("res://shaders/menu_chrome.gdshader");
		var decors = new Node3D { Name = "Decors", Position = new Vector3(3.2f, 0.5f, -3.0f) };
		AddChild(decors);

		// main: chrome knot with a cyan orb in the hole.
		var main = new Node3D();
		var knot = ChromeMesh(TorusKnotMesh.Build(0.9f, 0.22f));
		main.AddChild(knot);
		main.AddChild(GelOrb(Vector3.Zero, 0.3f, Main.AccentColor));
		decors.AddChild(main);
		_signatures["main"] = (main, (t, dt) =>
		{
			knot.Rotate(Vector3.Up, 0.25f * dt);
			knot.Rotate(Vector3.Right, 0.10f * dt);
		});

		// newgame: fanned sprout cones with a green orb at the base.
		var sprout = new Node3D();
		foreach (float deg in new[] { -24f, 0f, 24f })
		{
			sprout.AddChild(ChromeMesh(
				new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.15f, Height = 1.5f, RadialSegments = 8 },
				new Vector3(Mathf.DegToRad(deg) * -0.9f, 0.35f, 0),
				new Vector3(0, 0, deg)));
		}
		sprout.AddChild(GelOrb(new Vector3(0, -0.75f, 0.3f), 0.34f, NewGame.AccentColor));
		decors.AddChild(sprout);
		_signatures["newgame"] = (sprout, (t, dt) =>
			sprout.Rotation = new Vector3(0, Mathf.Sin(t * 0.6f) * 0.25f, 0));

		// load: three chrome slot blades with a purple orb hovering in front.
		var rack = new Node3D();
		foreach (float x in new[] { -0.55f, 0f, 0.55f })
			rack.AddChild(ChromeMesh(new BoxMesh { Size = new Vector3(0.14f, 1.7f, 0.5f) }, new Vector3(x, 0, 0)));
		rack.AddChild(GelOrb(new Vector3(0, 0.35f, 0.75f), 0.36f, Load.AccentColor));
		decors.AddChild(rack);
		_signatures["load"] = (rack, (t, dt) =>
			rack.Rotation = new Vector3(0, Mathf.Sin(t * 0.5f) * 0.3f, 0));

		// settings: chrome gear face-on with an orange orb at the hub.
		var settings = new Node3D();
		var gear = new Node3D();
		gear.AddChild(ChromeMesh(new CylinderMesh { TopRadius = 0.9f, BottomRadius = 0.9f, Height = 0.3f, RadialSegments = 32 }, default, new Vector3(90, 0, 0)));
		for (int i = 0; i < 8; i++)
		{
			float a = i * Mathf.Tau / 8f;
			gear.AddChild(ChromeMesh(new BoxMesh { Size = new Vector3(0.26f, 0.45f, 0.3f) },
				new Vector3(Mathf.Sin(a) * 1.02f, Mathf.Cos(a) * 1.02f, 0),
				new Vector3(0, 0, -Mathf.RadToDeg(a))));
		}
		settings.AddChild(gear);
		settings.AddChild(GelOrb(new Vector3(0, 0, 0.4f), 0.36f, Settings.AccentColor));
		decors.AddChild(settings);
		_signatures["settings"] = (settings, (t, dt) => gear.Rotate(Vector3.Forward, 0.7f * dt));

		// credits: gold gel orb wearing a chrome saturn ring.
		var disc = new Node3D();
		disc.AddChild(GelOrb(Vector3.Zero, 0.5f, Credits.AccentColor));
		var ring = ChromeMesh(new TorusMesh { InnerRadius = 0.75f, OuterRadius = 0.92f }, default, new Vector3(70, 0, 10));
		disc.AddChild(ring);
		decors.AddChild(disc);
		_signatures["credits"] = (disc, (t, dt) => ring.Rotate(Vector3.Up, 0.5f * dt));

		// about: faceted chrome gem with a teal orb orbiting it.
		var gemNode = new Node3D();
		var gem = new Node3D();
		gem.AddChild(ChromeMesh(new CylinderMesh { TopRadius = 0f, BottomRadius = 0.7f, Height = 0.8f, RadialSegments = 6 }, new Vector3(0, 0.4f, 0)));
		gem.AddChild(ChromeMesh(new CylinderMesh { TopRadius = 0.7f, BottomRadius = 0f, Height = 0.8f, RadialSegments = 6 }, new Vector3(0, -0.4f, 0)));
		gemNode.AddChild(gem);
		var tealOrb = GelOrb(new Vector3(1.0f, 0.5f, 0.3f), 0.26f, About.AccentColor);
		gemNode.AddChild(tealOrb);
		decors.AddChild(gemNode);
		_signatures["about"] = (gemNode, (t, dt) =>
		{
			gem.Rotate(Vector3.Up, 0.6f * dt);
			tealOrb.Position = new Vector3(
				Mathf.Sin(t * 0.8f) * 1.0f,
				0.5f + Mathf.Sin(t * 1.3f) * 0.2f,
				Mathf.Cos(t * 0.8f) * 0.6f);
		});

		SetSignature("main");
	}

	private MeshInstance3D ChromeMesh(Mesh mesh, Vector3 pos = default, Vector3 rotDeg = default)
	{
		var mat = new ShaderMaterial { Shader = _chromeShader };
		_chromeMats.Add(mat);
		return new MeshInstance3D
		{
			Mesh = mesh,
			Position = pos,
			RotationDegrees = rotDeg,
			MaterialOverride = mat,
		};
	}

	/// <summary>Bright unshaded sphere + tinted glow plate: the colored heart
	/// of each signature shape.</summary>
	private Node3D GelOrb(Vector3 pos, float r, Color tint)
	{
		var node = new Node3D { Position = pos };
		node.AddChild(new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = r, Height = r * 2, RadialSegments = 48 },
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = new Color(
					Mathf.Min(tint.R * 1.3f + 0.2f, 1f),
					Mathf.Min(tint.G * 1.3f + 0.2f, 1f),
					Mathf.Min(tint.B * 1.3f + 0.2f, 1f), 1f),
			},
		});
		node.AddChild(new MeshInstance3D
		{
			Mesh = new PlaneMesh { Size = new Vector2(r * 5f, r * 5f) },
			Position = new Vector3(0, 0, -0.05f),
			RotationDegrees = new Vector3(90, 0, 0),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoTexture = MakeGlowTexture(),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				AlbedoColor = new Color(tint.R, tint.G, tint.B, 0.55f),
			},
		});
		return node;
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

		// Gel orbs tinted by the live palette accent - color pops among the chrome.
		Floater(AccentOrb(0.30f, new Vector3(-1.9f, 2.9f, -6f)), 0.5f, 0f);
		Floater(AccentOrb(0.24f, new Vector3(5.4f, 0.4f, -7f)), 0.6f, 0f);
		Floater(AccentOrb(0.20f, new Vector3(-5.2f, -1.7f, -4.5f)), 0.7f, 0f);
	}

	/// <summary>Unshaded accent sphere; its color tracks the palette every frame.</summary>
	private MeshInstance3D AccentOrb(float r, Vector3 pos)
	{
		var mat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		_accentStdMats.Add(mat);
		return new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = r, Height = r * 2, RadialSegments = 32 },
			Position = pos,
			MaterialOverride = mat,
		};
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
		foreach (var mat in _chromeMats)
			mat.SetShaderParameter("accent_tint", AccentCurrent);

		// Lens flare rides the palette horizon.
		Color flareTint = _current.HorizonColor.Lerp(Colors.White, 0.5f);
		foreach (var (mat, alpha) in _flareMats)
			mat.AlbedoColor = new Color(flareTint, alpha);

		// Gel orbs ride the palette accent.
		Color a = AccentCurrent;
		Color orbTint = new(
			Mathf.Min(a.R * 1.25f + 0.2f, 1f),
			Mathf.Min(a.G * 1.25f + 0.2f, 1f),
			Mathf.Min(a.B * 1.25f + 0.2f, 1f));
		foreach (var mat in _accentStdMats)
			mat.AlbedoColor = orbTint;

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

		if (_signatures.TryGetValue(_activeSignature, out var sig))
			sig.Animate(t, dt);

		if (_bigRing != null)
		{
			_bigRing.Rotate(Vector3.Forward, 0.05f * dt);
			_bigRing.GlobalPosition = new Vector3(0, 0.3f + Mathf.Sin(t * 0.4f) * 0.15f, -11f);
		}
	}

	private static MenuPalette LerpPalette(MenuPalette a, MenuPalette b, float f) => new(
		a.Top.Lerp(b.Top, f),
		a.Horizon.Lerp(b.Horizon, f),
		a.Accent.Lerp(b.Accent, f));
}
