using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// The world: ground tiles for every area, fences, the exotic gate,
/// thicket / showcase / decor, the walkable union + clamp, the area
/// readout, and the Influence tint pass over the whole map.
public partial class Main : Node2D
{
	// Map layout (feat/farm-expansion). The farm home base stays the
	// centre, now a 20x20 plot centred on the old 10x10 farm; a village
	// sits west beyond the forest, connected by a dirt path. Three areas
	// branch off the farm through corridors, so the player walks there —
	// no teleporting. Ground cells are the union of these rects; the
	// player is clamped to the nearest point in the walkable union, so no
	// walkable edge ever leads into void.
	//   Farm:    gx -8..11,  gy -8..11  (20x20, centred on the old farm)
	//   Forest:  gx -20..-14, gy -2..5   (west, via corridor gx -13..-9, gy 3..4)
	//   Village: gx -30..-24, gy 0..9    (far west, via path gx -23..-21, gy 3..4)
	//   Mines:   gx -2..5,   gy -18..-12 (north, via corridor gx 1..2, gy -11..-9)
	//   Exotic:  gx -2..5,   gy 15..22  (south, via corridor gx 1..2, gy 12..14)
	// Area ids: 0 Farm, 1 Forest, 2 Mines, 3 Exotic, 4 Village.
	private static readonly Rect2I FarmRect = new(-8, -8, 20, 20);

	private static readonly Rect2I ForestRect = new(-20, -2, 7, 8);

	private static readonly Rect2I ForestCorridor = new(-13, 3, 5, 2);

	private static readonly Rect2I VillageRect = new(-30, 0, 7, 10);

	private static readonly Rect2I VillagePath = new(-23, 3, 3, 2);

	private static readonly Rect2I MinesRect = new(-2, -18, 8, 7);

	private static readonly Rect2I MinesCorridor = new(1, -11, 2, 3);

	private static readonly Rect2I ExoticRect = new(-2, 15, 8, 8);

	private static readonly Rect2I ExoticCorridor = new(1, 12, 2, 3);

