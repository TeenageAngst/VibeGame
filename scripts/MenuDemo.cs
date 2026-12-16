using System;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// PROTOTYPE // DEMO - standalone Y2K menu vibe test. Click through three
/// states (option rows / committed-art grid / camera showcase) with mouse or
/// keyboard to test animations, shapes, and vibe. Nothing here is wired into
/// the game; the reusable pieces (MenuWorld, MenuTiles3D, MenuBaker) carry
/// forward into the real build and this scaffold gets thrown away.
/// </summary>
public partial class MenuDemo : Node3D
{
	private enum DemoState { Menu, Grid, Showcase }

	private MenuWorld _world = null!;
	private MenuTiles3D _tiles = null!;
	private MenuBaker _baker = null!;
	private Label _title = null!;
	private DemoState _state = DemoState.Menu;
	private bool _busy;

	// Load Game is deliberately disabled - shows the dimmed non-selectable state.
	private static readonly (string Label, bool Disabled, string? Icon)[] MenuRows =
	{
		("New Game", false, null),
		("Load Game", true, null),
		("Exit", false, null),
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
			await GotoState(DemoState.Menu);
		}
		catch (Exception e)
		{
			GD.PrintErr("[MenuDemo] boot failed: ", e);
		}
	}

	private void BuildHud()
	{
		var hud = new CanvasLayer { Name = "Hud", Layer = 10 };
		AddChild(hud);

		var titleStrip = new Control
		{
			Name = "TitleStrip",
			Size = new Vector2(1280, 60),
			Position = new Vector2(0, 16),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		hud.AddChild(titleStrip);
		var titleCenter = new CenterContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
		titleCenter.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		titleStrip.AddChild(titleCenter);
		_title = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
		_title.AddThemeFontSizeOverride("font_size", 34);
		_title.AddThemeColorOverride("font_color", new Color(0.85f, 0.87f, 0.92f));
		titleCenter.AddChild(_title);

		var hint = new Label
		{
			Name = "Hint",
			Size = new Vector2(900, 40),
			Position = new Vector2(16, 676),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Text = "[1] rows   [2] art grid   [3] showcase   |   click tile or arrows + Enter   |   Esc = rows",
		};
		hint.AddThemeFontSizeOverride("font_size", 20);
		hint.AddThemeColorOverride("font_color", new Color(0.6f, 0.66f, 0.72f));
		hud.AddChild(hint);

		UpdateTitle();
	}

	private void UpdateTitle() =>
		_title.Text = $"Y2K MENU PROTOTYPE  -  {_state}";

	private async Task GotoState(DemoState next)
	{
		if (_busy) return;
		_busy = true;
		try
		{
			_state = next;
			UpdateTitle();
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

	public override void _UnhandledInput(InputEvent @event)
	{
		// State jump keys work everywhere.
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

			// Showcase: any confirming key returns to the rows.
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
			// Showcase: any click returns to the rows.
			if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
				_ = GotoState(DemoState.Menu);
			return;
		}

		if (@event is InputEventMouseMotion motion)
		{
			var tile = RaycastTile(motion.Position);
			if (tile != null && !tile.Disabled)
			{
				int idx = _tiles.IndexOf(tile);
				if (idx >= 0) _tiles.SetSelected(idx);
			}
		}
		else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
		{
			var tile = RaycastTile(click.Position);
			if (tile == null) return;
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
		// Grid-state clicks just bounce - the demo has no deeper flow.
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
