using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// One menu element. Bar style (the reference's chrome bars): chrome backing
/// plate, sphere end caps, accent under-strip, radial glow plate, and a
/// selection motion lerped per-frame (slide +x/+z, scale 1.055, glow pulse,
/// idle bob). Grid style keeps the navy face + icon. Root scale/position are
/// driven from _Process so click bounce and selection never fight tweens.
/// </summary>
public partial class Tile3D : StaticBody3D
{
	private static ImageTexture? _glowTex;

	private MeshInstance3D _face = null!;
	private MeshInstance3D? _icon;
	private StandardMaterial3D _faceMat = null!;
	private StandardMaterial3D? _glowMat;
	private StandardMaterial3D? _stripMat;
	private ShaderMaterial? _chromeMat;
	private Vector3 _basePos;
	private float _focusAmt;
	private float _bounce;
	private float _flash;
	private float _slideT = 10f;
	private float _phase;
	private bool _bar;

	public string LabelText { get; private set; } = "";
	public bool Disabled { get; set; }
	public bool Focused => _focused;
	private bool _focused;

	/// <summary>Current palette accent, pushed each frame by the manager.</summary>
	public Color Accent { get; set; } = new(0f, 0.898f, 1f);

	/// <summary>Optional click behavior (footer pad buttons set this).</summary>
	public Action? ClickAction { get; set; }