	// One ground tile: which area it belongs to (texture + tint), whether
	// it sits on the union boundary (darker edge tint) or is the dark
	// thicket tile, and its stored v1/v2 alternation parity (checkerboard
	// of gx+gy) so a tier change re-picks the same variant in the new
	// family.
	private class GroundTile
	{
		public Sprite2D Sprite = null!;
		public int Area;
		public GroundTerrain Terrain;
		public bool IsPath;
		public bool IsEdge;
		public bool IsThicket;
		public int Variant;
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
			(VillageRect, 4), (VillagePath, 4),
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
			// Tiles are direct children of World so World's Y-sort
			// interleaves ground and entities by true Y. While they sat
			// in the single Ground node (sort position Y=0), every entity
			// with Y < 0 — village, west forest, north mines — drew
			// UNDER the whole ground layer: tiles overlapped the
			// character (owner-reported, 2026-12-19).
			var world = GetNode<Node2D>("World");
			// Terrain per cell picks the art-family texture (the Area below
			// still drives the tint). Seeded at the current tier so a save
			// loaded mid-tier boots into the right art; tier changes
			// re-texture live via ApplyInfluenceVisuals().
			var terrain = _pathCells.Contains(cell)
				? GroundTerrain.Path
				: _cellArea[cell] switch
				{
					1 => GroundTerrain.Forest,
					2 => GroundTerrain.Mine,
					3 => GroundTerrain.Exotic,
					_ => GroundTerrain.Farm
				};
			// v1/v2 alternation: checkerboard parity of the cell coords, so
			// adjacent same-type cells differ; stored on the tile and
			// re-picked on every tier change (see GroundTexture).
			var variant = GroundVariant(cell);
			var tile = new Sprite2D
			{
				Name = $"Ground_{cell.X}_{cell.Y}",
				// Ground plane lives at ZIndex -1 so it always sorts
				// behind standing entities regardless of Y-sort tie
				// order (village quadrant drew a tile OVER the player
				// on a same-Y tie; farm did not — owner-reported
				// 2026-12-19). Entities keep ZIndex 0 and y-sort
				// among themselves.
				ZIndex = -1,
				Texture = GroundTexture(terrain, _influenceTier, variant),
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
			world.AddChild(tile);
			_groundTiles.Add(new GroundTile
			{
				Sprite = tile,
				Area = _cellArea[cell],
				Terrain = terrain,
				IsPath = _pathCells.Contains(cell),
				IsEdge = isEdge,
				IsThicket = isThicket,
				Variant = variant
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

		// Static world cells are reserved so they can never be tilled
		// or built over: the farm house, the thicket, the two showcase
		// cells, and the two farm decor cells (sack (0,0), hay (3,2)).
		// The village homes get BlockCell() in BuildVillageHomes() —
		// solid, not merely reserved — which runs before BuildPlots().
		ReserveCell(new Vector2I(-1, 0)); // farm house
		ReserveCell(new Vector2I(3, 0)); // thicket
		ReserveCell(new Vector2I(4, 0)); // showcase: exotic plant
		ReserveCell(new Vector2I(5, 0)); // showcase: strange animal
		ReserveCell(new Vector2I(0, 0)); // decor: sack
		ReserveCell(new Vector2I(3, 2)); // decor: hay

		// Start player on open dirt near the plots.
		_player.Position = IsoGrid.GridToWorld(3, 3);
	}

	// Corridor cells plus the dirt trails that read as paths: the farm
	// path across gy 3..4, the village path west of the forest, the
	// forest trail along gy 3..4, the mines trail along gx 1..2, and
	// the exotic trail along gx 1..2.
	private static bool IsPathCell(Vector2I cell)
	{
		if (ForestCorridor.HasPoint(cell) || MinesCorridor.HasPoint(cell) || ExoticCorridor.HasPoint(cell))
			return true;
		if (VillagePath.HasPoint(cell)) return true; // village path
		if (cell.Y >= 3 && cell.Y <= 4 && cell.X >= -7 && cell.X <= 2) return true; // farm path
		if (cell.Y >= 3 && cell.Y <= 4 && cell.X >= -20 && cell.X <= -14) return true; // forest trail
		if (cell.X >= 1 && cell.X <= 2 && cell.Y >= -17 && cell.Y <= -12) return true; // mines trail
		if (cell.X >= 1 && cell.X <= 2 && cell.Y >= 15 && cell.Y <= 18) return true; // exotic trail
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
		// the visible edge. Placement is unchanged from the Kenney
		// set — only the texture per edge. The comfy rail is slope-
		// matched to each edge axis so a run reads continuous: the NE/SW
		// edges run along the gx axis (Kenney slope +0.5) and take the
		// mirrored rail; the NW/SE edges run along the gy axis (slope
		// -0.5) and take the plain rail. A cell missing two diagonal
		// neighbours (a ring corner) instead gets ONE composited L-corner
		// (art/_scripts/make_corner.py), oriented to the missing pair, so
		// the two edge rails no longer cross into an X there.
		var world = GetNode<Node2D>("World");
		foreach (var cell in _groundCells)
		{
			var up = !_groundCells.Contains(cell + Vector2I.Up);
			var down = !_groundCells.Contains(cell + Vector2I.Down);
			var left = !_groundCells.Contains(cell + Vector2I.Left);
			var right = !_groundCells.Contains(cell + Vector2I.Right);
			if (up && left)
			{
				AddFence(world, _texFenceCornerTop, cell.X, cell.Y);
				continue;
			}
			if (up && right)
			{
				AddFence(world, _texFenceCornerRight, cell.X, cell.Y);
				continue;
			}
			if (down && left)
			{
				AddFence(world, _texFenceCornerLeft, cell.X, cell.Y);
				continue;
			}
			if (down && right)
			{
				AddFence(world, _texFenceCornerBottom, cell.X, cell.Y);
				continue;
			}
			if (down)
				AddFence(world, _texFenceRailMirror, cell.X, cell.Y);
			if (right)
				AddFence(world, _texFenceRail, cell.X, cell.Y);
			if (up)
				AddFence(world, _texFenceRailMirror, cell.X, cell.Y);
			if (left)
				AddFence(world, _texFenceRail, cell.X, cell.Y);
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
				Position = IsoGrid.GridToWorld(gx, 12),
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

	// The three static village homes in the village west of the forest:
	// each a 2x2 footprint of VillageHome instances, blocking all four
	// cells. Static content — never saved, never demolishable. Blocking
	// is the HandleMove cell check (IsSolidBlockedCell), not collision
	// nodes: there are no StaticBody2D nodes anywhere in this game.
	private void BuildVillageHomes()
	{
		var scene = GD.Load<PackedScene>("res://scenes/buildings/VillageHome.tscn");
		var world = GetNode<Node2D>("World");
		foreach (var (ox, oy) in new[] { (-29, 0), (-26, 0), (-29, 5) })
		{
			var home = scene.Instantiate<Node2D>();
			home.Position = IsoGrid.GridToWorld(ox, oy);
			world.AddChild(home);
			for (var dx = 0; dx <= 1; dx++)
				for (var dy = 0; dy <= 1; dy++)
					BlockCell(new Vector2I(ox + dx, oy + dy));
		}
	}

	private void BuildThicket()
	{
		// One tall fence at the thicket corner so the dark edge reads
		// as a place, not just an empty tile.
		var fence = new Sprite2D
		{
			Name = "ThicketFence",
			Texture = _texFenceRail,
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
			Offset = IsoGrid.FootOffset()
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
		AddDecor(world, _texHayBales, bushTint, -14, -1);
		AddDecor(world, _texHayBales, bushTint, -15, 1);
		AddDecor(world, _texHayBales, bushTint, -17, -2);
		AddDecor(world, _texHayBales, bushTint, -18, -1);
		AddDecor(world, _texLadder, Colors.White, 5, -13);
		AddDecor(world, _texSack, new Color(0.6f, 0.6f, 0.65f), -2, -15);
		AddDecor(world, _texHayBales, new Color(0.55f, 0.55f, 0.6f), 1, -18);
		AddDecor(world, _texExoticPlant, new Color(0.4f, 0.35f, 0.55f), 4, 16, 0.6f);
		AddDecor(world, _texExoticPlant, new Color(0.4f, 0.35f, 0.55f), -1, 20, 0.6f);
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
			// Standing art (trees) and props alike sit on the feet line;
			// scaled decor drifts a few px — acceptable for dim props.
			Offset = IsoGrid.FootOffset(),
			Scale = new Vector2(scale, scale)
		};
		world.AddChild(sprite);
	}

	// Comfy trees as world decor (the Kenney pack has no trees): the farm
	// tree on open dirt west of the house, oak + pine in the forest, the
	// exotic tree in the grove. Decor like the rest — no gameplay effect —
	// placed on ground cells away from corridors, decor and showcases.
	private void BuildTrees()
	{
		var world = GetNode<Node2D>("World");
		AddDecor(world, _texTreeFarm, Colors.White, -6, -6);
		AddDecor(world, _texTreeOak, Colors.White, -19, -1);
		AddDecor(world, _texTreePine, Colors.White, -19, 2);
		AddDecor(world, _texTreeExotic, Colors.White, -1, 16);
	}

	// The walkable rects: the farm, forest, village and mines always;
	// the exotic corridor and grove only once the gate is open.
	private List<Rect2I> WalkableRects()
	{
		var rects = new List<Rect2I>
			{ FarmRect, ForestRect, ForestCorridor, VillageRect, VillagePath, MinesRect, MinesCorridor };
		if (ExoticGateOpen())
		{
			rects.Add(ExoticRect);
			rects.Add(ExoticCorridor);
		}
		return rects;
	}

	// Perimeter fences sit across the centre of each outer cell (grid coord
	// min / max). Stopping entities this far inside the rail keeps boots and
	// shadows off the fence rails and out of the void, while leaving a clean
	// lane down the middle of every 2-tile bridge corridor.
	private const float FenceInset = 0.25f;

	private static Rect2 RoomBounds(Rect2I rect, float inset = FenceInset)
	{
		var minX = rect.Position.X + inset;
		var maxX = rect.End.X - 1f - inset;
		var minY = rect.Position.Y + inset;
		var maxY = rect.End.Y - 1f - inset;
		return new Rect2(minX, minY, maxX - minX, maxY - minY);
	}

	// A corridor's open ends extend into the inner bounds of the two rooms it
	// joins so doorway transitions are seamless, while its two fenced sides
	// stay inset inside the bridge rails.
	private static Rect2 CorridorBounds(Rect2I rect, bool horizontal, float inset = FenceInset)
	{
		if (horizontal)
		{
			var minX = rect.Position.X - 1f - inset;
			var maxX = rect.End.X + inset;
			var minY = rect.Position.Y + inset;
			var maxY = rect.End.Y - 1f - inset;
			return new Rect2(minX, minY, maxX - minX, maxY - minY);
		}
		else
		{
			var minX = rect.Position.X + inset;
			var maxX = rect.End.X - 1f - inset;
			var minY = rect.Position.Y - 1f - inset;
			var maxY = rect.End.Y + inset;
			return new Rect2(minX, minY, maxX - minX, maxY - minY);
		}
	}

	private List<Rect2> WalkableBounds()
	{
		var bounds = new List<Rect2>
		{
			RoomBounds(FarmRect),
			RoomBounds(ForestRect),
			CorridorBounds(ForestCorridor, horizontal: true),
			RoomBounds(VillageRect),
			CorridorBounds(VillagePath, horizontal: true),
			RoomBounds(MinesRect),
			CorridorBounds(MinesCorridor, horizontal: false),
		};
		if (ExoticGateOpen())
		{
			bounds.Add(RoomBounds(ExoticRect));
			bounds.Add(CorridorBounds(ExoticCorridor, horizontal: false));
		}
		return bounds;
	}

	private static Vector2 ClampToBounds(Vector2 grid, Rect2 bounds)
	{
		return new Vector2(
			Mathf.Clamp(grid.X, bounds.Position.X, bounds.End.X),
			Mathf.Clamp(grid.Y, bounds.Position.Y, bounds.End.Y));
	}

	private static Vector2 ClampToRoom(Vector2 grid, Rect2I roomRect, float inset = FenceInset)
	{
		return ClampToBounds(grid, RoomBounds(roomRect, inset));
	}

	// Nearest point in the fence-inset walkable union: the player stops
	// cleanly inside perimeter fences and walks smoothly through bridge
	// openings without clipping rails or hanging over the void.
	private Vector2 ClampToWalkable(Vector2 grid)
	{
		var best = grid;
		var bestDist = float.MaxValue;
		foreach (var bounds in WalkableBounds())
		{
			var p = ClampToBounds(grid, bounds);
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
		if (IsoGrid.ContainsGridPoint(VillageRect, grid) || IsoGrid.ContainsGridPoint(VillagePath, grid)) return "Village";
		return "Farm";
	}

	// The art-family texture for a terrain at a given influence tier and
	// v1/v2 variant. The exotic grove has no family tile and keeps the
	// generated one; every other terrain — including the tilled-rows read
	// by plots (Main.Plots.cs) — reads its [family, terrain, variant] cell
	// from the bank, falling back to v1 when that pair has no v2 file
	// (23 of 24 v2s on disk; only tilled-rows/scifi lacks one).
	private Texture2D GroundTexture(GroundTerrain terrain, int tier, int variant)
	{
		if (terrain == GroundTerrain.Exotic) return _texGroundExotic;
		var f = Mathf.Clamp(tier, 0, GroundFamilyNames.Length - 1);
		var t = (int)terrain;
		// v2 where the pair has one, v1 otherwise (v1 is always loaded).
		return _groundFamilyTex[f, t, variant] ?? _groundFamilyTex[f, t, 0]!;
	}

	// Checkerboard parity of a cell's grid coords: 0 = v1 keeper, 1 = v2
	// alternation. Any 4-neighbour step flips it, so a run of identical
	// same-type tiles never reads as one stamped texture. & 1 keeps the
	// result 0/1 for negative coords too.
	private static int GroundVariant(Vector2I cell) => (cell.X + cell.Y) & 1;

	private void ApplyInfluenceVisuals()
	{
		var tint = Influence.Tint(_influenceTier);
		// fix/ui-pass: the title stays "Sunny Acres" now — the
		// tier name lives in the Influence label, which UpdateUi
		// refreshes every frame.
		_homeSprite.Modulate = tint;
		UpdateGate();
		// The diablo/scifi ground families are already dark; at tiers 2-3
		// the heavy influence tint crushed them to near-uniform purple
		// (checked in a mockup render). Ease the GROUND tint 50% toward
		// white at those tiers so the family art's own darkness carries the
		// mood; the home and plots keep the full tint. Visual only.
		var groundTint = _influenceTier >= 2
			? new Color(Mathf.Lerp(tint.R, 1f, 0.5f), Mathf.Lerp(tint.G, 1f, 0.5f),
				Mathf.Lerp(tint.B, 1f, 0.5f))
			: tint;
		foreach (var tile in _groundTiles)
		{
			// Swap the ground's art family with the tier (visual only), then
			// stack the influence tint on top. The stored checkerboard parity
			// re-picks the same v1/v2 variant in the new family, so the
			// alternation pattern is stable across a tier change. Biome floors
			// keep half their identity under the tint, so the areas stay
			// distinct even as the farm changes; farm dirt and path dirt take
			// the full tint.
			tile.Sprite.Texture = GroundTexture(tile.Terrain, _influenceTier, tile.Variant);
			var baseTint = tile.Area == 0 || tile.IsPath
				? groundTint
				: new Color((groundTint.R + 1f) / 2f, (groundTint.G + 1f) / 2f,
					(groundTint.B + 1f) / 2f);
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
