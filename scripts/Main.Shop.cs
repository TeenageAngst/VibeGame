using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Sombra's apothecary: buy corn / strange corn, sell everything.
/// Modal — while open it owns every key and blocks movement.
public partial class Main : Node2D
{
	private void BuildShopPanel()
	{
		_shopPanel = new PanelContainer
		{
			Name = "ShopPanel",
			Visible = false
		};
		// Shifted down from centred: the four-row status bar ends
		// at y≈170, and the old offsets put the panel top at
		// y=160 (ui5 playtest: shop/craft cleared the old bar by
		// luck, not by margin).
		_shopPanel.SetAnchorsPreset(Control.LayoutPreset.Center);
		_shopPanel.OffsetLeft = -360;
		_shopPanel.OffsetTop = -170;
		_shopPanel.OffsetRight = 360;
		_shopPanel.OffsetBottom = 230;
		_shopPanel.AddThemeStyleboxOverride("panel", PanelStyle());
		var vbox = new VBoxContainer();
		// fix/ui-pass: a real header (name + quote subtitle) and
		// larger type, so the shop reads as its own panel instead
		// of another wall of small text. Centred, clear of the
		// top status bar — the old overlap with the HUD is gone.
		_shopTitle = new Label { Name = "ShopTitle" };
		_shopTitle.AddThemeFontSizeOverride("font_size", 24);
		_shopTitle.AddThemeColorOverride("font_color", new Color(1f, 0.9f, 0.55f));
		_shopSubtitle = new Label { Name = "ShopSubtitle" };
		_shopSubtitle.AddThemeFontSizeOverride("font_size", 18);
		_shopSubtitle.AddThemeColorOverride("font_color", new Color(0.75f, 0.75f, 0.75f));
		_shopItems = new Label { Name = "ShopItems" };
		_shopItems.AddThemeFontSizeOverride("font_size", 20);
		_shopGold = new Label { Name = "ShopGold" };
		_shopGold.AddThemeFontSizeOverride("font_size", 20);
		// fix/ui-pass: the gold line is split in two — one long
		// "Gold + bag + resources" line ran past the panel's
		// right edge at 1280x720 (ui5 playtest).
		_shopResources = new Label { Name = "ShopResources" };
		_shopResources.AddThemeFontSizeOverride("font_size", 20);
		_shopMessage = new Label { Name = "ShopMessage" };
		_shopMessage.AddThemeFontSizeOverride("font_size", 20);
		_shopMessage.AddThemeColorOverride("font_color", new Color(0.75f, 0.95f, 0.75f));
		vbox.AddChild(_shopTitle);
		vbox.AddChild(_shopSubtitle);
		vbox.AddChild(_shopItems);
		vbox.AddChild(_shopGold);
		vbox.AddChild(_shopResources);
		vbox.AddChild(_shopMessage);
		_shopPanel.AddChild(vbox);
		GetNode<CanvasLayer>("UI").AddChild(_shopPanel);
		_shopTitle.Text = "Sombra's Apothecary";
		_shopSubtitle.Text = "\"Coin for corn, corn for soil, and no questions asked about the strange stuff.\"";
		_shopItems.Text = ShopItemsText();
	}

	// feat/villagers: the shop list carries Sombra's quest — the ask
	// while it is open, the memory once the first strange corn is
	// sold. Rebuilt on every UI refresh so the line flips the moment
	// the sale lands. Lines kept short: the panel is 660px wide and
	// the labels do not wrap.
	private string ShopItemsText()
	{
		var text = $"1  Corn          10g\n2  Strange corn  30g\n\nS  Sell: corn {CornSellPrice()}g · strange corn 24g · wood 3g · berries 2g · stone 3g · ore 6g\n\n1 / 2 buy  ·  S sell  ·  Esc close";
		if (_sombraQuest == 1)
			text += "\n\nSombra wants: 1 strange corn (sell with S) — pays 10g extra.";
		else if (_sombraQuest == 2)
			text += "\n\nSombra remembers your first strange corn.";
		return text;
	}

	private void OpenShop()
	{
		_shopOpen = true;
		_shopMessage.Text = "";
		// feat/villagers: the first shop visit is Sombra's quest
		// offer — sell her the first strange corn of the season
		// for +10g over the going rate.
		if (_sombraQuest == 0)
		{
			_sombraQuest = 1;
			_shopMessage.Text = "Sombra: \"First strange corn of the season? Sell me one and I'll pay 10g over the rate — no questions.\"";
			GD.Print("[quest] Sombra's quest offered: sell a strange corn for +10g.");
		}
		_shopPanel.Visible = true;
		GD.Print("[shop] Sombra's apothecary opened.");
		UpdateShopUi();
	}

	private void CloseShop()
	{
		_shopOpen = false;
		_shopPanel.Visible = false;
		_talkingNpc = null;
		GD.Print("[shop] Shop closed.");
	}

	private void ShopBuy(int index)
	{
		var (price, what) = index switch
		{
			1 => (BuyCornGold, "corn"),
			2 => (ShopStrangeCornGold, "strange corn"),
			_ => (0, "")
		};
		if (price <= 0) return;
		if (_gold < price)
		{
			_shopMessage.Text = $"Not enough gold for a {what} ({price}g).";
			GD.Print($"[shop] Buy failed: {what} costs {price}g, have {_gold}g.");
			return;
		}
		_gold -= price;
		switch (index)
		{
			case 1: _corn++; break;
			case 2: _exoticCorn++; break;
		}
		_shopMessage.Text = $"Bought a {what} for {price}g.";
		GD.Print($"[shop] Bought {what} for {price}g. Gold now {_gold}g.");
		UpdateShopUi();
	}

	// Sell priority mirrors Q: corn first, then strange corn, then
	// gatherables (wood, berries, stone, ore) — the shop is what
	// gives the gathered resources a gold value at all.
	private void ShopSell()
	{
		if (!TrySellOne(includeGathered: true, out var what, out var price, out var sombraBonus))
		{
			_shopMessage.Text = "Nothing to sell.";
			GD.Print("[shop] Sell failed: nothing to sell.");
			return;
		}
		_shopMessage.Text = what == "strange corn" && sombraBonus
			? $"Sold strange corn for {price}g — Sombra's bonus for the first of the season."
			: $"Sold {what} for {price}g.";
		GD.Print($"[shop] Sold {what} for {price}g. Gold now {_gold}g.");
		UpdateShopUi();
	}

	private void UpdateShopUi()
	{
		_shopItems.Text = ShopItemsText();
		_shopGold.Text = $"Gold: {_gold}g  ·  Corn: {_corn}  ·  Strange corn: {_exoticCorn}";
		_shopResources.Text = $"Wood: {_wood}  ·  Berries: {_berries}  ·  Stone: {_stone}  ·  Ore: {_ore}";
	}
}
