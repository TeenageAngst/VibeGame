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
				AddFence(world, _texFenceCornerTop, cell.X, cell.Y, -32f);
				continue;
			}
			if (up && right)
			{
				AddFence(world, _texFenceCornerRight, cell.X, cell.Y, 0f);
				continue;
			}
			if (down && left)
			{
				AddFence(world, _texFenceCornerLeft, cell.X, cell.Y, 0f);
				continue;
			}
			if (down && right)
			{
				AddFence(world, _texFenceCornerBottom, cell.X, cell.Y, 32f);
				continue;
			}
			if (down)
				AddFence(world, _texFenceRailMirror, cell.X, cell.Y, 32f);
			if (right)
				AddFence(world, _texFenceRail, cell.X, cell.Y, 32f);
			if (up)
				AddFence(world, _texFenceRailMirror, cell.X, cell.Y, -32f);
			if (left)
				AddFence(world, _texFenceRail, cell.X, cell.Y, -32f);
		}
	}

	private void AddFence(Node2D world, Texture2D texture, int gx, int gy, float sortBias = 0f)
	{
		// Shift the Y-sort anchor to the rail's actual base line without
		// moving the sprite on screen: back rails (up/left) sort north of
		// interior players, front rails (down/right) sort south of them.
		var pos = IsoGrid.GridToWorld(gx, gy);
		pos.Y += sortBias;
		var offset = IsoGrid.TileOffset();
		offset.Y -= sortBias;
		var fence = new Sprite2D
		{
			Name = $"Fence_{gx}_{gy}",
			Texture = texture,
			Position = pos,
			Centered = false,
			Offset = offset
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
		var center = IsoGrid.GridToWorld(3, 0);
		var fence = new Sprite2D
		{
			Name = "ThicketFence",
			Texture = _texFenceRail,
			Position = center,
			Centered = false,
			Offset = IsoGrid.TileOffset()
		};
		GetNode<Node2D>("World").AddChild(fence);
		_worldSegments.Add(new WorldSegmentObstacle(
			center + new Vector2(-55f, 27.5f),
			center + new Vector2(55f, -27.5f),
			8f));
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
		AddTree(world, _texTreeFarm, -6, -6);
		AddTree(world, _texTreeOak, -19, -1);
		AddTree(world, _texTreePine, -19, 2);
		AddTree(world, _texTreeExotic, -1, 16);
	}

	private void AddTree(Node2D world, Texture2D texture, int gx, int gy)
	{
		AddDecor(world, texture, Colors.White, gx, gy);
		ReserveCell(new Vector2I(gx, gy));
		_worldObstacles.Add(new WorldCircleObstacle(IsoGrid.GridToWorld(gx, gy), TreeTrunkRadius));
	}

	// Perimeter fences sit across the centre of each outer cell (grid coord
	// min / max). Stopping entities this far inside the rail keeps boots and
	// shadows off the fence rails and out of the void.
	private const float FenceInset = 0.25f;

	// Corridor side rails run along the OUTER edge of the corridor's two
	// outer cell rows (the cells span [c - 0.5, c + 0.5]), so the lane is
	// not narrowed toward the corridor centre: both tile-row centre lines
	// stay walkable. Stopping this far in from the outer cell edge keeps
	// the same clearance from the rail that FenceInset keeps in rooms.
	private const float CorridorSideInset = 0.25f;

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
	// stay CorridorSideInset inside the outer cell edges (the full two-tile
	// lane, so walking along either tile row passes the corridor mouth).
	private static Rect2 CorridorBounds(Rect2I rect, bool horizontal, float inset = FenceInset)
	{
		const float side = 0.5f - CorridorSideInset;
		if (horizontal)
		{
			var minX = rect.Position.X - 1f - inset;
			var maxX = rect.End.X + inset;
			var minY = rect.Position.Y - side;
			var maxY = rect.End.Y - 1f + side;
			return new Rect2(minX, minY, maxX - minX, maxY - minY);
		}
		else
		{
			var minX = rect.Position.X - side;
			var maxX = rect.End.X - 1f + side;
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

	private readonly record struct WorldCircleObstacle(Vector2 Center, float Radius);
	private readonly record struct WorldSegmentObstacle(Vector2 A, Vector2 B, float Radius);

	private const float PlayerFootRadius = 13f;
	private const float TreeTrunkRadius = 22f;
	private const float GatherPropRadius = 20f;
	private const float GatherFlowerRadius = 12f;
	private const float SoftEntityRadius = 18f;
	private const float SoftPushFactor = 0.35f;

	private readonly List<WorldCircleObstacle> _worldObstacles = new();
	private readonly List<WorldSegmentObstacle> _worldSegments = new();

	/// <summary>
	/// World-space foot-circle sliding collision solver. Resolves the
	/// player's foot circle against solid building/home diamonds, tree
	/// trunks, thicket fence rail, available gatherable props, and the
	/// walkable perimeter using iterative normal push-out passes so
	/// diagonal movement slides smoothly along any obstacle, followed
	/// by gentle soft separation against NPCs and living critters.
	/// </summary>
	private Vector2 ResolvePlayerCollision(Vector2 proposedWorld)
	{
		var pos = proposedWorld;
		for (var iter = 0; iter < 3; iter++)
		{
			pos = ResolveSolidObstacles(pos);
			var clamped = ClampToWalkable(IsoGrid.WorldToGrid(pos));
			pos = IsoGrid.GridToWorld(clamped.X, clamped.Y);
		}

		// Soft separation push against NPCs and living critters so you
		// feel body presence without ever getting hard-trapped in a corridor.
		var softDelta = Vector2.Zero;
		foreach (var npc in _npcs)
			softDelta += SoftSeparationPush(pos, npc.Node.Position, PlayerFootRadius + SoftEntityRadius);
		foreach (var critter in _critters)
		{
			if (!critter.Alive) continue;
			softDelta += SoftSeparationPush(pos, critter.Node.Position, PlayerFootRadius + SoftEntityRadius);
		}
		if (softDelta != Vector2.Zero)
		{
			pos += softDelta;
			pos = ResolveSolidObstacles(pos);
			var clamped = ClampToWalkable(IsoGrid.WorldToGrid(pos));
			pos = IsoGrid.GridToWorld(clamped.X, clamped.Y);
		}

		return pos;
	}

	private Vector2 ResolveSolidObstacles(Vector2 pos)
	{
		// 1. Solid grid cells (village homes, placed building solid cells).
		var grid = IsoGrid.WorldToGrid(pos);
		var centerCell = new Vector2I(Mathf.RoundToInt(grid.X), Mathf.RoundToInt(grid.Y));
		for (var dy = -2; dy <= 2; dy++)
		{
			for (var dx = -2; dx <= 2; dx++)
			{
				var cell = new Vector2I(centerCell.X + dx, centerCell.Y + dy);
				if (!IsSolidBlockedCell(cell)) continue;
				pos = PushCircleOutOfDiamond(pos, PlayerFootRadius, IsoGrid.GridToWorld(cell.X, cell.Y));
			}
		}

		// 2. Static world circle obstacles (tree trunks).
		foreach (var obs in _worldObstacles)
			pos = PushCircleOutOfCircle(pos, PlayerFootRadius, obs.Center, obs.Radius);

		// 3. Static world segments (thicket fence rail).
		foreach (var seg in _worldSegments)
			pos = PushCircleOutOfSegment(pos, PlayerFootRadius, seg.A, seg.B, seg.Radius);

		// 4. Available gatherable props (stone, ore, logs, bushes, starblooms).
		foreach (var node in _gatherNodes)
		{
			if (!node.Available) continue;
			var r = node.Kind == "starbloom" ? GatherFlowerRadius : GatherPropRadius;
			pos = PushCircleOutOfCircle(pos, PlayerFootRadius, node.Sprite.Position, r);
		}

		return pos;
	}

	private static Vector2 PushCircleOutOfCircle(Vector2 p, float rA, Vector2 c, float rB)
	{
		var minDist = rA + rB;
		var diff = p - c;
		var distSq = diff.LengthSquared();
		if (distSq >= minDist * minDist) return p;
		if (distSq < 0.0001f) return c + new Vector2(minDist, 0f);
		var dist = Mathf.Sqrt(distSq);
		return c + (diff / dist) * minDist;
	}

	private static Vector2 PushCircleOutOfSegment(Vector2 p, float rA, Vector2 a, Vector2 b, float rB)
	{
		var ab = b - a;
		var lenSq = ab.LengthSquared();
		var t = lenSq > 0.0001f ? Mathf.Clamp((p - a).Dot(ab) / lenSq, 0f, 1f) : 0f;
		var closest = a + ab * t;
		return PushCircleOutOfCircle(p, rA, closest, rB);
	}

	private static Vector2 PushCircleOutOfDiamond(Vector2 p, float radius, Vector2 center)
	{
		const float halfW = IsoGrid.TileW * 0.5f; // 128
		const float halfH = IsoGrid.TileH * 0.5f; // 64
		const float invSqrt5 = 0.4472136f;
		const float twoInvSqrt5 = 0.8944272f;
		const float centerToEdge = 57.24334f; // 128 / sqrt(5)

		var d = p - center;
		var adx = Mathf.Abs(d.X);
		var ady = Mathf.Abs(d.Y);
		var u = adx / halfW + ady / halfH;
		if (u < 1f)
		{
			// Center of circle is inside the diamond: push out along nearest edge normal.
			var sx = d.X >= 0f ? 1f : -1f;
			var sy = d.Y >= 0f ? 1f : -1f;
			var normal = new Vector2(sx * invSqrt5, sy * twoInvSqrt5);
			var depth = (1f - u) * centerToEdge;
			return p + normal * (depth + radius);
		}

		// Outside the diamond: find closest point on the four diamond edges.
		var vN = center + new Vector2(0f, -halfH);
		var vE = center + new Vector2(halfW, 0f);
		var vS = center + new Vector2(0f, halfH);
		var vW = center + new Vector2(-halfW, 0f);

		var q = ClosestPointOnSegment(p, vN, vE);
		var bestDistSq = p.DistanceSquaredTo(q);
		var q2 = ClosestPointOnSegment(p, vE, vS);
		var d2 = p.DistanceSquaredTo(q2);
		if (d2 < bestDistSq) { bestDistSq = d2; q = q2; }
		q2 = ClosestPointOnSegment(p, vS, vW);
		d2 = p.DistanceSquaredTo(q2);
		if (d2 < bestDistSq) { bestDistSq = d2; q = q2; }
		q2 = ClosestPointOnSegment(p, vW, vN);
		d2 = p.DistanceSquaredTo(q2);
		if (d2 < bestDistSq) { bestDistSq = d2; q = q2; }

		if (bestDistSq >= radius * radius) return p;
		if (bestDistSq < 0.0001f)
		{
			var sx = d.X >= 0f ? 1f : -1f;
			var sy = d.Y >= 0f ? 1f : -1f;
			return p + new Vector2(sx * invSqrt5, sy * twoInvSqrt5) * radius;
		}
		var dist = Mathf.Sqrt(bestDistSq);
		return q + ((p - q) / dist) * radius;
	}

	private static Vector2 ClosestPointOnSegment(Vector2 p, Vector2 a, Vector2 b)
	{
		var ab = b - a;
		var lenSq = ab.LengthSquared();
		var t = lenSq > 0.0001f ? Mathf.Clamp((p - a).Dot(ab) / lenSq, 0f, 1f) : 0f;
		return a + ab * t;
	}

	private static Vector2 SoftSeparationPush(Vector2 p, Vector2 other, float minDist)
	{
		var diff = p - other;
		var distSq = diff.LengthSquared();
		if (distSq >= minDist * minDist) return Vector2.Zero;
		if (distSq < 0.0001f) return new Vector2(minDist * SoftPushFactor, 0f);
		var dist = Mathf.Sqrt(distSq);
		var overlap = minDist - dist;
		return (diff / dist) * (overlap * SoftPushFactor);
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

	// ---- Tamed-helper routing -------------------------------------------
	// The walkable union is rooms joined by corridors, so a straight line
	// between two rooms can cross a fence. Nearest-point clamping would pin
	// a helper walking that line against the fence, so a helper instead
	// steers along a route of corridor-lane waypoints: from its current
	// region to the corridor mouth, down the lane centre, out the far mouth,
	// and on to the destination. Every leg is a straight segment that stays
	// inside the walkable bounds.

	// Region ids: rooms 0..4 match the area ids; corridors 5..8.
	private const int RegionFarm = 0;
	private const int RegionForest = 1;
	private const int RegionMines = 2;
	private const int RegionExotic = 3;
	private const int RegionVillage = 4;
	private const int RegionForestCorridor = 5;
	private const int RegionVillagePath = 6;
	private const int RegionMinesCorridor = 7;
	private const int RegionExoticCorridor = 8;

	private static int HelperRegion(Vector2 grid)
	{
		// Corridors first: their continuous span meets the rooms exactly at
		// the shared edge, so a point on that line counts as the corridor.
		if (IsoGrid.ContainsGridPoint(ForestCorridor, grid)) return RegionForestCorridor;
		if (IsoGrid.ContainsGridPoint(VillagePath, grid)) return RegionVillagePath;
		if (IsoGrid.ContainsGridPoint(MinesCorridor, grid)) return RegionMinesCorridor;
		if (IsoGrid.ContainsGridPoint(ExoticCorridor, grid)) return RegionExoticCorridor;
		if (IsoGrid.ContainsGridPoint(ForestRect, grid)) return RegionForest;
		if (IsoGrid.ContainsGridPoint(VillageRect, grid)) return RegionVillage;
		if (IsoGrid.ContainsGridPoint(MinesRect, grid)) return RegionMines;
		if (IsoGrid.ContainsGridPoint(ExoticRect, grid)) return RegionExotic;
		return RegionFarm;
	}

	private static List<int> RegionNeighbours(int region)
	{
		return region switch
		{
			RegionFarm => new List<int> { RegionForestCorridor, RegionMinesCorridor, RegionExoticCorridor },
			RegionForestCorridor => new List<int> { RegionFarm, RegionForest },
			RegionForest => new List<int> { RegionForestCorridor, RegionVillagePath },
			RegionVillagePath => new List<int> { RegionForest, RegionVillage },
			RegionVillage => new List<int> { RegionVillagePath },
			RegionMinesCorridor => new List<int> { RegionFarm, RegionMines },
			RegionMines => new List<int> { RegionMinesCorridor },
			RegionExoticCorridor => new List<int> { RegionFarm, RegionExotic },
			_ => new List<int> { RegionExoticCorridor },
		};
	}

	// First step on the shortest region path from -> to (BFS on the tree).
	private static int NextRegionToward(int from, int to)
	{
		var prev = new Dictionary<int, int> { [to] = to };
		var queue = new Queue<int>();
		queue.Enqueue(to);
		while (queue.Count > 0)
		{
			var r = queue.Dequeue();
			foreach (var n in RegionNeighbours(r))
			{
				if (prev.ContainsKey(n)) continue;
				prev[n] = r;
				queue.Enqueue(n);
			}
		}
		return prev.TryGetValue(from, out var next) ? next : to;
	}

	// Grid point where a helper enters or leaves a region: lane-centre
	// points just inside corridors, and points just inside room doorways.
	private static Vector2 PortalPoint(int from, int next)
	{
		var corridor = from >= RegionForestCorridor ? from : next;
		var room = from >= RegionForestCorridor ? next : from;
		var inCorridor = next == corridor;
		switch (corridor)
		{
			case RegionForestCorridor: // gx -13..-9, lane centre gy 3.5
				if (room == RegionForest) return inCorridor ? new Vector2(-13f, 3.5f) : new Vector2(-14.5f, 3.5f);
				return inCorridor ? new Vector2(-9f, 3.5f) : new Vector2(-7.5f, 3.5f);
			case RegionVillagePath: // gx -23..-21, lane centre gy 3.5
				if (room == RegionVillage) return inCorridor ? new Vector2(-23f, 3.5f) : new Vector2(-24.5f, 3.5f);
				return inCorridor ? new Vector2(-21f, 3.5f) : new Vector2(-19.5f, 3.5f);
			case RegionMinesCorridor: // gy -11..-9, lane centre gx 1.5
				if (room == RegionMines) return inCorridor ? new Vector2(1.5f, -11f) : new Vector2(1.5f, -12.5f);
				return inCorridor ? new Vector2(1.5f, -9f) : new Vector2(1.5f, -7.5f);
			default: // Exotic corridor gy 12..14, lane centre gx 1.5
				if (room == RegionExotic) return inCorridor ? new Vector2(1.5f, 14f) : new Vector2(1.5f, 15.5f);
				return inCorridor ? new Vector2(1.5f, 12f) : new Vector2(1.5f, 10.5f);
		}
	}

	// How close (world px) a helper must get to its room-side doorway point
	// before heading through the doorway.
	private const float HelperWaypointReach = 12f;

	// World-space point a helper at 'from' should walk straight toward to
	// reach 'dest': dest itself when both are in the same region, otherwise
	// the portal into the next region on the route. Leaving a room for a
	// corridor, it first walks to the room-side doorway point, so the
	// diagonal never clips the fence beside the doorway; from there the
	// segment through the doorway runs straight down the lane.
	private static Vector2 HelperSteerPoint(Vector2 from, Vector2 dest)
	{
		var grid = IsoGrid.WorldToGrid(from);
		// Just inside a room's doorway the continuous region already reads as
		// the room, but a straight line from there to a destination off the
		// lane can clip the fence beside the doorway. Finish entering through
		// the room-side doorway point first.
		var throat = DoorwayThroatPoint(grid);
		// Only while entering: a helper leaving through this doorway is bound
		// for the corridor beyond it and must not be pulled back inside.
		if (throat.HasValue && from.DistanceTo(dest) > HelperWaypointReach
			&& !LeavingThroughDoorway(grid, dest, throat.Value))
		{
			var throatWorld = IsoGrid.GridToWorld(throat.Value.X, throat.Value.Y);
			if (from.DistanceTo(throatWorld) > HelperWaypointReach)
				return throatWorld;
		}
		var a = HelperRegion(grid);
		var b = HelperRegion(IsoGrid.WorldToGrid(dest));
		if (a == b) return dest;
		var next = NextRegionToward(a, b);
		if (a < RegionForestCorridor && next >= RegionForestCorridor)
		{
			var door = PortalPoint(next, a); // room-side doorway point
			var doorWorld = IsoGrid.GridToWorld(door.X, door.Y);
			if (from.DistanceTo(doorWorld) > HelperWaypointReach
				&& !InDoorwayApproach(IsoGrid.WorldToGrid(from), a, next))
				return doorWorld;
		}
		var p = PortalPoint(a, next);
		return IsoGrid.GridToWorld(p.X, p.Y);
	}

	private static bool LeavingThroughDoorway(Vector2 grid, Vector2 dest, Vector2 throat)
	{
		var a = HelperRegion(grid);
		var b = HelperRegion(IsoGrid.WorldToGrid(dest));
		if (a == b || a >= RegionForestCorridor) return false;
		var next = NextRegionToward(a, b);
		if (next < RegionForestCorridor) return false;
		var door = PortalPoint(next, a);
		return door.DistanceTo(throat) < 0.01f;
	}

	// If 'grid' sits in a room's doorway throat — inside the room's
	// continuous span but outside its fence-inset inner bound, in front of a
	// corridor mouth — the room-side doorway point to pass through.
	private static Vector2? DoorwayThroatPoint(Vector2 grid)
	{
		const float laneLo = 2.75f, laneHi = 4.25f;
		const float vlaneLo = 0.75f, vlaneHi = 2.25f;
		var inLane = grid.Y >= laneLo && grid.Y <= laneHi;
		var inVLane = grid.X >= vlaneLo && grid.X <= vlaneHi;
		// Forest east door (forest corridor) and west door (village path).
		if (IsoGrid.ContainsGridPoint(ForestRect, grid) && inLane)
		{
			if (grid.X > ForestRect.End.X - 1f - FenceInset) return new Vector2(-14.5f, 3.5f);
			if (grid.X < ForestRect.Position.X + FenceInset) return new Vector2(-19.5f, 3.5f);
		}
		if (IsoGrid.ContainsGridPoint(VillageRect, grid) && inLane
			&& grid.X > VillageRect.End.X - 1f - FenceInset) return new Vector2(-24.5f, 3.5f);
		if (IsoGrid.ContainsGridPoint(FarmRect, grid))
		{
			if (inLane && grid.X < FarmRect.Position.X + FenceInset) return new Vector2(-7.5f, 3.5f);
			if (inVLane && grid.Y < FarmRect.Position.Y + FenceInset) return new Vector2(1.5f, -7.5f);
			if (inVLane && grid.Y > FarmRect.End.Y - 1f - FenceInset) return new Vector2(1.5f, 10.5f);
		}
		if (IsoGrid.ContainsGridPoint(MinesRect, grid) && inVLane
			&& grid.Y > MinesRect.End.Y - 1f - FenceInset) return new Vector2(1.5f, -12.5f);
		if (IsoGrid.ContainsGridPoint(ExoticRect, grid) && inVLane
			&& grid.Y < ExoticRect.Position.Y + FenceInset) return new Vector2(1.5f, 15.5f);
		return null;
	}

	// The strip of a room directly in front of a corridor doorway, as deep
	// as the room-side doorway point: from anywhere in it the straight
	// segment to the corridor-side portal stays inside the doorway opening.
	private static bool InDoorwayApproach(Vector2 grid, int room, int corridor)
	{
		const float laneLo = 2.75f, laneHi = 4.25f; // gy 3..4 lanes, side inset
		const float vlaneLo = 0.75f, vlaneHi = 2.25f; // gx 1..2 lanes, side inset
		switch (corridor)
		{
			case RegionForestCorridor:
				return room == RegionForest
					? grid.X >= -15.5f && grid.Y >= laneLo && grid.Y <= laneHi
					: grid.X <= -6.5f && grid.Y >= laneLo && grid.Y <= laneHi;
			case RegionVillagePath:
				return room == RegionVillage
					? grid.X >= -25.5f && grid.Y >= laneLo && grid.Y <= laneHi
					: grid.X <= -18.5f && grid.Y >= laneLo && grid.Y <= laneHi;
			case RegionMinesCorridor:
				return room == RegionMines
					? grid.Y >= -13.5f && grid.X >= vlaneLo && grid.X <= vlaneHi
					: grid.Y <= -6.5f && grid.X >= vlaneLo && grid.X <= vlaneHi;
			default:
				return room == RegionExotic
					? grid.Y <= 16.5f && grid.X >= vlaneLo && grid.X <= vlaneHi
					: grid.Y >= 9.5f && grid.X >= vlaneLo && grid.X <= vlaneHi;
		}
	}
}
