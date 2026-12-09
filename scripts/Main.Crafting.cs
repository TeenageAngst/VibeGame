using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Crafting: the workbench panel (C) — hearty meal, strange fertiliser,
/// sturdy hoe, and (tier 2, feat/tier2) starlight preserves — plus
/// eating a meal or preserves (F) and fertilising a plot (G).
public partial class Main : Node2D
{
	// feat/loop: the workbench. Bram sells seeds and food; he does
	// not sell tools — crafting is the player's own work, done
	// anywhere with C. Same modal shape as the shop (labels only).
	private void BuildCraftPanel()
	{
		_craftPanel = new PanelContainer
		{
			Name = "CraftPanel",
			Visible = false
		};
		// Shifted down from centred, same as the shop: the
		// four-row status bar ends at y≈170.
		_craftPanel.SetAnchorsPreset(Control.LayoutPreset.Center);
		_craftPanel.OffsetLeft = -360;
		_craftPanel.OffsetTop = -170;
		_craftPanel.OffsetRight = 360;
		_craftPanel.OffsetBottom = 230;
		_craftPanel.AddThemeStyleboxOverride("panel", PanelStyle());
		var vbox = new VBoxContainer();
		// fix/ui-pass: a real header (name + quote subtitle) and
		// larger type, matching the shop — the two panels are
		// distinct now, not twins of small text.
		_craftTitle = new Label { Name = "CraftTitle" };
		_craftTitle.AddThemeFontSizeOverride("font_size", 24);
		_craftTitle.AddThemeColorOverride("font_color", new Color(1f, 0.9f, 0.55f));
		_craftSubtitle = new Label { Name = "CraftSubtitle" };
		_craftSubtitle.AddThemeFontSizeOverride("font_size", 18);
		_craftSubtitle.AddThemeColorOverride("font_color", new Color(0.75f, 0.75f, 0.75f));
		_craftItems = new Label { Name = "CraftItems" };
		_craftItems.AddThemeFontSizeOverride("font_size", 20);
		_craftGold = new Label { Name = "CraftGold" };
		_craftGold.AddThemeFontSizeOverride("font_size", 20);
		// fix/ui-pass: the bag line is split in three — one long
		// line ran past the panel's right edge at 1280x720, same
		// as the shop's (ui5 playtest).
		_craftResources = new Label { Name = "CraftResources" };
		_craftResources.AddThemeFontSizeOverride("font_size", 20);
		_craftTools = new Label { Name = "CraftTools" };
		_craftTools.AddThemeFontSizeOverride("font_size", 20);
		_craftMessage = new Label { Name = "CraftMessage" };
		_craftMessage.AddThemeFontSizeOverride("font_size", 20);
		_craftMessage.AddThemeColorOverride("font_color", new Color(0.75f, 0.95f, 0.75f));
		vbox.AddChild(_craftTitle);
		vbox.AddChild(_craftSubtitle);
		vbox.AddChild(_craftItems);
		vbox.AddChild(_craftGold);
		vbox.AddChild(_craftResources);
		vbox.AddChild(_craftTools);
		vbox.AddChild(_craftMessage);
		_craftPanel.AddChild(vbox);
		GetNode<CanvasLayer>("UI").AddChild(_craftPanel);
		_craftTitle.Text = "Crafting — Workbench";
		_craftSubtitle.Text = "\"The farm provides, if you know how to ask.\"";
		_craftItems.Text = CraftItemsText();
	}

	// The recipe list is rebuilt whenever the panel opens or the
	// bag changes, so the tier-2 recipe (feat/tier2) shows locked
	// until Influence 50 and appears the moment the farm changes.
	private string CraftItemsText()
	{
		var line4 = _influenceTier >= Influence.PreservesTier
			? "4  Starlight preserves  1 strange corn + 2 berries  (F eat: full energy restore)"
			: "4  ???                  the farm must change first (Influence 50)";
		var line5 = _hasStoneMill
			? "5  Stone mill           built — corn sells +2g"
			: "5  Stone mill           2 stone + 2 wood            (corn sells +2g, forever)";
		return "1  Hearty meal         1 corn + 2 berries        (F eat: +60 energy)\n2  Strange fertiliser  1 strange corn + 1 ore   (G near a growing plot: ready at once)\n3  Sturdy hoe          2 ore + 3 wood          (harvests yield +1, forever)\n"
			+ line4 + "\n" + line5 + "\n\n1 / 2 / 3" + (_influenceTier >= Influence.PreservesTier ? " / 4" : "") + " / 5 craft  ·  Esc close";
	}

	private void OpenCraft()
	{
		_craftOpen = true;
		_craftMessage.Text = "";
		_craftPanel.Visible = true;
		GD.Print("[craft] Crafting panel opened.");
		UpdateCraftUi();
	}

