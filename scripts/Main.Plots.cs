using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Plots: the 3x2 farm block — build, growth ticks, plant / harvest,
/// crop visuals. Harvest is the shared path for the player (E) and the
/// tamed helper, so the hoe bonus and Influence apply identically.
public partial class Main : Node2D
{
	private enum PlotState { Empty, Growing, Ready }

	private enum CropKind { Normal, Exotic }

	private class Plot
	{
		public Sprite2D Sprite = null!;
		public Sprite2D Crop = null!;
		public PlotState State = PlotState.Empty;
		public double Timer;
		public CropKind Kind = CropKind.Normal;
		public Vector2I Grid;
	}

	// Six plots in a 3x2 block: rows gy=1..2, columns gx=0..2.
	private static readonly Vector2I[] PlotGrids =
	{
		new(0, 1), new(1, 1), new(2, 1),
		new(0, 2), new(1, 2), new(2, 2),
	};

	private void BuildPlots()
	{
		var world = GetNode<Node2D>("World");
		for (var i = 0; i < PlotGrids.Length; i++)
		{
			Sprite2D plotSprite;
			Sprite2D cropSprite;
			if (i == 0)
			{
				// Reuse the plot/crop nodes already placed in the scene.
				plotSprite = GetNode<Sprite2D>("World/Plot");
				cropSprite = GetNode<Sprite2D>("World/Plot/Crop");
			}
			else
			{
				plotSprite = new Sprite2D { Name = $"Plot{i + 1}" };
				cropSprite = new Sprite2D { Name = "Crop" };
				plotSprite.AddChild(cropSprite);
				world.AddChild(plotSprite);
			}

			var pos = IsoGrid.GridToWorld(PlotGrids[i].X, PlotGrids[i].Y);
			plotSprite.Position = pos;
			plotSprite.Texture = _texFarmland;
			plotSprite.Centered = false;
			plotSprite.Offset = IsoGrid.TileOffset();

			// Dark diamond outline so a tilled plot reads as a plot
			// even at 0.75 zoom, before anything sprouts.
			var border = new Line2D
			{
				Name = "PlotBorder",
				Points = new Vector2[]
				{
					new(0, -64), new(128, 0), new(0, 64), new(-128, 0), new(0, -64)
				},
				Width = 5f,
				DefaultColor = new Color(0.28f, 0.14f, 0.06f, 0.95f)
			};
			plotSprite.AddChild(border);

			cropSprite.Texture = _texYoung;
			cropSprite.Centered = false;
			cropSprite.Offset = IsoGrid.TileOffset();
			cropSprite.Position = Vector2.Zero;

			_plots.Add(new Plot { Sprite = plotSprite, Crop = cropSprite, Grid = PlotGrids[i] });
		}
	}

	private void HandleGrowth(double delta)
	{
		foreach (var plot in _plots)
		{
			if (plot.State != PlotState.Growing) continue;
			plot.Timer -= delta;
			if (plot.Timer <= 0)
			{
				plot.State = PlotState.Ready;
				SyncPlotVisual(plot);
				Flash(plot.Kind == CropKind.Exotic
					? "Strange corn is ready. It hums faintly."
					: "Corn is ready! Press E to harvest.");
			}
		}
	}

	private Plot? NearestPlot()
	{
		Plot? best = null;
		// InteractRange (165px): the spawn point sits 128px from the
		// nearest plot, and plots are 143px apart, so the radius
		// reaches a neighbouring plot from a plot centre — but the
		// *nearest* plot wins, and the plot underfoot is ~0px away,
		// so standing on a plot always picks that plot. No dead zone
		// between plots any more, and the nearer plot is still the
		// predictable one.
		var bestDist = InteractRange;
		foreach (var plot in _plots)
		{
			var d = _player.GlobalPosition.DistanceTo(plot.Sprite.Position);
			if (d < bestDist)
			{
				bestDist = d;
				best = plot;
			}
		}
		return best;
	}

	private bool IsNearPlot() => NearestPlot() != null;

	private void TryPlantOrHarvest(bool preferExotic)
	{
		var plot = NearestPlot();
		if (plot == null) return;
		switch (plot.State)
		{
			case PlotState.Empty: TryPlant(plot, preferExotic); break;
			case PlotState.Ready: TryHarvest(plot); break;
			case PlotState.Growing: Flash("It's still growing..."); break;
		}
	}

