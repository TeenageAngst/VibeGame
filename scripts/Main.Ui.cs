using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// HUD: the per-frame label/bar refresh and the shared modal-panel
/// style. The hint line is the live prompt for what E does right now.
public partial class Main : Node2D
{
	private static StyleBoxFlat PanelStyle() => new()
	{
		BgColor = new Color(0.08f, 0.08f, 0.10f, 0.92f),
		BorderColor = new Color(0.62f, 0.56f, 0.72f)
	};

	private void UpdateUi()
	{
		_energyLabel.Text = $"Energy: {_energy} / {MaxEnergy}  |  Gold: {_gold}g  |  Seeds: {_seeds}  |  Strange seeds: {_strangeSeeds}";
		_areaLabel.Text = $"Area: {CurrentAreaName()}" + (ExoticGateOpen() ? "" : "  |  Exotic grove: locked (Influence 25)");
		_resourcesLabel.Text = $"Wood: {_wood}  ·  Berries: {_berries}  ·  Stone: {_stone}  ·  Ore: {_ore}  ·  Meals: {_meals}  ·  Fertiliser: {_fertiliser}  ·  Preserves: {_preserves}";
		var helper = TamedHelper();
		_helperLabel.Text = helper != null
			? $"Helper: tamed {helper.Name} — harvests ready plots (every 10s)  ·  Hoe: {(_hasSturdyHoe ? "sturdy (+1 harvest)" : "plain")}"
			: $"Helper: none — feed a wild critter a strange corn (T)  ·  Hoe: {(_hasSturdyHoe ? "sturdy (+1 harvest)" : "plain")}";
		_influenceLabel.Text = $"Influence: {_influence} / {Influence.Max} — {Influence.TierName(_influenceTier)}";
		_influenceBar.Value = _influence;
		var ready = 0;
		var growing = 0;
		foreach (var plot in _plots)
		{
			if (plot.State == PlotState.Ready) ready++;
			if (plot.State == PlotState.Growing) growing++;
		}
		var aliveCount = 0;
		foreach (var critter in _critters)
			if (critter.Alive) aliveCount++;
		var msg = string.IsNullOrEmpty(_lastMessage) ? "" : $"  |  {_lastMessage}";
		_statusLabel.Text = $"Plots: {ready} ready, {growing} growing  |  Bag: {_corn} corn, {_exoticCorn} strange corn  |  Critters: {aliveCount}/{_critters.Count} alive{msg}";
		_swingLabel.Text = _swingCooldown > 0
			? $"Swing: {_swingCooldown:F1}s (Space)"
			: "Swing: READY (Space)";

		// The hint line is the live prompt for what E does right now.
		if (_shopOpen)
		{
			_hintLabel.Text = "Shop: 1 / 2 / 3 buy · S sell · Esc close";
			UpdateShopUi();
		}
		else if (_craftOpen)
		{
			_hintLabel.Text = _influenceTier >= Influence.PreservesTier
				? "Craft: 1 / 2 / 3 / 4 / 5 craft · Esc close"
				: "Craft: 1 / 2 / 3 / 5 craft · Esc close";
			UpdateCraftUi();
		}
		else if (_talkingNpc != null)
		{
			_hintLabel.Text = "E next line · Esc close · walk away to end the chat";
		}
		else
		{
			var npc = NearestNpc();
			_hintLabel.Text = npc != null
				? $"E talk to {npc.Name} ({npc.Role}) · Q sell · B buy seed (5g) · R eat · C craft · Space swing · Esc quit"
				: "Arrows/WASD move · E talk / plant / harvest / gather · Q sell · B buy seed (5g) · R eat · C craft · F eat · G fertilise · T tame · Space swing · Esc quit";
		}
	}
}
