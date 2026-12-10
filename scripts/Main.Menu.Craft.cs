using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Craft tab: the five workbench recipes (ported from the old C panel),
/// the current bag lines, and the last craft result. Number keys 1-5
/// still craft while this tab is open (see HandleMenuKey).
public partial class Main : Node2D
{
	private string _craftStatus = "";

	private List<MenuSection> BuildCraftSections()
	{
		var recipes = MakeSection("Workbench",
			"1  Hearty meal — 1 corn + 2 berries — F eat: +60 energy",
			"2  Strange fertiliser — 1 strange corn + 1 ore — G near a growing plot",
			_hasSturdyHoe
				? "3  Sturdy hoe — built (harvests yield +1)"
				: "3  Sturdy hoe — 2 ore + 3 wood — harvests yield +1",
			_influenceTier >= Influence.PreservesTier
				? "4  Starlight preserves — 1 strange corn + 2 berries — F eat: full restore"
				: "4  ??? — the farm must change first (Influence 50)",
			_hasStoneMill
				? "5  Stone mill — built (corn sells +2g)"
				: "5  Stone mill — 2 stone + 2 wood — corn sells +2g, forever",
			"1–5 craft while this tab is open");

		var bag = MakeSection("Bag",
			$"{_corn} corn · {_exoticCorn} strange corn · {_seeds} seeds · {_strangeSeeds} strange seeds",
			$"Wood {_wood} · Berries {_berries} · Stone {_stone} · Ore {_ore}",
			$"Meals {_meals} · Fertiliser {_fertiliser} · Preserves {_preserves}",
			$"Hoe: {(_hasSturdyHoe ? "sturdy (+1)" : "plain")} · Mill: {(_hasStoneMill ? "stone (+2g corn)" : "none")}");

		var sections = new List<MenuSection> { recipes, bag };
		if (_craftStatus.Length > 0)
		{
			var status = new MenuSection { Title = "Result" };
			status.Lines.Add(new MenuLine(_craftStatus, MenuLineStyle.Good));
			sections.Add(status);
		}
		return sections;
	}

	// Kept as the hook CraftRecipe already calls: while the Craft tab is
	// visible, re-render so the new bag/status shows immediately.
	private void UpdateCraftUi()
	{
		if (_uiMode == UiMode.TabMenu && _menuTab == MenuTab.Craft)
			RefreshMenu();
	}
}
