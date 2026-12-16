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

	// Six starter plots in a 3x2 block: rows gy=1..2, columns gx=0..2.
	// Order matters: version-2 save migration maps indexed plots onto
	// these positions in this exact order.
	private static readonly Vector2I[] PlotGrids =
	{
		new(0, 1), new(1, 1), new(2, 1),
		new(0, 2), new(1, 2), new(2, 2),
	};

	private const int TillEnergyCost = 5;

	private void BuildPlots()
	{
		// Plots are now fully runtime-created: retire the scene-placed
		// placeholder so the starter six come from CreatePlot in
		// PlotGrids order.
		if (GetNodeOrNull<Sprite2D>("World/Plot") is { } legacyPlot)
		{
			legacyPlot.QueueFree();
		}

		foreach (var cell in PlotGrids)
		{
			CreatePlot(cell);
		}
	}

	// Creates the sprite/border/crop for a tilled plot at `cell`,
	// registers it in _plots, and reserves the cell so tilling,
	// building, and decor all treat it as taken.
	private void CreatePlot(Vector2I cell)
	{
		var world = GetNode<Node2D>("World");

		var plotSprite = new Sprite2D { Name = $"Plot_{cell.X}_{cell.Y}" };
		var cropSprite = new Sprite2D { Name = "Crop" };
		plotSprite.AddChild(cropSprite);
		world.AddChild(plotSprite);

		plotSprite.Position = IsoGrid.GridToWorld(cell.X, cell.Y);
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

		cropSprite.Texture = _texCornStage1;
		cropSprite.Visible = false; // Empty until planted; SyncPlotVisual shows it
		cropSprite.Centered = false;
		cropSprite.Offset = IsoGrid.TileOffset();
		cropSprite.Position = Vector2.Zero;

		ReserveCell(cell);
		_plots.Add(new Plot { Sprite = plotSprite, Crop = cropSprite, Grid = cell });
	}

	// Linear scan: a few hundred plots at most, keep it simple.
	private Plot? PlotAt(Vector2I cell)
	{
		foreach (var plot in _plots)
		{
			if (plot.Grid == cell) return plot;
		}
		return null;
	}

	// A cell can be tilled only when it is ordinary farm dirt:
	// walkable ground, farm area, not a path, not reserved by a
	// building or static decor, and not already a plot.
	private bool IsTillableCell(Vector2I cell)
	{
		if (!_groundCells.Contains(cell)) return false;
		if (_cellArea[cell] != 0) return false;
		if (_pathCells.Contains(cell)) return false;
		if (IsCellReserved(cell)) return false;
		return PlotAt(cell) == null;
	}

	private void TryTill(Vector2I cell)
	{
		if (!IsTillableCell(cell)) return;
		if (!SpendEnergy(TillEnergyCost)) return;
		CreatePlot(cell);
		Flash("Tilled the soil. Press E again to plant.");
	}

	// Frees every plot sprite, clears _plots, and releases every
	// plot cell back to ordinary farm dirt.
	private void ClearPlots()
	{
		foreach (var plot in _plots)
		{
			ReleaseCell(plot.Grid);
			plot.Sprite.QueueFree();
		}
		_plots.Clear();
	}

	// Restores a plot loaded from a save: the cell becomes a plot
	// again, then its state, kind, and timer are applied.
	private void RestorePlot(Vector2I cell, PlotState state, CropKind kind, double timer)
	{
		CreatePlot(cell);
		var plot = PlotAt(cell)!;
		plot.State = state;
		plot.Kind = kind;
		plot.Timer = timer;
		SyncPlotVisual(plot);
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
			else
			{
				// Step the four-stage corn visual while growing; the
				// frac-based texture in SyncPlotVisual only updates here,
				// so without this the crop stays at stage 1 until Ready.
				SyncPlotVisual(plot);
			}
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
					// Corn ripens through four visual stages on the same
					// 5s timer; only the texture changes (state/timer and
					// harvest logic untouched). Elapsed fraction of
					// GrowSeconds maps to the stages.
					var frac = (GrowSeconds - plot.Timer) / GrowSeconds;
					plot.Crop.Texture = frac < 0.25 ? _texCornStage1
						: frac < 0.5 ? _texCornStage2
						: _texCornStage3;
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
					plot.Crop.Texture = _texCornStage4;
					plot.Crop.Modulate = tint;
				}
				break;
		}
	}
}
