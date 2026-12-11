using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// The world: ground tiles for every area, fences, the exotic gate,
/// thicket / showcase / decor, the walkable union + clamp, the area
/// readout, and the Influence tint pass over the whole map.
public partial class Main : Node2D
{
	// Map layout (feat/map-biomes). The farm home base stays the centre
	// (plots, home, thicket as before); three areas branch off it through
	// 2-wide dirt corridors, so the player walks there — no teleporting.
	// Ground cells are the union of these rects; the player is clamped
	// to the nearest point in the walkable union, so no walkable edge
	// ever leads into void.
	//   Farm:    gx -3..6,  gy -3..6
	//   Forest:  gx -12..-6, gy -2..5   (west,  via corridor gx -5..-4, gy 1..2)
	//   Mines:   gx -2..5,  gy -12..-6 (north, via corridor gx 1..2,  gy -5..-4)
	//   Exotic:  gx -2..5,  gy 9..16   (south, via corridor gx 1..2,  gy 7..8)
	// Area ids: 0 Farm, 1 Forest, 2 Mines, 3 Exotic.
	private static readonly Rect2I FarmRect = new(-3, -3, 10, 10);

	private static readonly Rect2I ForestRect = new(-12, -2, 7, 8);

	private static readonly Rect2I ForestCorridor = new(-5, 1, 2, 2);

	private static readonly Rect2I MinesRect = new(-2, -12, 8, 7);

	private static readonly Rect2I MinesCorridor = new(1, -5, 2, 2);

	private static readonly Rect2I ExoticRect = new(-2, 9, 8, 8);

	private static readonly Rect2I ExoticCorridor = new(1, 7, 2, 2);

	// One ground tile: which area it belongs to (texture + tint), and
	// whether it sits on the union boundary (darker edge tint) or is
	// the dark thicket tile.
	private class GroundTile
	{
		public Sprite2D Sprite = null!;
		public int Area;
		public bool IsPath;
		public bool IsEdge;
		public bool IsThicket;
	}

	private void BuildGround()
	{
		// Ground is the union of the area rects: farm dirt, forest /
		// mine / exotic floors per area, plain dirt for the corridors
		// and for a dirt trail from each corridor mouth into its area,
		// so the paths read as paths. Plot cells are skipped here —
		// BuildPlots() places farmland sprites on them instead.
		var areas = new (Rect2I Rect, int Area)[]
		{
			(FarmRect, 0), (ForestRect, 1), (ForestCorridor, 1),
			(MinesRect, 2), (MinesCorridor, 2),
			(ExoticRect, 3), (ExoticCorridor, 3),
		};
		foreach (var (rect, area) in areas)
		{
			for (var gy = rect.Position.Y; gy < rect.End.Y; gy++)
			{
				for (var gx = rect.Position.X; gx < rect.End.X; gx++)
				{
					if (IsPlotGrid(gx, gy)) continue;
					var cell = new Vector2I(gx, gy);
					_groundCells.Add(cell);
					_cellArea[cell] = area;
					if (IsPathCell(cell)) _pathCells.Add(cell);
				}
			}
		}

		foreach (var cell in _groundCells)
		{
			Texture2D texture;
			if (_pathCells.Contains(cell))
				texture = _texDirt;
			else
				texture = _cellArea[cell] switch
				{
					1 => _texGroundForest,
					2 => _texGroundMine,
					3 => _texGroundExotic,
					_ => _texDirt
				};
			var tile = new Sprite2D
			{
				Texture = texture,
				Position = IsoGrid.GridToWorld(cell.X, cell.Y),
				Centered = false,
				Offset = IsoGrid.TileOffset()
			};
			// The north-east corner is the dark thicket edge; its
			// dark tint is applied in ApplyInfluenceVisuals().
			var isThicket = cell.X == 3 && cell.Y == 0;
			// Boundary tiles (any 4-neighbour off the ground) read as
			// a darker border, not bare dirt.
			var isEdge = !_groundCells.Contains(cell + Vector2I.Up)
				|| !_groundCells.Contains(cell + Vector2I.Down)
				|| !_groundCells.Contains(cell + Vector2I.Left)
				|| !_groundCells.Contains(cell + Vector2I.Right);
			_ground.AddChild(tile);
			_groundTiles.Add(new GroundTile
			{
				Sprite = tile,
				Area = _cellArea[cell],
				IsPath = _pathCells.Contains(cell),
				IsEdge = isEdge,
				IsThicket = isThicket
			});
		}

		// Nudge decor relative to grid for a bit of life.
		var sack = GetNode<Sprite2D>("World/DecorSack");
		sack.Position = IsoGrid.GridToWorld(0, 0) + new Vector2(30, -10);
		sack.Centered = false;
		sack.Offset = IsoGrid.TileOffset();

		var hay = GetNode<Sprite2D>("World/DecorHay");
		hay.Position = IsoGrid.GridToWorld(3, 2) + new Vector2(10, -10);
		hay.Centered = false;
		hay.Offset = IsoGrid.TileOffset();

		// Start player on open dirt near the plots.
		_player.Position = IsoGrid.GridToWorld(3, 3);
	}

