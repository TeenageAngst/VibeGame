using Godot;

namespace VibeGame;

/// <summary>
/// Minimal isometric farm skeleton: move around, plant/harvest one plot,
/// manage a basic energy bar. Intentionally simple so the feel can be
/// playtested and iterated on (DDT) before systems are expanded.
/// </summary>
public partial class Main : Node2D
{
	private const float Speed = 180f;
	private const int MaxEnergy = 100;
	private const int PlantEnergyCost = 5;
	private const int HarvestEnergyCost = 5;
	private const double GrowSeconds = 5.0; // placeholder; tune after playtesting

	// Isometric grid sizing for Kenney 256x512 tiles (diamond is 256x128).
	private const int TileW = 256;
	private const int TileH = 128;

	private enum PlotState { Empty, Growing, Ready }

	private PlotState _plot = PlotState.Empty;
	private double _growthTimer;

	private int _energy = MaxEnergy;
	private int _corn;
	private int _seeds = 1;

	private CharacterBody2D _player = null!;
	private Sprite2D _plotSprite = null!;
	private Sprite2D _cropSprite = null!;
	private Node2D _ground = null!;
	private Label _energyLabel = null!;
	private Label _statusLabel = null!;
	private string _lastMessage = "";

	private Texture2D _texDirt = null!;
	private Texture2D _texFarmland = null!;
	private Texture2D _texYoung = null!;
	private Texture2D _texGrown = null!;

	public override void _Ready()
	{
		_player = GetNode<CharacterBody2D>("World/Player");
		_plotSprite = GetNode<Sprite2D>("World/Plot");
		_cropSprite = GetNode<Sprite2D>("World/Plot/Crop");
		_ground = GetNode<Node2D>("World/Ground");
		_energyLabel = GetNode<Label>("UI/HUD/Panel/VBox/Energy");
		_statusLabel = GetNode<Label>("UI/HUD/Panel/VBox/Status");

		_texDirt = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/dirt_E.png");
		_texFarmland = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/dirtFarmland_E.png");
		_texYoung = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/cornYoung_E.png");
		_texGrown = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/corn_E.png");

		BuildGround();
		SyncPlotVisual();
		UpdateUi();
	}

	public override void _PhysicsProcess(double delta)
	{
		HandleMove();
		HandleGrowth(delta);
		UpdateUi();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;
		if (!IsNearPlot()) return;

		if (key.Keycode == Key.E) TryPlantOrHarvest();
		if (key.Keycode == Key.R) TryEat();
	}

	private void BuildGround()
	{
		// Small 4x4 isometric farm patch. The plot sits at grid (1,1).
		for (var gy = 0; gy < 4; gy++)
		{
			for (var gx = 0; gx < 4; gx++)
			{
				// Skip (1,1) - that's the plot tile (placed in scene).
				if (gx == 1 && gy == 1) continue;
				var tile = new Sprite2D
				{
					Texture = _texDirt,
					Position = GridToWorld(gx, gy),
					Centered = false,
					Offset = TileOffset()
				};
				_ground.AddChild(tile);
			}
		}

		// Position plot and a couple of decorations on the grid.
		_plotSprite.Position = GridToWorld(1, 1);
		_plotSprite.Texture = _texFarmland;
		_plotSprite.Centered = false;
		_plotSprite.Offset = TileOffset();

		_cropSprite.Texture = _texYoung;
		_cropSprite.Centered = false;
		_cropSprite.Offset = TileOffset();
		_cropSprite.Position = Vector2.Zero;

		// Nudge decor relative to grid for a bit of life.
		var sack = GetNode<Sprite2D>("World/DecorSack");
		sack.Position = GridToWorld(0, 0) + new Vector2(30, -10);
		sack.Centered = false;
		sack.Offset = TileOffset();

		var hay = GetNode<Sprite2D>("World/DecorHay");
		hay.Position = GridToWorld(3, 2) + new Vector2(10, -10);
		hay.Centered = false;
		hay.Offset = TileOffset();

		// Start player near the plot.
		_player.Position = GridToWorld(2, 2);
	}

