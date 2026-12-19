using Godot;

namespace VibeGame;

/// <summary>
/// Pure isometric-grid math and the rect clamp helpers. No game state
/// lives here: every method is a pure function of its arguments, so the
/// map/areas system (Main.World.cs), the NPC clamp and the player clamp
/// can share it without touching Main's fields. Moved verbatim from
/// Main.cs in refactor/split-main; only the qualification changed.
/// </summary>
public static class IsoGrid
{
	// Isometric grid sizing for Kenney 256x512 tiles (diamond is 256x128).
	public const int TileW = 256;
	public const int TileH = 128;

	public static Vector2 GridToWorld(int gx, int gy)
	{
		// Standard 2:1 isometric projection.
		var x = (gx - gy) * (TileW / 2);
		var y = (gx + gy) * (TileH / 2);
		return new Vector2(x, y);
	}

	public static Vector2 GridToWorld(float gx, float gy)
	{
		var x = (gx - gy) * (TileW / 2f);
		var y = (gx + gy) * (TileH / 2f);
		return new Vector2(x, y);
	}

	// Inverse of GridToWorld: world position -> fractional grid coords.
	public static Vector2 WorldToGrid(Vector2 world)
	{
		var a = world.X / (TileW / 2f);
		var b = world.Y / (TileH / 2f);
		return new Vector2((a + b) / 2f, (b - a) / 2f);
	}

	// Offset places the tile's ground-diamond center at the node position.
	// For a 256x512 Kenney tile, the diamond center sits around y=384 from image top.
	public static Vector2 TileOffset() => new(-128, -384);

	// MEASURED (2026-12-17, alpha-bbox sweep of art/terrain/views and the
	// Kenney Isometric pack): every tile frame — generated ground tiles
	// (diamond rows 373..511, center 442.0) AND the Kenney tiles
	// (dirtFarmland_E / dirt_E, rows 374..511, center 442.5) — carries its
	// diamond ~58px BELOW the row-384 the TileOffset comment assumes, so
	// the visible ground sits 58px under the logical GridToWorld center.
	// Characters and crops follow the feet@~480 contract and land inside
	// that diamond (feet at +95..96 vs diamond span -11..+128), which is
	// why they read as planted. Ground-PLANE overlay shapes drawn from
	// GridToWorld corners (plot border, target ring, demolish outline)
	// landed on the logical diamond instead and hovered 58px above the
	// visible soil — the owner-reported "floating black squares". Drop
	// those overlays by this amount to sit on the visible ground. Do NOT
	// "fix" TileOffset itself: collision (WorldToGrid), characters and
	// every sprite are balanced around the current convention.
	public const float TileDiamondDrop = 58f;

	// The offset for STANDING things whose art carries its feet at
	// y=480 in a 256x512 frame (crops, gather nodes, trees/decor,
	// showcase props, critters, villagers): 480 - 422 = 58 =
	// TileDiamondDrop, so the feet land on the VISIBLE diamond center
	// — the same line the plot border and target ring sit on. Owner
	// alignment pass 2026-12-19: before this, feet lines were scattered
	// across +0 (NPCs, player shadow), +40 with a +40 x bias (critters),
	// ~+70 (player body) and +96 (crops/gather), and everything read as
	// floating or offset from its tile. Requires sprite scale 1; a
	// scaled sprite drifts its feet by (scale - 1) * 58.
	public static Vector2 FootOffset() => new(-128, -422);

	// Clamp a fractional grid position into one rect: the rect's cells
	// span [min - 0.5, max + 0.5] in continuous grid space, so adjacent
	// rects (farm edge / corridor edge) meet exactly and the player can
	// walk through a corridor mouth without snapping.
	public static Vector2 ClampToRect(Vector2 grid, Rect2I rect)
	{
		var x = Mathf.Clamp(grid.X, rect.Position.X - 0.5f, rect.End.X - 0.5f);
		var y = Mathf.Clamp(grid.Y, rect.Position.Y - 0.5f, rect.End.Y - 0.5f);
		return new Vector2(x, y);
	}

	// A rect covering cells [min, max] spans [min - 0.5, max + 0.5]
	// in continuous grid space (same bounds as ClampToRect).
	public static bool ContainsGridPoint(Rect2I rect, Vector2 grid)
	{
		return grid.X >= rect.Position.X - 0.5f && grid.X <= rect.End.X - 0.5f
			&& grid.Y >= rect.Position.Y - 0.5f && grid.Y <= rect.End.Y - 0.5f;
	}
}