	// Corridor cells plus a dirt trail from each corridor mouth into
	// its area: forest trail west along gy 1..2, mines trail north
	// along gx 1..2, exotic trail south along gx 1..2.
	private static bool IsPathCell(Vector2I cell)
	{
		if (ForestCorridor.HasPoint(cell) || MinesCorridor.HasPoint(cell) || ExoticCorridor.HasPoint(cell))
			return true;
		if (cell.Y >= 1 && cell.Y <= 2 && cell.X >= -10 && cell.X <= -6) return true; // forest trail
		if (cell.X >= 1 && cell.X <= 2 && cell.Y >= -10 && cell.Y <= -6) return true; // mines trail
		if (cell.X >= 1 && cell.X <= 2 && cell.Y >= 9 && cell.Y <= 13) return true; // exotic trail
		return false;
	}

	private static bool IsPlotGrid(int gx, int gy)
	{
		foreach (var grid in PlotGrids)
			if (grid.X == gx && grid.Y == gy) return true;
		return false;
	}

	private void BuildFences()
	{
		// A fence ring around the whole walkable union: every ground
		// tile with a missing 4-neighbour gets a fence on that edge,
		// so the boundary reads as a wall with gaps exactly where the
		// corridors run. The clamp does the real blocking; fences are
		// the visible edge. Front (south/east) edges use the low fence,
		// back (north/west) edges the tall fence, as before. The
		// Kenney suffix names the way the wall faces, not the side of
		// the tile: Down (south side) is fence_N, Right (east side)
		// is fence_W, Up (north side) is fence_S, Left (west side) is
		// fence_E.
		var world = GetNode<Node2D>("World");
		foreach (var cell in _groundCells)
		{
			if (!_groundCells.Contains(cell + Vector2I.Down))
				AddFence(world, _texFenceLowN, cell.X, cell.Y);
			if (!_groundCells.Contains(cell + Vector2I.Right))
				AddFence(world, _texFenceLowW, cell.X, cell.Y);
			if (!_groundCells.Contains(cell + Vector2I.Up))
				AddFence(world, _texFenceHighS, cell.X, cell.Y);
			if (!_groundCells.Contains(cell + Vector2I.Left))
				AddFence(world, _texFence, cell.X, cell.Y);
		}
	}

	private void AddFence(Node2D world, Texture2D texture, int gx, int gy)
	{
		var fence = new Sprite2D
		{
			Name = $"Fence_{gx}_{gy}",
			Texture = texture,
			Position = IsoGrid.GridToWorld(gx, gy),
			Centered = false,
			Offset = IsoGrid.TileOffset()
		};
		world.AddChild(fence);
	}