	public void Build(string label, Texture2D faceTex, Texture2D? iconTex, bool bar = false, Vector2 faceSize = default)
	{
		LabelText = label;
		_bar = bar;
		_phase = GD.Randf() * 6.28f;
		if (faceSize == default)
			faceSize = bar ? new Vector2(2.7f, 0.62f) : new Vector2(1.6f, 0.8f);

		if (bar)
		{
			// Chunky chrome body the face plate is mounted on.
			_chromeMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_chrome.gdshader") };
			AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(faceSize.X + 0.28f, faceSize.Y + 0.16f, 0.22f) },
				Position = new Vector3(0, 0, -0.13f),
				MaterialOverride = _chromeMat,
			});

			// Corner rivets holding the plate down.
			foreach (float sx in new[] { -1f, 1f })
				foreach (float sy in new[] { -1f, 1f })
					AddChild(new MeshInstance3D
					{
						Mesh = new SphereMesh { Radius = 0.05f, Height = 0.1f, RadialSegments = 16 },
						Position = new Vector3(sx * (faceSize.X / 2f - 0.04f), sy * (faceSize.Y / 2f - 0.02f), 0.02f),
						MaterialOverride = _chromeMat,
					});

			// Chrome sphere end caps.
			foreach (float sx in new[] { -1f, 1f })
			{
				AddChild(new MeshInstance3D
				{
					Mesh = new SphereMesh { Radius = faceSize.Y * 0.30f, Height = faceSize.Y * 0.60f, RadialSegments = 32 },
					Position = new Vector3(sx * (faceSize.X / 2f + 0.12f), 0, -0.06f),
					MaterialOverride = _chromeMat,
				});
			}

			_glowTex ??= MenuWorld.MakeGlowTexture();
			_glowMat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoTexture = _glowTex,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				AlbedoColor = new Color(Accent.R, Accent.G, Accent.B, 0f),
			};
			AddChild(MakeQuad(faceSize.X + 0.9f, faceSize.Y + 0.8f, new Vector3(0, 0, -0.30f), null, _glowMat));

			_stripMat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoColor = Accent,
			};
			AddChild(MakeQuad(faceSize.X * 0.9f, 0.07f, new Vector3(0, -faceSize.Y / 2f - 0.10f, 0.02f), null, _stripMat));

			RotationDegrees = new Vector3(-8, 0, 0);
		}

		_faceMat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoTexture = faceTex,
		};
		_face = MakeQuad(faceSize.X, faceSize.Y, Vector3.Zero, null, _faceMat);
		AddChild(_face);

		if (iconTex != null)
		{
			float aspect = iconTex.GetWidth() / (float)iconTex.GetHeight();
			float iconH = faceSize.Y * 0.7f;
			float iconW = Mathf.Min(iconH * aspect, faceSize.X * 0.4f);
			var iconMat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoTexture = iconTex,
				Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
				AlphaScissorThreshold = 0.5f,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
			_icon = MakeQuad(iconW, iconH, new Vector3(-faceSize.X / 2f + iconW / 2f + 0.12f, 0, 0.02f), null, iconMat);
			AddChild(_icon);
		}

		AddChild(new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = new Vector3(faceSize.X, faceSize.Y, 0.25f) },
		});
	}

	public void SetBase(Vector3 position) => _basePos = position;

	public void SetFocused(bool on)
	{
		if (Disabled && on) return;
		_focused = on;
	}

	/// <summary>Click feedback: a decaying scale spike.</summary>
	public void Bounce() => _bounce = 1f;

	/// <summary>Disabled click: decaying red tint on the face.</summary>
	public void FlashDisabled() => _flash = 1f;

	/// <summary>Reference slide-in: bars enter from the left with easeOutBack.</summary>
	public void BeginSlide(float delay) => _slideT = -delay;

	private static float BackOut(float p)
	{
		const float c1 = 1.70158f;
		const float c3 = c1 + 1f;
		float q = p - 1f;
		return 1f + c3 * q * q * q + c1 * q * q;
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		float t = (float)Time.GetTicksMsec() / 1000f;

		_focusAmt = Mathf.Lerp(_focusAmt, _focused ? 1f : 0f, 1f - Mathf.Exp(-10f * dt));
		_bounce = Mathf.Lerp(_bounce, 0f, 1f - Mathf.Exp(-6f * dt));
		_flash = Mathf.Lerp(_flash, 0f, 1f - Mathf.Exp(-4f * dt));

		// Reference selection motion: slide +x/+z, scale 1.055, bob when idle.
		float bob = Mathf.Sin(t * 1.7f + _phase) * 0.045f * (1f - _focusAmt * 0.6f);

		// Slide-in from the left with easeOutBack overshoot.
		float slideX = 0f;
		if (_slideT < 1f)
		{
			_slideT += dt;
			float p = Mathf.Clamp(_slideT / 0.4f, 0f, 1f);
			slideX = -1.6f * (1f - BackOut(p));
		}

		Position = _basePos + new Vector3(slideX + 0.38f * _focusAmt, bob, 0.55f * _focusAmt);
		Scale = Vector3.One * (1f + 0.055f * _focusAmt + 0.15f * _bounce);

		// Face tint: focus brighten, disabled flash red.
		float bright = 1f + 0.35f * _focusAmt;
		Color face = new Color(bright, bright, bright, 1f);
		if (_flash > 0.01f)
			face = face.Lerp(new Color(1.6f, 0.7f, 0.7f, 1f), _flash);
		_faceMat.AlbedoColor = face;

		if (_glowMat != null)
		{
			float a = _focusAmt * (0.34f + Mathf.Sin(t * 5f) * 0.10f);
			_glowMat.AlbedoColor = new Color(Accent.R, Accent.G, Accent.B, a);
		}
		if (_stripMat != null)
		{
			// Emissive under-strip: 0.7 idle to 2.8 selected (reference).
			float e = 0.7f + 2.1f * _focusAmt;
			_stripMat.AlbedoColor = new Color(Accent.R * e, Accent.G * e, Accent.B * e, 1f);
		}
		// Chrome body absorbs the screen's accent like the rest of the world.
		_chromeMat?.SetShaderParameter("accent_tint", Accent);
	}

	private static MeshInstance3D MakeQuad(float w, float h, Vector3 pos, ShaderMaterial? shader, StandardMaterial3D? mat)
	{
		var mi = new MeshInstance3D
		{
			Mesh = new PlaneMesh { Size = new Vector2(w, h) },
			Position = pos,
			RotationDegrees = new Vector3(90, 0, 0), // face +Z (toward camera)
		};
		mi.MaterialOverride = (Material?)shader ?? mat;
		return mi;
	}
}

