using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// One menu tile: chrome backing plate, baked label face, optional art icon
/// overlaid on the left. A StaticBody3D so the demo's mouse raycast can hit
/// it. Focus = child scale pop + brightened face; the root scale is reserved
/// for the build-in cascade and click bounce so the tweens never fight.
/// </summary>
public partial class Tile3D : StaticBody3D
{
	private MeshInstance3D _backing = null!;
	private MeshInstance3D _face = null!;
	private MeshInstance3D? _icon;
	private StandardMaterial3D _faceMat = null!;
	private bool _focused;

	public string LabelText { get; private set; } = "";
	public bool Disabled { get; set; }
	public bool Focused => _focused;

	public void Build(string label, Texture2D faceTex, Texture2D? iconTex)
	{
		LabelText = label;

		_backing = MakeQuad(1.74f, 0.94f, new Vector3(0, 0, -0.03f),
			new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_chrome.gdshader") }, null);
		AddChild(_backing);

		_faceMat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoTexture = faceTex,
		};
		_face = MakeQuad(1.6f, 0.8f, Vector3.Zero, null, _faceMat);
		AddChild(_face);

		if (iconTex != null)
		{
			float aspect = iconTex.GetWidth() / (float)iconTex.GetHeight();
			float iconH = 0.56f;
			float iconW = Mathf.Min(iconH * aspect, 0.66f);
			var iconMat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoTexture = iconTex,
				Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
				AlphaScissorThreshold = 0.5f,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
			_icon = MakeQuad(iconW, iconH, new Vector3(-0.5f, 0, 0.02f), null, iconMat);
			AddChild(_icon);
		}

		var col = new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = new Vector3(1.6f, 0.8f, 0.25f) },
		};
		AddChild(col);
	}

	public void SetFocused(bool on)
	{
		if (_focused == on) return;
		_focused = on;

		// Glow via albedo color boost (multiplies the face texture; works
		// under unshaded shading).
		_faceMat.AlbedoColor = on ? new Color(1.35f, 1.55f, 1.8f) : Colors.White;

		float childScale = on ? 1.12f : 1f;
		var tw = CreateTween();
		tw.TweenProperty(_face, "scale", Vector3.One * childScale, 0.15f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		tw.Parallel().TweenProperty(_backing, "scale", Vector3.One * childScale, 0.15f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		if (_icon != null)
			tw.Parallel().TweenProperty(_icon, "scale", Vector3.One * childScale, 0.15f)
				.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	/// <summary>Click feedback: a quick root-scale bounce.</summary>
	public void Bounce()
	{
		var tw = CreateTween();
		tw.TweenProperty(this, "scale", Vector3.One * 1.18f, 0.08f)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		tw.TweenProperty(this, "scale", Vector3.One, 0.16f)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
	}

	/// <summary>Clicking a disabled tile: brief red flash, no action.</summary>
	public void FlashDisabled()
	{
		_faceMat.AlbedoColor = new Color(1.6f, 0.7f, 0.7f);
		var tw = CreateTween();
		tw.TweenProperty(_faceMat, "albedo_color", Colors.White, 0.3f);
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
/// Builds and navigates tile layouts under a MenuWorld anchor. Rows (single
/// column, vertical navigation) and grids (N columns, 2D navigation). Build
/// is async because faces are baked; tiles cascade in with a stagger.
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

	public void Clear()
	{
		foreach (var t in _tiles) t.QueueFree();
		_tiles.Clear();
		_selected = -1;
		_columns = 0;
	}

	public async Task BuildRowsAsync(MenuBaker baker, (string Label, bool Disabled, string? Icon)[] rows, float spacing = 1.05f)
	{
		Clear();
		float startY = (rows.Length - 1) * spacing * 0.5f;
		for (int i = 0; i < rows.Length; i++)
		{
			var tile = await MakeTileAsync(baker, rows[i].Label, rows[i].Icon);
			tile.Position = new Vector3(0, startY - i * spacing, 0);
			tile.Disabled = rows[i].Disabled;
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
			var tile = await MakeTileAsync(baker, items[i].Label, items[i].Icon, iconLeft: true);
			tile.Position = new Vector3(
				(col - (columns - 1) * 0.5f) * spacingX,
				((rowCount - 1) * 0.5f - row) * spacingY,
				0);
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

	private async Task<Tile3D> MakeTileAsync(MenuBaker baker, string label, string? iconPath, bool iconLeft = false)
	{
		var face = await baker.BakeAsync(label, iconLeft);
		var icon = iconPath != null ? GD.Load<Texture2D>(iconPath) : null;
		var tile = new Tile3D();
		tile.Build(label, face, icon);
		return tile;
	}

	private void CascadeIn(int index)
	{
		var tile = _tiles[index];
		tile.Scale = Vector3.Zero;
		var tw = CreateTween();
		tw.TweenInterval(0.05f * index);
		tw.TweenProperty(tile, "scale", Vector3.One, 0.28f)
			.SetTrans(Tween.TransitionType.Back)
			.SetEase(Tween.EaseType.Out);
	}
}