	private bool StartCrop(Plot plot, CropKind kind)
	{
		if (!SpendEnergy(PlantEnergyCost)) return false;
		plot.Kind = kind;
		plot.State = PlotState.Growing;
		plot.Timer = GrowSeconds;
		SyncPlotVisual(plot);
		return true;
	}

	private void TryPlant(Plot plot, bool preferExotic)
	{
		if (preferExotic)
		{
			if (_exoticCorn <= 0) { Flash("No strange corn to plant."); return; }
			if (!StartCrop(plot, CropKind.Exotic)) return;
			_exoticCorn--;
			Flash("Planted strange corn. The soil darkens a little.");
			return;
		}
		if (_corn > 0)
		{
			if (!StartCrop(plot, CropKind.Normal)) return;
			_corn--;
			Flash("Planted corn.");
			return;
		}
		if (_exoticCorn > 0)
		{
			if (!StartCrop(plot, CropKind.Exotic)) return;
			_exoticCorn--;
			Flash("Planted strange corn. The soil darkens a little.");
			return;
		}
		Flash("No corn to plant. Buy corn (10g).");
	}

	private void TryHarvest(Plot plot)
	{
		if (!SpendEnergy(HarvestEnergyCost)) return;
		HarvestPlot(plot, byHelper: false);
	}

	// Shared harvest: the player (E, energy checked by the caller)
	// and the tamed helper (free) both land here, so the sturdy-hoe
	// bonus and Influence apply the same way either way.
	private void HarvestPlot(Plot plot, bool byHelper)
	{
		var baseYield = plot.Kind == CropKind.Exotic ? 1 : 2;
		var yield = baseYield + (_hasSturdyHoe ? HoeBonusYield : 0);
		var who = byHelper ? "Your helper harvested" : "Harvested";
		plot.State = PlotState.Empty;
		if (plot.Kind == CropKind.Exotic)
		{
			_exoticCorn += yield;
			// AddInfluence may add its own tier-up line. The feed holds
			// three entries — oldest dropped, newest shown — so the
			// harvest line and a tier-up can coexist instead of one
			// overwriting the other.
			Flash($"{who} strange corn{(yield > 1 ? $" x{yield}" : "")}. The farm feels a little stranger.");
			AddInfluence(Influence.PerExoticHarvest);
		}
		else
		{
			_corn += yield;
			Flash($"{who} corn{(yield > 1 ? $" x{yield}" : "")}.");
		}
		plot.Kind = CropKind.Normal;
		SyncPlotVisual(plot);
	}

	// Farmland reads as tilled soil, not plain dirt: a dark, rich-brown
	// multiplier on top of the Influence tint, plus the diamond border
	// drawn in BuildPlots().
	private static Color PlotModulate(Color influenceTint) =>
		new(influenceTint.R * 0.62f, influenceTint.G * 0.45f, influenceTint.B * 0.30f);

	private void SyncAllPlots()
	{
		foreach (var plot in _plots) SyncPlotVisual(plot);
	}

	private void SyncPlotVisual(Plot plot)
	{
		plot.Sprite.Texture = _texFarmland;
		var tint = Influence.Tint(_influenceTier);
		switch (plot.State)
		{
			case PlotState.Empty:
				plot.Crop.Visible = false;
				break;
			case PlotState.Growing:
				plot.Crop.Visible = true;
				if (plot.Kind == CropKind.Exotic)
				{
					plot.Crop.Texture = _texYoungDouble;
					plot.Crop.Modulate = new Color(0.45f, 0.25f, 0.75f);
				}
				else
				{
					plot.Crop.Texture = _texYoung;
					plot.Crop.Modulate = tint;
				}
				break;
			case PlotState.Ready:
				plot.Crop.Visible = true;
				if (plot.Kind == CropKind.Exotic)
				{
					plot.Crop.Texture = _texGrownDouble;
					plot.Crop.Modulate = new Color(0.45f, 0.25f, 0.75f);
				}
				else
				{
					plot.Crop.Texture = _texGrown;
					plot.Crop.Modulate = tint;
				}
				break;
		}
	}
}