	// The exotic gate: a closed wooden gate across the two south
	// corridor cells while the gate is locked; it swaps to the open
	// gate texture when Influence tier 1 is reached (see UpdateGate).
	// Gate_S is the north edge of each corridor cell — the mouth the
	// player pushes against from the farm.
	private void BuildGate()
	{
		var world = GetNode<Node2D>("World");
		foreach (var gx in new[] { 1, 2 })
		{
			var gate = new Sprite2D
			{
				Name = $"ExoticGate_{gx}",
				Texture = _texGateClosed,
				Position = IsoGrid.GridToWorld(gx, 7),
				Centered = false,
				Offset = IsoGrid.TileOffset()
			};
			world.AddChild(gate);
			_gateSprites.Add(gate);
		}
	}

	private void UpdateGate()
	{
		var open = ExoticGateOpen();
		foreach (var gate in _gateSprites)
			gate.Texture = open ? _texGateOpen : _texGateClosed;
	}

	private bool ExoticGateOpen() => _influenceTier >= Influence.GateTier;

	private void BuildThicket()
	{
		// One tall fence at the thicket corner so the dark edge reads
		// as a place, not just an empty tile.
		var fence = new Sprite2D
		{
			Name = "ThicketFence",
			Texture = _texFence,
			Position = IsoGrid.GridToWorld(3, 0),
			Centered = false,
			Offset = IsoGrid.TileOffset()
		};
		GetNode<Node2D>("World").AddChild(fence);
	}

	// art/pass: minimal visible wiring for the cleaned placeholder
	// sprites — the exotic plant and the strange animal by the thicket.
	// The three villagers moved to BuildNpcs() (feat/npcs): they now
	// have names, wander, dialogue and (Bram) a shop.
	private void BuildArtShowcase()
	{
		var world = GetNode<Node2D>("World");
		AddShowcaseSprite(world, _texExoticPlant, 4, 0);
		AddShowcaseSprite(world, _texAnimalStrange, 5, 0);
	}

	private void AddShowcaseSprite(Node2D world, Texture2D texture, int gx, int gy)
	{
		var sprite = new Sprite2D
		{
			Name = $"ArtShowcase_{gx}_{gy}",
			Texture = texture,
			Position = IsoGrid.GridToWorld(gx, gy),
			Centered = false,
			Offset = IsoGrid.TileOffset()
		};
		world.AddChild(sprite);
	}

	// Decor that reads each biome at a glance. The Kenney pack has no
	// trees or rocks, so forest bushes are green-tinted hay bales, the
	// mines get a ladder and a grey sack, and the exotic grove gets
	// decor starblooms — but those must NEVER read as gatherable:
	// gatherable starblooms are full-size and full-bright, decor ones
	// are 0.6x scale and dimmed to a dull grey-violet (fix/feel).
	// Before this the dim was only (0.7, 0.6, 0.9) at full size, which
	// read as identical at 0.75 zoom — the confusion the playtests
	// kept tripping over. Scale shrinks toward the tile centre, so a
	// small decor bloom stays rooted on its own tile.
	private void BuildDecor()
	{
		var world = GetNode<Node2D>("World");
		var bushTint = new Color(0.25f, 0.55f, 0.25f);
		AddDecor(world, _texHayBales, bushTint, -6, -1);
		AddDecor(world, _texHayBales, bushTint, -11, 4);
		AddDecor(world, _texHayBales, bushTint, -9, -2);
		AddDecor(world, _texHayBales, bushTint, -12, 3);
		AddDecor(world, _texLadder, Colors.White, 5, -7);
		AddDecor(world, _texSack, new Color(0.6f, 0.6f, 0.65f), -2, -9);
		AddDecor(world, _texHayBales, new Color(0.55f, 0.55f, 0.6f), 1, -12);
		AddDecor(world, _texExoticPlant, new Color(0.4f, 0.35f, 0.55f), 4, 10, 0.6f);
		AddDecor(world, _texExoticPlant, new Color(0.4f, 0.35f, 0.55f), -1, 14, 0.6f);
	}

