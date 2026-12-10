using Godot;

namespace VibeGame;

/// Crafting actions: the five workbench recipes (crafted from the
/// menu's Craft tab with number keys 1-5), eating a meal or preserves
/// (F) and fertilising a plot (G). The old C panel is gone — the
/// recipe list now renders in Main.Menu.Craft.cs.
public partial class Main : Node2D
{
	// Recipes: 1 hearty meal (1 corn + 2 berries), 2 strange
	// fertiliser (1 strange corn + 1 ore), 3 sturdy hoe (2 ore +
	// 3 wood, one-time — a second hoe is refused, not charged),
	// 4 starlight preserves (1 strange corn + 2 berries — locked
	// until Influence tier 2, feat/tier2), 5 stone mill (2 stone +
	// 2 wood, one-time — corn sells +2g forever, fix/feel).
	private void CraftRecipe(int index)
	{
		switch (index)
		{
			case 1:
				if (_corn < 1 || _berries < 2)
				{
					_craftStatus = "A hearty meal needs 1 corn and 2 berries.";
					GD.Print("[craft] Meal failed: need 1 corn + 2 berries.");
					return;
				}
				_corn--;
				_berries -= 2;
				_meals++;
				_craftStatus = "Crafted a hearty meal. Press F to eat it (+60 energy).";
				GD.Print($"[craft] Crafted hearty meal. Meals now {_meals}.");
				break;
			case 2:
				if (_exoticCorn < 1 || _ore < 1)
				{
					_craftStatus = "Strange fertiliser needs 1 strange corn and 1 ore.";
					GD.Print("[craft] Fertiliser failed: need 1 strange corn + 1 ore.");
					return;
				}
				_exoticCorn--;
				_ore--;
				_fertiliser++;
				_craftStatus = "Crafted strange fertiliser. Press G near a growing plot to use it.";
				GD.Print($"[craft] Crafted strange fertiliser. Fertiliser now {_fertiliser}.");
				break;
			case 3:
				if (_hasSturdyHoe)
				{
					_craftStatus = "You already have the sturdy hoe.";
					GD.Print("[craft] Hoe refused: already owned.");
					return;
				}
				if (_ore < 2 || _wood < 3)
				{
					_craftStatus = "A sturdy hoe needs 2 ore and 3 wood.";
					GD.Print("[craft] Hoe failed: need 2 ore + 3 wood.");
					return;
				}
				_ore -= 2;
				_wood -= 3;
				_hasSturdyHoe = true;
				_craftStatus = "Crafted a sturdy hoe. Every harvest yields +1 from now on.";
				GD.Print("[craft] Crafted sturdy hoe. Harvests now yield +1.");
				break;
			case 4:
				// feat/tier2: the tier-2 unlock. Locked until the
				// farm has changed (Influence 50) — pressing 4
				// early is refused, not charged, like the second hoe.
				if (_influenceTier < Influence.PreservesTier)
				{
					_craftStatus = "The farm hasn't changed enough yet — reach Influence 50.";
					GD.Print("[craft] Preserves refused: Influence tier 2 not reached.");
					return;
				}
				if (_exoticCorn < 1 || _berries < 2)
				{
					_craftStatus = "Starlight preserves need 1 strange corn and 2 berries.";
					GD.Print("[craft] Preserves failed: need 1 strange corn + 2 berries.");
					return;
				}
				_exoticCorn--;
				_berries -= 2;
				_preserves++;
				_craftStatus = "Crafted starlight preserves. Press F to eat them (full energy restore).";
				GD.Print($"[craft] Crafted starlight preserves. Preserves now {_preserves}.");
				break;
			case 5:
				// fix/feel: the stone mill — stone's use. One-time,
				// like the sturdy hoe: a second mill is refused,
				// not charged. 2 stone + 2 wood; corn sells +2g
				// forever (see CornSellPrice, used by Q and shop S).
				if (_hasStoneMill)
				{
					_craftStatus = "You already have the stone mill.";
					GD.Print("[craft] Mill refused: already owned.");
					return;
				}
				if (_stone < 2 || _wood < 2)
				{
					_craftStatus = "A stone mill needs 2 stone and 2 wood.";
					GD.Print("[craft] Mill failed: need 2 stone + 2 wood.");
					return;
				}
				_stone -= 2;
				_wood -= 2;
				_hasStoneMill = true;
				_craftStatus = "Crafted a stone mill. Corn sells for +2g from now on.";
				GD.Print("[craft] Crafted stone mill. Corn now sells +2g.");
				break;
			default:
				return;
		}
		UpdateCraftUi();
	}

	// F eats: starlight preserves first (full restore — the tier-2
	// reward), then a hearty meal (+60), since preserves cost the
	// rarer strange corn and are the better bite.
	private void TryEatMeal()
	{
		if (_preserves > 0)
		{
			_preserves--;
			_energy = MaxEnergy;
			Flash("Ate starlight preserves — full energy, and the dusk tastes of berries.");
			GD.Print($"[craft] Ate starlight preserves. Energy now {_energy}. Preserves now {_preserves}.");
			return;
		}
		if (_meals <= 0)
		{
			Flash("No hearty meals or preserves. Craft one with C (meal: 1 corn + 2 berries).");
			return;
		}
		_meals--;
		_energy = Mathf.Min(MaxEnergy, _energy + MealEnergy);
		Flash($"Ate a hearty meal (+{MealEnergy} energy).");
		GD.Print($"[craft] Ate hearty meal. Energy now {_energy}. Meals now {_meals}.");
	}

	// G uses a strange fertiliser on the nearest growing plot:
	// that crop is ready at once. No growing plot in range, no use.
	private void TryFertilise()
	{
		if (_fertiliser <= 0)
		{
			Flash("No strange fertiliser. Craft one with C (1 strange corn + 1 ore).");
			return;
		}
		Plot? best = null;
		var bestDist = InteractRange;
		foreach (var plot in _plots)
		{
			if (plot.State != PlotState.Growing) continue;
			var d = _player.GlobalPosition.DistanceTo(plot.Sprite.Position);
			if (d < bestDist)
			{
				bestDist = d;
				best = plot;
			}
		}
		if (best == null)
		{
			Flash("No growing crop close enough to fertilise.");
			return;
		}
		_fertiliser--;
		best.State = PlotState.Ready;
		best.Timer = 0;
		SyncPlotVisual(best);
		Flash("Strange fertiliser! The crop ripens all at once.");
		GD.Print($"[craft] Fertilised a {(best.Kind == CropKind.Exotic ? "strange" : "normal")} crop — ready now. Fertiliser now {_fertiliser}.");
	}
}
