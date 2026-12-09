using Godot;

namespace VibeGame;

/// <summary>
/// Minimal skeleton: a player can move on a tiny farm, plant/harvest a single plot,
/// and manage a basic energy bar. Intentionally simple so the feel can be
/// playtested and iterated on (DDT) before systems are expanded.
/// </summary>
public partial class Main : Node2D
{
	private const float Speed = 220f;
	private const int MaxEnergy = 100;
	private const int PlantEnergyCost = 5;
	private const int HarvestEnergyCost = 5;
	private const double GrowSeconds = 5.0; // placeholder; tune after playtesting

	private enum PlotState { Empty, Growing, Ready }

	private PlotState _plot = PlotState.Empty;
	private double _growthTimer;

	private int _energy = MaxEnergy;
	private int _pumpkins;
	private int _seeds = 1;

	private ColorRect _player = null!;
	private ColorRect _plotRect = null!;
	private Label _energyLabel = null!;
	private Label _statusLabel = null!;
	private string _lastMessage = "";

	public override void _Ready()
	{
		_player = GetNode<ColorRect>("Player");
		_plotRect = GetNode<ColorRect>("Farm/Plot");
		_energyLabel = GetNode<Label>("UI/HUD/VBox/Energy");
		_statusLabel = GetNode<Label>("UI/HUD/VBox/Status");
		UpdateUi();
	}

	public override void _Process(double delta)
	{
		HandleMove(delta);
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

	private void HandleMove(double delta)
	{
		var dir = Input.GetVector("ui_left", "ui_right", "ui_up", "ui_down");
		// WASD fallback in case ui_* actions aren't mapped as expected.
		if (dir == Vector2.Zero)
		{
			var x = (Input.IsPhysicalKeyPressed(Key.D) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.A) ? 1 : 0);
			var y = (Input.IsPhysicalKeyPressed(Key.S) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.W) ? 1 : 0);
			dir = new Vector2(x, y);
		}

		if (dir != Vector2.Zero)
			_player.Position += dir.Normalized() * Speed * (float)delta;
	}

	private void HandleGrowth(double delta)
	{
		if (_plot != PlotState.Growing) return;
		_growthTimer -= delta;
		if (_growthTimer <= 0)
		{
			_plot = PlotState.Ready;
			_plotRect.Color = new Color("e08a2e"); // ripe pumpkin color (placeholder)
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
				_plotRect.Color = new Color("6b8e4e"); // growing
				Flash("Planted a pumpkin seed.");
				break;
			case PlotState.Ready:
				if (!SpendEnergy(HarvestEnergyCost)) return;
				_plot = PlotState.Empty;
				_plotRect.Color = new Color("734d2e"); // bare soil
				_pumpkins++;
				Flash("Harvested a pumpkin.");
				break;
			case PlotState.Growing:
				Flash("It's still growing...");
				break;
		}
	}

	private void TryEat()
	{
		if (_pumpkins <= 0) { Flash("No pumpkins to eat."); return; }
		_pumpkins--;
		_seeds++; // "using it yields seeds"
		_energy = Mathf.Min(MaxEnergy, _energy + 25);
		Flash("Ate a pumpkin (+energy, +1 seed).");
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

	private bool IsNearPlot()
	{
		var playerCenter = _player.GlobalPosition + _player.Size / 2;
		var plotRect = new Rect2(_plotRect.GlobalPosition, _plotRect.Size);
		return plotRect.Grow(24).HasPoint(playerCenter);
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
		_statusLabel.Text = $"Plot: {plotText} | Bag: {_pumpkins} pumpkins, {_seeds} seeds{msg}";
	}
}
