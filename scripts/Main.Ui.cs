using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// HUD (fix/ui-pass): one consolidated status bar, the shared
/// modal-panel style, the fading message feed, and the help
/// overlay. One bar, one feed, one help screen — nothing
/// instructional stays on the screen permanently.
public partial class Main : Node2D
{
	private static StyleBoxFlat PanelStyle()
	{
		var style = new StyleBoxFlat
		{
			BgColor = new Color(0.08f, 0.08f, 0.10f, 0.92f),
			BorderColor = new Color(0.62f, 0.56f, 0.72f)
		};
		style.SetBorderWidthAll(1);
		style.SetCornerRadiusAll(8);
		style.SetContentMarginAll(16);
		return style;
	}

	private static Label MakeHudLabel(string text, int fontSize, Color? color = null)
	{
		var label = new Label { Text = text };
		label.AddThemeFontSizeOverride("font_size", fontSize);
		if (color.HasValue)
			label.AddThemeColorOverride("font_color", color.Value);
		return label;
	}

	private void UpdateUi()
	{
		// Row A: area + Influence (the title is static). At tier 0
		// the tier name is "Sunny Acres" — the same as the title —
		// so it is left off until the farm actually changes.
		_areaLabel.Text = CurrentAreaName() + (ExoticGateOpen() ? "" : "  ·  Exotic grove locked (Influence 25)");
		_influenceLabel.Text = _influenceTier == 0
			? $"Influence: {_influence} / {Influence.Max}"
			: $"Influence: {_influence} / {Influence.Max} — {Influence.TierName(_influenceTier)}";
		_influenceBar.Value = _influence;
		// Row B: energy, bag, plots, swing.
		_energyLabel.Text = $"Energy: {_energy} / {MaxEnergy}";
		var ready = 0;
		var growing = 0;
		foreach (var plot in _plots)
		{
			if (plot.State == PlotState.Ready) ready++;
			if (plot.State == PlotState.Growing) growing++;
		}
		_statusLabel.Text = $"Gold: {_gold}g  ·  Corn: {_corn}  ·  Strange corn: {_exoticCorn}  ·  Seeds: {_seeds}  ·  Strange seeds: {_strangeSeeds}  ·  Plots: {ready} ready, {growing} growing";
		_swingLabel.Text = _swingCooldown > 0
			? $"Swing: {_swingCooldown:F1}s"
			: "Swing: READY";
		// Row C: gathered resources and consumables.
		_resourcesLabel.Text = $"Wood: {_wood}  ·  Berries: {_berries}  ·  Stone: {_stone}  ·  Ore: {_ore}  ·  Meals: {_meals}  ·  Fertiliser: {_fertiliser}  ·  Preserves: {_preserves}";
		// Row D: helper / hoe and swing. The helper line is status
		// only — the how-to (feed a critter a strange corn with T)
		// lives in the help overlay, not on the bar. The old long
		// line ran past the 1280px edge (ui5 playtest).
		var helper = TamedHelper();
		_helperLabel.Text = helper != null
			? $"Helper: tamed {helper.Name}  ·  Hoe: {(_hasSturdyHoe ? "sturdy (+1 harvest)" : "plain")}"
			: $"Helper: none  ·  Hoe: {(_hasSturdyHoe ? "sturdy (+1 harvest)" : "plain")}";
		if (_shopOpen)
			UpdateShopUi();
		else if (_craftOpen)
			UpdateCraftUi();
	}

	// The message feed: one spot, top-right under the status bar,
	// at most 3 entries, each fading out after 5s. Every Flash in
	// the game lands here — gathers, sales, quests, tier unlocks
	// — so the player always looks in one place instead of
	// hunting for which text box changed.
	private void BuildMessageFeed()
	{
		_feedBox = new VBoxContainer { Name = "MessageFeed" };
		_feedBox.SetAnchorsPreset(Control.LayoutPreset.TopRight);
		_feedBox.OffsetLeft = -460;
		_feedBox.OffsetTop = 148;
		_feedBox.OffsetRight = -16;
		_feedBox.OffsetBottom = 340;
		GetNode<CanvasLayer>("UI").AddChild(_feedBox);
	}