	private void CloseCraft()
	{
		_craftOpen = false;
		_craftPanel.Visible = false;
		GD.Print("[craft] Crafting panel closed.");
	}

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
					_craftMessage.Text = "A hearty meal needs 1 corn and 2 berries.";
					GD.Print("[craft] Meal failed: need 1 corn + 2 berries.");
					return;
				}
				_corn--;
				_berries -= 2;
				_meals++;
				_craftMessage.Text = "Crafted a hearty meal. Press F to eat it (+60 energy).";
				GD.Print($"[craft] Crafted hearty meal. Meals now {_meals}.");
				break;
			case 2:
				if (_exoticCorn < 1 || _ore < 1)
				{
					_craftMessage.Text = "Strange fertiliser needs 1 strange corn and 1 ore.";
					GD.Print("[craft] Fertiliser failed: need 1 strange corn + 1 ore.");
					return;
				}
				_exoticCorn--;
				_ore--;
				_fertiliser++;
				_craftMessage.Text = "Crafted strange fertiliser. Press G near a growing plot to use it.";
				GD.Print($"[craft] Crafted strange fertiliser. Fertiliser now {_fertiliser}.");
				break;
			case 3:
				if (_hasSturdyHoe)
				{
					_craftMessage.Text = "You already have the sturdy hoe.";
					GD.Print("[craft] Hoe refused: already owned.");
					return;
				}
				if (_ore < 2 || _wood < 3)
				{
					_craftMessage.Text = "A sturdy hoe needs 2 ore and 3 wood.";
					GD.Print("[craft] Hoe failed: need 2 ore + 3 wood.");
					return;
				}
				_ore -= 2;
				_wood -= 3;
				_hasSturdyHoe = true;
				_craftMessage.Text = "Crafted a sturdy hoe. Every harvest yields +1 from now on.";
				GD.Print("[craft] Crafted sturdy hoe. Harvests now yield +1.");
				break;
			case 4:
				// feat/tier2: the tier-2 unlock. Locked until the
				// farm has changed (Influence 50) — pressing 4
				// early is refused, not charged, like the second hoe.
				if (_influenceTier < Influence.PreservesTier)
				{
					_craftMessage.Text = "The farm hasn't changed enough yet — reach Influence 50.";
					GD.Print("[craft] Preserves refused: Influence tier 2 not reached.");
					return;
				}
				if (_exoticCorn < 1 || _berries < 2)
				{
					_craftMessage.Text = "Starlight preserves need 1 strange corn and 2 berries.";
					GD.Print("[craft] Preserves failed: need 1 strange corn + 2 berries.");
					return;
				}
				_exoticCorn--;
				_berries -= 2;
				_preserves++;
				_craftMessage.Text = "Crafted starlight preserves. Press F to eat them (full energy restore).";
				GD.Print($"[craft] Crafted starlight preserves. Preserves now {_preserves}.");
				break;
			case 5:
				// fix/feel: the stone mill — stone's use. One-time,
				// like the sturdy hoe: a second mill is refused,
				// not charged. 2 stone + 2 wood; corn sells +2g
				// forever (see CornSellPrice, used by Q and shop S).
				if (_hasStoneMill)
				{
					_craftMessage.Text = "You already have the stone mill.";
					GD.Print("[craft] Mill refused: already owned.");
					return;
				}
				if (_stone < 2 || _wood < 2)
				{
					_craftMessage.Text = "A stone mill needs 2 stone and 2 wood.";
					GD.Print("[craft] Mill failed: need 2 stone + 2 wood.");
					return;
				}
				_stone -= 2;
				_wood -= 2;
				_hasStoneMill = true;
				_craftMessage.Text = "Crafted a stone mill. Corn sells for +2g from now on.";
				GD.Print("[craft] Crafted stone mill. Corn now sells +2g.");
				break;
			default:
				return;
		}
		UpdateCraftUi();
	}

	private void UpdateCraftUi()
	{
		_craftItems.Text = CraftItemsText();
		_craftGold.Text = $"Bag: {_corn} corn  ·  {_exoticCorn} strange corn  ·  Wood: {_wood}  ·  Berries: {_berries}";
		_craftResources.Text = $"Stone: {_stone}  ·  Ore: {_ore}  ·  Meals: {_meals}  ·  Fertiliser: {_fertiliser}  ·  Preserves: {_preserves}";
		_craftTools.Text = $"Hoe: {(_hasSturdyHoe ? "sturdy (+1)" : "plain")}  ·  Mill: {(_hasStoneMill ? "stone (+2g corn)" : "none")}";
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
