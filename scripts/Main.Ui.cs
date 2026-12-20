using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// HUD: one consolidated status bar, the shared modal-panel style,
/// the fading message feed, and the tiny bottom-right affordance.
/// The long resources / consumables / helper rows moved into the
/// menu's Bag tab; the old H help overlay moved into the Help tab.
public partial class Main : Node2D
{
	internal static StyleBoxFlat PanelStyle()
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

	internal static Label MakeHudLabel(string text, int fontSize, Color? color = null)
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
		// Row B: energy, gold + plot counts, swing readiness. The
		// resources, consumables and helper rows now live in the
		// Bag tab (Tab), so the bar stays short.
		_energyLabel.Text = $"Energy: {_energy} / {MaxEnergy}";
		var ready = 0;
		var growing = 0;
		foreach (var plot in _plots)
		{
			if (plot.State == PlotState.Ready) ready++;
			if (plot.State == PlotState.Growing) growing++;
		}
		_statusLabel.Text = $"Gold: {_gold}g  ·  Plots: {ready} ready, {growing} growing, {_plots.Count - ready - growing} empty  ·  Buildings: {_buildings.Count}";
		var seed = CropCatalog.Get(_selectedCrop);
		_seedLabel.Text = $"Seed: {seed.Name} x{_cropCounts[(int)_selectedCrop]} (Z)";
		_swingLabel.Text = _swingCooldown > 0
			? $"Swing: {_swingCooldown:F1}s"
			: "Swing: READY";
		_swingLabel.AddThemeColorOverride("font_color", _swingCooldownPulse > 0
			? new Color(1f, 0.55f, 0.35f)
			: _swingCooldown > 0
				? new Color(0.8f, 0.8f, 0.85f)
				: new Color(0.95f, 0.92f, 0.65f));
		if (_shopOpen)
			UpdateShopUi();
	}

	// The message feed: one spot, top-right under the status bar,
	// at most 3 entries, each fading out after 5s. Every Flash in
	// the game lands here — gathers, sales, quests, tier unlocks
	// — so the player always looks in one place instead of
	// hunting for which text box changed.
	private void BuildMessageFeed()
	{
		_feedBox = new VBoxContainer
		{
			Name = "MessageFeed",
			GrowHorizontal = Control.GrowDirection.Begin
		};
		_feedBox.SetAnchorsPreset(Control.LayoutPreset.TopRight);
		_feedBox.OffsetLeft = -460;
		_feedBox.OffsetTop = 148;
		_feedBox.OffsetRight = -20;
		_feedBox.OffsetBottom = 360;
		GetNode<CanvasLayer>("UI").AddChild(_feedBox);
	}

	private void Flash(string message)
	{
		var label = new Label
		{
			Text = message,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			HorizontalAlignment = HorizontalAlignment.Right,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			CustomMinimumSize = new Vector2(440, 0)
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

	// Loading a save resets the feed, so no pre-load line lingers.
	private void ClearFeed()
	{
		foreach (var entry in _feedEntries)
			entry.Label.QueueFree();
		_feedEntries.Clear();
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

	// The only permanent instructional text: the menu keys.
	private void BuildHelpAffordance()
	{
		var style = new StyleBoxFlat
		{
			BgColor = new Color(0.06f, 0.06f, 0.09f, 0.72f)
		};
		style.SetCornerRadiusAll(6);
		style.SetContentMargin(Side.Left, 10);
		style.SetContentMargin(Side.Right, 10);
		style.SetContentMargin(Side.Top, 4);
		style.SetContentMargin(Side.Bottom, 4);

		var panel = new PanelContainer
		{
			Name = "HelpAffordancePanel",
			GrowHorizontal = Control.GrowDirection.Begin,
			GrowVertical = Control.GrowDirection.Begin
		};
		panel.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
		panel.OffsetRight = -16;
		panel.OffsetBottom = -16;
		panel.AddThemeStyleboxOverride("panel", style);

		_helpAffordance = new Label
		{
			Name = "HelpAffordance",
			Text = "Tab — menu · M — pause",
			HorizontalAlignment = HorizontalAlignment.Right
		};
		_helpAffordance.AddThemeFontSizeOverride("font_size", 16);
		_helpAffordance.AddThemeColorOverride("font_color", new Color(0.95f, 0.95f, 0.95f, 0.92f));
		_helpAffordance.AddThemeColorOverride("font_outline_color", Colors.Black);
		_helpAffordance.AddThemeConstantOverride("outline_size", 3);
		panel.AddChild(_helpAffordance);
		GetNode<CanvasLayer>("UI").AddChild(panel);
	}
}