	private void AddDecor(Node2D world, Texture2D texture, Color modulate, int gx, int gy, float scale = 1f)
	{
		var sprite = new Sprite2D
		{
			Name = $"Decor_{gx}_{gy}",
			Texture = texture,
			Modulate = modulate,
			Position = IsoGrid.GridToWorld(gx, gy),
			Centered = false,
			Offset = IsoGrid.TileOffset(),
			Scale = new Vector2(scale, scale)
		};
		world.AddChild(sprite);
	}

	// The walkable rects: the farm, forest and mines always; the exotic
	// corridor and grove only once the gate is open.
	private List<Rect2I> WalkableRects()
	{
		var rects = new List<Rect2I>
			{ FarmRect, ForestRect, ForestCorridor, MinesRect, MinesCorridor };
		if (ExoticGateOpen())
		{
			rects.Add(ExoticRect);
			rects.Add(ExoticCorridor);
		}
		return rects;
	}

	// Nearest point in the walkable union: the player can never leave
	// the ground, and every outer edge is a fence, so no walkable edge
	// leads into void.
	private Vector2 ClampToWalkable(Vector2 grid)
	{
		var best = grid;
		var bestDist = float.MaxValue;
		foreach (var rect in WalkableRects())
		{
			var p = IsoGrid.ClampToRect(grid, rect);
			var d = p.DistanceSquaredTo(grid);
			if (d < bestDist)
			{
				bestDist = d;
				best = p;
			}
		}
		return best;
	}

	private string CurrentAreaName()
	{
		// Continuous containment, not nearest-cell rounding: the
		// walkable range of a rect extends 0.5 past its outer cell
		// centres, and a player pinned on that edge rounds to a cell
		// outside the rect (found by playtest: standing on the mines'
		// east edge read "Farm").
		var grid = IsoGrid.WorldToGrid(_player.Position);
		if (IsoGrid.ContainsGridPoint(ExoticRect, grid) || IsoGrid.ContainsGridPoint(ExoticCorridor, grid)) return "Exotic";
		if (IsoGrid.ContainsGridPoint(MinesRect, grid) || IsoGrid.ContainsGridPoint(MinesCorridor, grid)) return "Mines";
		if (IsoGrid.ContainsGridPoint(ForestRect, grid) || IsoGrid.ContainsGridPoint(ForestCorridor, grid)) return "Forest";
		return "Farm";
	}

	private void ApplyInfluenceVisuals()
	{
		var tint = Influence.Tint(_influenceTier);
		// fix/ui-pass: the title stays "Sunny Acres" now — the
		// tier name lives in the Influence label, which UpdateUi
		// refreshes every frame.
		_homeSprite.Modulate = tint;
		UpdateGate();
		foreach (var tile in _groundTiles)
		{
			// Biome floors keep half their identity under the
			// Influence tint, so the areas stay distinct even as the
			// farm changes; farm dirt and path dirt take the full tint.
			var baseTint = tile.Area == 0 || tile.IsPath
				? tint
				: new Color((tint.R + 1f) / 2f, (tint.G + 1f) / 2f, (tint.B + 1f) / 2f);
			// The thicket tile keeps its dark tint on top of the
			// influence tint; perimeter tiles get a darker edge tint.
			var factor = tile.IsThicket ? new Color(0.55f, 0.5f, 0.75f)
				: tile.IsEdge ? new Color(0.55f, 0.52f, 0.48f)
				: Colors.White;
			tile.Sprite.Modulate = new Color(
				baseTint.R * factor.R, baseTint.G * factor.G, baseTint.B * factor.B);
		}
		foreach (var plot in _plots)
		{
			plot.Sprite.Modulate = PlotModulate(tint);
			SyncPlotVisual(plot);
		}
	}
}
