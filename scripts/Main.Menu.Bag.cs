using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Bag tab: every inventory counter, grouped into readable sections.
/// Pure data — the menu renderer is the only thing that makes labels.
public partial class Main : Node2D
{
	private List<MenuSection> BuildBagSections()
	{
		// Every crop kind's count on one line each, catalog order.
		var cropRows = new List<string>();
		foreach (var def in CropCatalog.All)
			cropRows.Add($"{def.Name}: {_cropCounts[(int)def.Kind]}");
		var sections = new List<MenuSection>
		{
			MakeSection("Crops", cropRows.ToArray()),
			MakeSection("Resources",
				$"Wood: {_wood}",
				$"Berries: {_berries}",
				$"Stone: {_stone}",
				$"Ore: {_ore}"),
			MakeSection("Consumables",
				$"Hearty meals: {_meals}",
				$"Strange fertiliser: {_fertiliser}",
				$"Starlight preserves: {_preserves}"),
			MakeSection("Tools & upgrades",
				$"Sturdy hoe: {(_hasSturdyHoe ? "yes (+1 harvest)" : "no")}",
				$"Stone mill: {(_hasStoneMill ? "yes (corn +2g)" : "no")}",
				$"Helper: {HelperSummary()}"),
			MakeSection("Farm",
				$"Area: {CurrentAreaName()}",
				$"Influence: {_influence} / {Influence.Max} — {Influence.TierName(_influenceTier)}",
				$"Plots: {PlotSummary()}")
		};
		return sections;
	}

	private string HelperSummary()
	{
		var helper = TamedHelper();
		return helper != null ? $"tamed {helper.Name}" : "none";
	}

	private string PlotSummary()
	{
		var ready = 0;
		var growing = 0;
		foreach (var plot in _plots)
		{
			if (plot.State == PlotState.Ready) ready++;
			else if (plot.State == PlotState.Growing) growing++;
		}
		return $"{ready} ready, {growing} growing, {_plots.Count - ready - growing} empty";
	}
}
