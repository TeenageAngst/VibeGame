using System;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// PROTOTYPE // DEMO - standalone Y2K menu vibe test in the reference demo's
/// style: chrome bars on a Bryce checkerboard world, per-screen palette
/// crossfades, chrome title + PRESS START banner, CRT scanlines, and a flash
/// on state change. Nothing here is wired into the game; the reusable pieces
/// (MenuWorld, MenuTiles3D, MenuBaker, TorusKnotMesh) carry forward.
/// </summary>
public partial class MenuDemo : Node3D
{
	private enum DemoState { Menu, Grid, Showcase }

	private MenuWorld _world = null!;
	private MenuTiles3D _tiles = null!;
	private MenuBaker _baker = null!;
	private readonly System.Collections.Generic.List<Tile3D> _footer = new();
	private MeshInstance3D _banner = null!;
	private ColorRect _flash = null!;
	private Label _stateLabel = null!;
	private DemoState _state = DemoState.Menu;
	private bool _busy;

	// Load Game is deliberately disabled - shows the dimmed non-selectable state.
	private static readonly (string Label, bool Disabled, string Sub)[] MenuRows =
	{
		("New Game", false, "start a fresh save"),
		("Load Game", true, "memory card · slot 1"),
		("Exit", false, "see you soon"),
	};

	private static readonly (string Label, string Icon)[] GridItems =
	{
		("Corn I",      "res://art/_generated/clean/comfy-crop-corn-stage1.png"),
		("Corn II",     "res://art/_generated/clean/comfy-crop-corn-stage2.png"),
		("Corn III",    "res://art/_generated/clean/comfy-crop-corn-stage3.png"),
		("Corn IV",     "res://art/_generated/clean/comfy-crop-corn-stage4.png"),
		("Barn",        "res://art/buildings/barn/views/barn-layered-open-B-full-256.png"),
		("Blacksmith",  "res://art/buildings/blacksmith/views/blacksmith-view1.png"),
		("Workshop",    "res://art/buildings/workshop/views/workshop-view1.png"),
		("Open Door",   "res://art/buildings/workshop/views/workshop-v1-opendoor-final.png"),
		("Farm",        "res://art/terrain/views/ground-farm-cute.png"),
		("Diablo",      "res://art/terrain/views/ground-farm-diablo.png"),
		("Fantasy",     "res://art/terrain/views/ground-farm-fantasy.png"),
		("Scifi",       "res://art/terrain/views/ground-farm-scifi.png"),
	};

	private Tile3D? _footerHover;

	public override async void _Ready()
	{
		try
		{
			_world = new MenuWorld { Name = "World" };
			AddChild(_world);

			_tiles = new MenuTiles3D { Name = "Tiles" };
			_world.TileAnchor.AddChild(_tiles);

			_baker = new MenuBaker { Name = "Baker" };
			AddChild(_baker);

			BuildHud();
			await BuildTitleAndBanner();
			await BuildFooterPad();
			await GotoState(DemoState.Menu);
		}
		catch (Exception e)
		{
			GD.PrintErr("[MenuDemo] boot failed: ", e);
		}
	}