/// <summary>
/// Builds and navigates tile layouts under a MenuWorld anchor: chrome bars
/// (rows) or navy grid tiles. Faces are baked async; tiles cascade in with
/// the reference's 0.09s stagger and easeOutBack.
/// </summary>
public partial class MenuTiles3D : Node3D
{
	private readonly List<Tile3D> _tiles = new();
	private int _selected = -1;
	private int _columns; // 0 = rows layout

	public IReadOnlyList<Tile3D> Tiles => _tiles;

	public Tile3D? Focused =>
		_selected >= 0 && _selected < _tiles.Count ? _tiles[_selected] : null;

	public int IndexOf(Tile3D tile) => _tiles.IndexOf(tile);

	public void SetAccent(Color accent)
	{
		foreach (var t in _tiles) t.Accent = accent;
	}

	public void Clear()
	{
		foreach (var t in _tiles) t.QueueFree();
		_tiles.Clear();
		_selected = -1;
		_columns = 0;
	}

	public async Task BuildRowsAsync(MenuBaker baker, (string Label, bool Disabled, string Sub, Action Action)[] rows, float spacing = 0.85f)
	{
		Clear();
		float startY = (rows.Length - 1) * spacing * 0.5f;
		for (int i = 0; i < rows.Length; i++)
		{
			var face = await baker.BakeAsync(rows[i].Label, FaceStyle.BarLabel, rows[i].Sub);
			var tile = new Tile3D();
			tile.Build(rows[i].Label, face, null, bar: true);
			tile.Disabled = rows[i].Disabled;
			tile.ClickAction = rows[i].Action;
			tile.Position = new Vector3(0, startY - i * spacing, 0);
			tile.SetBase(tile.Position);
			AddChild(tile);
			_tiles.Add(tile);
			CascadeIn(i);
		}
		SetSelected(FirstEnabled(0));
	}

	public async Task BuildGridAsync(MenuBaker baker, (string Label, string Icon)[] items, int columns = 4, float spacingX = 1.95f, float spacingY = 1.2f)
	{
		Clear();
		_columns = columns;
		int rowCount = (items.Length + columns - 1) / columns;
		for (int i = 0; i < items.Length; i++)
		{
			int col = i % columns;
			int row = i / columns;
			var face = await baker.BakeAsync(items[i].Label, FaceStyle.NavyLabel, null, iconLeft: true);
			var icon = GD.Load<Texture2D>(items[i].Icon);
			var tile = new Tile3D();
			tile.Build(items[i].Label, face, icon);
			tile.Position = new Vector3(
				(col - (columns - 1) * 0.5f) * spacingX,
				((rowCount - 1) * 0.5f - row) * spacingY,
				0);
			tile.SetBase(tile.Position);
			AddChild(tile);
			_tiles.Add(tile);
			CascadeIn(i);
		}
		SetSelected(0);
	}

	public void SetSelected(int index)
	{
		if (index < 0 || index >= _tiles.Count) return;
		if (_selected >= 0 && _selected < _tiles.Count && _selected != index)
			_tiles[_selected].SetFocused(false);
		_selected = index;
		_tiles[index].SetFocused(true);
	}

	public void MoveVertical(int dir)
	{
		if (_tiles.Count == 0) return;
		int step = _columns > 0 ? _columns : 1;
		SetSelected(FirstEnabled((_selected + dir * step + _tiles.Count * 4) % _tiles.Count));
	}

	public void MoveHorizontal(int dir)
	{
		if (_columns == 0 || _tiles.Count == 0) return;
		SetSelected(FirstEnabled((_selected + dir + _tiles.Count) % _tiles.Count));
	}

	private int FirstEnabled(int start)
	{
		int n = _tiles.Count;
		for (int i = 0; i < n; i++)
		{
			int idx = (start + i) % n;
			if (!_tiles[idx].Disabled) return idx;
		}
		return start;
	}

	private void CascadeIn(int index) => _tiles[index].BeginSlide(0.09f * index);
}