	private static Vector2 GridToWorld(int gx, int gy)
	{
		// Standard 2:1 isometric projection.
		var x = (gx - gy) * (TileW / 2);
		var y = (gx + gy) * (TileH / 2);
		return new Vector2(x, y);
	}

	// Offset places the tile's ground-diamond center at the node position.
	// For a 256x512 Kenney tile, the diamond center sits around y=384 from image top.
	private static Vector2 TileOffset() => new(-128, -384);

	private void HandleMove()
	{
		var dir = Input.GetVector("ui_left", "ui_right", "ui_up", "ui_down");
		// WASD fallback in case ui_* actions aren't mapped as expected.
		if (dir == Vector2.Zero)
		{
			var x = (Input.IsPhysicalKeyPressed(Key.D) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.A) ? 1 : 0);
			var y = (Input.IsPhysicalKeyPressed(Key.S) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.W) ? 1 : 0);
			dir = new Vector2(x, y);
		}

		_player.Velocity = dir == Vector2.Zero ? Vector2.Zero : dir.Normalized() * Speed;
		_player.MoveAndSlide();
	}

	private void HandleGrowth(double delta)
	{
		if (_plot != PlotState.Growing) return;
		_growthTimer -= delta;
		if (_growthTimer <= 0)
		{
			_plot = PlotState.Ready;
			SyncPlotVisual();
			Flash("Corn is ready! Press E to harvest.");
		}
	}

	private void TryPlantOrHarvest()
	{
		switch (_plot)
		{
			case PlotState.Empty:
				if (_seeds <= 0) { Flash("No seeds."); return; }
				if (!SpendEnergy(PlantEnergyCost)) return;
				_seeds--;
				_plot = PlotState.Growing;
				_growthTimer = GrowSeconds;
				SyncPlotVisual();
				Flash("Planted a corn seed.");
				break;
			case PlotState.Ready:
				if (!SpendEnergy(HarvestEnergyCost)) return;
				_plot = PlotState.Empty;
				_corn++;
				SyncPlotVisual();
				Flash("Harvested corn.");
				break;
			case PlotState.Growing:
				Flash("It's still growing...");
				break;
		}
	}

	private void TryEat()
	{
		if (_corn <= 0) { Flash("No corn to eat."); return; }
		_corn--;
		_seeds++; // "using it yields seeds"
		_energy = Mathf.Min(MaxEnergy, _energy + 25);
		Flash("Ate corn (+energy, +1 seed).");
	}

	private bool SpendEnergy(int amount)
	{
		if (_energy < amount)
		{
			Flash("Too tired. Eat something to recover energy.");
			return false;
		}
		_energy -= amount;
		return true;
	}

	private void SyncPlotVisual()
	{
		_plotSprite.Texture = _texFarmland;
		switch (_plot)
		{
			case PlotState.Empty:
				_cropSprite.Visible = false;
				break;
			case PlotState.Growing:
				_cropSprite.Visible = true;
				_cropSprite.Texture = _texYoung;
				break;
			case PlotState.Ready:
				_cropSprite.Visible = true;
				_cropSprite.Texture = _texGrown;
				break;
		}
	}

	private bool IsNearPlot()
	{
		// Compare against the plot's ground point (diamond center).
		var plotCenter = _plotSprite.Position;
		return _player.GlobalPosition.DistanceTo(plotCenter) < 120f;
	}

	private void Flash(string message) => _lastMessage = message;

	private void UpdateUi()
	{
		_energyLabel.Text = $"Energy: {_energy} / {MaxEnergy}";
		var plotText = _plot switch
		{
			PlotState.Empty => "empty",
			PlotState.Growing => $"growing ({Mathf.CeilToInt(_growthTimer)}s)",
			PlotState.Ready => "READY to harvest",
			_ => "?"
		};
		var msg = string.IsNullOrEmpty(_lastMessage) ? "" : $"  |  {_lastMessage}";
		_statusLabel.Text = $"Plot: {plotText} | Bag: {_corn} corn, {_seeds} seeds{msg}";
	}
}