	private void Flash(string message)
	{
		var label = new Label
		{
			Text = message,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		label.AddThemeFontSizeOverride("font_size", 18);
		label.AddThemeColorOverride("font_outline_color", Colors.Black);
		label.AddThemeConstantOverride("outline_size", 6);
		_feedBox.AddChild(label);
		_feedEntries.Add(new FeedEntry { Label = label, Ttl = 5.0 });
		while (_feedEntries.Count > 3)
		{
			var old = _feedEntries[0];
			_feedEntries.RemoveAt(0);
			old.Label.QueueFree();
		}
	}

	private void UpdateMessageFeed(double delta)
	{
		for (var i = _feedEntries.Count - 1; i >= 0; i--)
		{
			var entry = _feedEntries[i];
			entry.Ttl -= delta;
			if (entry.Ttl <= 0)
			{
				_feedEntries.RemoveAt(i);
				entry.Label.QueueFree();
			}
			else if (entry.Ttl < 1.5)
			{
				var modulate = entry.Label.Modulate;
				modulate.A = (float)(entry.Ttl / 1.5);
				entry.Label.Modulate = modulate;
			}
		}
	}

	// The help overlay: the full controls list, behind H. The only
	// instructional text left on screen is the tiny "H — help"
	// affordance in the bottom-right corner.
	private void BuildHelpOverlay()
	{
		_helpPanel = new PanelContainer
		{
			Name = "HelpPanel",
			Visible = false
		};
		// Centred but shifted down: the four-row status bar ends
		// at y≈170, and the old centred offsets put the panel top
		// at y=100, covering the bar's bottom row (ui5 playtest).
		_helpPanel.SetAnchorsPreset(Control.LayoutPreset.Center);
		_helpPanel.OffsetLeft = -360;
		_helpPanel.OffsetTop = -180;
		_helpPanel.OffsetRight = 360;
		_helpPanel.OffsetBottom = 260;
		_helpPanel.AddThemeStyleboxOverride("panel", PanelStyle());
		var vbox = new VBoxContainer();
		var title = MakeHudLabel("Controls", 24, new Color(1f, 0.9f, 0.55f));
		var body = new Label
		{
			Text = "Move — arrow keys / WASD\nE — talk · plant · harvest · gather (nearest)\nSpace — swing tool\nQ — sell corn · B — buy a seed (5g) · R — eat corn\nF — eat a meal or preserves · G — fertilise a growing plot\nT — tame a critter (feed it a strange corn)\nC — crafting · Esc — close a panel, or quit",
			AutowrapMode = TextServer.AutowrapMode.WordSmart
		};
		body.AddThemeFontSizeOverride("font_size", 20);
		var footer = MakeHudLabel("H — close  ·  Esc — close", 16, new Color(0.75f, 0.75f, 0.75f));
		vbox.AddChild(title);
		vbox.AddChild(body);
		vbox.AddChild(footer);
		_helpPanel.AddChild(vbox);
		GetNode<CanvasLayer>("UI").AddChild(_helpPanel);
	}

	private void OpenHelp()
	{
		_helpOpen = true;
		_helpPanel.Visible = true;
		GD.Print("[ui] Help opened.");
	}

	private void CloseHelp()
	{
		_helpOpen = false;
		_helpPanel.Visible = false;
		GD.Print("[ui] Help closed.");
	}

	private void BuildHelpAffordance()
	{
		_helpAffordance = new Label
		{
			Name = "HelpAffordance",
			Text = "H — help",
			HorizontalAlignment = HorizontalAlignment.Right
		};
		_helpAffordance.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
		_helpAffordance.OffsetLeft = -110;
		_helpAffordance.OffsetTop = -38;
		_helpAffordance.OffsetRight = -16;
		_helpAffordance.OffsetBottom = -16;
		_helpAffordance.AddThemeFontSizeOverride("font_size", 16);
		_helpAffordance.AddThemeColorOverride("font_color", new Color(1f, 1f, 1f, 0.6f));
		GetNode<CanvasLayer>("UI").AddChild(_helpAffordance);
	}
}