	private async Task BuildTitleAndBanner()
	{
		var titleTex = await _baker.BakeAsync("VIBEGAME", FaceStyle.ChromeTitle, "Y2K MENU SYSTEM · DEMO DISC");
		var titleMat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoTexture = titleTex,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		var title = new MeshInstance3D
		{
			Name = "Title",
			Mesh = new PlaneMesh { Size = new Vector2(5.2f, 1.62f) },
			Position = new Vector3(-2.4f, 2.5f, -2.0f),
			RotationDegrees = new Vector3(90, 0, 0),
			MaterialOverride = titleMat,
		};
		AddChild(title);

		var bannerTex = await _baker.BakeAsync("PRESS START", FaceStyle.ChromeBanner);
		_banner = new MeshInstance3D
		{
			Name = "Banner",
			Mesh = new PlaneMesh { Size = new Vector2(3.0f, 0.75f) },
			Position = new Vector3(0.75f, -1.5f, -1.1f),
			RotationDegrees = new Vector3(90, 0, 0),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoTexture = bannerTex,
			},
		};
		AddChild(_banner);
	}

	private async Task BuildFooterPad()
	{
		var labels = new[] { "PREV", "NEXT", "SELECT", "BACK", "DnB" };
		Action[] actions =
		{
			() => _tiles.MoveVertical(-1),
			() => _tiles.MoveVertical(1),
			() => ActivateSelected(),
			() => { if (_state != DemoState.Menu) _ = GotoState(DemoState.Menu); },
			() => GD.Print("[MenuDemo] DnB track pending - ComfyUI back burner"),
		};
		for (int i = 0; i < labels.Length; i++)
		{
			var face = await _baker.BakeAsync(labels[i], FaceStyle.BarLabel);
			var tile = new Tile3D();
			tile.Build(labels[i], face, null, bar: true, faceSize: new Vector2(1.05f, 0.36f));
			tile.Position = new Vector3(-2.4f + i * 1.2f, -2.55f, -1.5f);
			tile.SetBase(tile.Position);
			AddChild(tile);
			_footer.Add(tile);
			tile.ClickAction = actions[i];
		}
	}

	private void BuildHud()
	{
		var hud = new CanvasLayer { Name = "Hud", Layer = 10 };
		AddChild(hud);
		var cyan = new Color(0.55f, 0.85f, 0.95f);

		var topLeft = new Label
		{
			Text = "● MEMORY CARD · 8 MB",
			Position = new Vector2(16, 14),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		topLeft.AddThemeFontSizeOverride("font_size", 20);
		topLeft.AddThemeColorOverride("font_color", cyan);
		hud.AddChild(topLeft);

		_stateLabel = new Label
		{
			Position = new Vector2(940, 14),
			Size = new Vector2(324, 30),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_stateLabel.AddThemeFontSizeOverride("font_size", 20);
		_stateLabel.AddThemeColorOverride("font_color", cyan);
		hud.AddChild(_stateLabel);

		var line1 = new Label
		{
			Text = "SOUND ON · HEADPHONES RECOMMENDED",
			Position = new Vector2(390, 636),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		line1.AddThemeFontSizeOverride("font_size", 18);
		line1.AddThemeColorOverride("font_color", cyan);
		hud.AddChild(line1);

		var line2 = new Label
		{
			Text = "CLICK THE CHROME BARS · ARROW KEYS + ENTER WORK TOO",
			Position = new Vector2(340, 664),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		line2.AddThemeFontSizeOverride("font_size", 18);
		line2.AddThemeColorOverride("font_color", cyan);
		hud.AddChild(line2);

		// CRT scanline overlay.
		var crt = new CanvasLayer { Name = "Crt", Layer = 30 };
		AddChild(crt);
		var scanRect = new ColorRect
		{
			Size = new Vector2(1280, 720),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = Colors.White,
		};
		scanRect.Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_scanlines.gdshader") };
		crt.AddChild(scanRect);

		// Screen-change flash.
		var flashLayer = new CanvasLayer { Name = "Flash", Layer = 31 };
		AddChild(flashLayer);
		_flash = new ColorRect
		{
			Size = new Vector2(1280, 720),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = new Color(0.85f, 0.95f, 1f),
			Modulate = new Color(1f, 1f, 1f, 0f),
		};
		flashLayer.AddChild(_flash);
	}

	private static MenuPalette PaletteFor(DemoState state) => state switch
	{
		DemoState.Menu => MenuWorld.Main,
		DemoState.Grid => MenuWorld.NewGame,
		DemoState.Showcase => MenuWorld.Settings,
		_ => MenuWorld.Main,
	};

	private async Task GotoState(DemoState next)
	{
		if (_busy) return;
		_busy = true;
		try
		{
			_state = next;
			UpdateStateLabel();
			_world.SetPalette(PaletteFor(next));
			Flash();
			_world.PunchOut();
			_world.ShowcaseActive = false;
			_tiles.Clear();

			await ToSignal(GetTree().CreateTimer(0.22f), SceneTreeTimer.SignalName.Timeout);

			switch (next)
			{
				case DemoState.Menu:
					await _tiles.BuildRowsAsync(_baker, MenuRows);
					break;
				case DemoState.Grid:
					await _tiles.BuildGridAsync(_baker, GridItems);
					break;
				case DemoState.Showcase:
					_world.ShowcaseActive = true;
					break;
			}
			_world.PunchIn();
		}
		catch (Exception e)
		{
			GD.PrintErr("[MenuDemo] state transition failed: ", e);
		}
		finally
		{
			_busy = false;
		}
	}

	private void UpdateStateLabel() =>
		_stateLabel.Text = _state switch
		{
			DemoState.Menu => "MAIN MENU · 60HZ",
			DemoState.Grid => "ART GRID · 60HZ",
			DemoState.Showcase => "SHOWCASE · 60HZ",
			_ => "MAIN MENU · 60HZ",
		};

	private void Flash()
	{
		_flash.Modulate = new Color(1f, 1f, 1f, 0.5f);
		var tw = CreateTween();
		tw.TweenProperty(_flash, "modulate", new Color(1f, 1f, 1f, 0f), 0.3f);
	}

	public override void _Process(double delta)
	{
		// PRESS START pulse + accent push.
		float t = (float)Time.GetTicksMsec() / 1000f;
		if (_banner != null)
			_banner.Scale = Vector3.One * (1f + Mathf.Sin(t * 2.4f) * 0.03f);
		_tiles.SetAccent(_world.AccentCurrent);
		foreach (var tile in _footer)
			tile.Accent = _world.AccentCurrent;
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is InputEventKey k && k.Pressed && !k.Echo)
		{
			switch (k.Keycode)
			{
				case Key.Key1: _ = GotoState(DemoState.Menu); return;
				case Key.Key2: _ = GotoState(DemoState.Grid); return;
				case Key.Key3: _ = GotoState(DemoState.Showcase); return;
				case Key.Escape:
					if (_state != DemoState.Menu) _ = GotoState(DemoState.Menu);
					return;
			}

			if (_state == DemoState.Showcase && (k.Keycode == Key.Enter || k.Keycode == Key.E || k.Keycode == Key.Space))
			{
				_ = GotoState(DemoState.Menu);
				return;
			}

			if (_state != DemoState.Showcase)
			{
				switch (k.Keycode)
				{
					case Key.Up or Key.W: _tiles.MoveVertical(-1); return;
					case Key.Down or Key.S: _tiles.MoveVertical(1); return;
					case Key.Left or Key.A: _tiles.MoveHorizontal(-1); return;
					case Key.Right or Key.D: _tiles.MoveHorizontal(1); return;
					case Key.Enter or Key.KpEnter or Key.E: ActivateSelected(); return;
				}
			}
		}

		if (_state == DemoState.Showcase)
		{
			if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
				_ = GotoState(DemoState.Menu);
			return;
		}

		if (@event is InputEventMouseMotion motion)
		{
			var tile = RaycastTile(motion.Position);
			if (tile != null && !tile.Disabled && _footer.Contains(tile))
			{
				if (_footerHover != tile)
				{
					_footerHover?.SetFocused(false);
					tile.SetFocused(true);
					_footerHover = tile;
				}
			}
			else if (tile != null && !tile.Disabled)
			{
				int idx = _tiles.IndexOf(tile);
				if (idx >= 0) _tiles.SetSelected(idx);
			}
		}
		else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
		{
			var tile = RaycastTile(click.Position);
			if (tile == null) return;

			if (_footer.Contains(tile))
			{
				tile.Bounce();
				tile.ClickAction?.Invoke();
				return;
			}
			if (tile.Disabled)
			{
				tile.FlashDisabled();
				return;
			}
			int clickIdx = _tiles.IndexOf(tile);
			if (clickIdx >= 0) _tiles.SetSelected(clickIdx);
			ActivateSelected();
		}
	}

	private void ActivateSelected()
	{
		var tile = _tiles.Focused;
		if (tile == null || tile.Disabled) return;
		tile.Bounce();
		if (_state == DemoState.Menu)
			_ = GotoState(DemoState.Grid);
	}

	private Tile3D? RaycastTile(Vector2 mousePos)
	{
		var vp = GetViewport();
		var cam = vp.GetCamera3D();
		if (cam == null) return null;

		var from = cam.ProjectRayOrigin(mousePos);
		var to = from + cam.ProjectRayNormal(mousePos) * 100f;
		var query = PhysicsRayQueryParameters3D.Create(from, to);
		query.CollideWithBodies = true;

		var hit = vp.GetWorld3D().DirectSpaceState.IntersectRay(query);
		if (hit.Count == 0) return null;
		return hit["collider"].AsGodotObject() as Tile3D;
	}
}
