using Godot;

namespace VibeGame;

/// <summary>
/// Influence tuning and the pure tier / name / message / tint lookups.
/// No state: Main owns _influence and _influenceTier; this is just the
/// numbers. Moved verbatim from Main.cs in refactor/split-main.
/// </summary>
public static class Influence
{
	// Influence tuning.
	public const int Max = 100;
	public const int PerExoticHarvest = 10;

	// Exotic gate: the south corridor and grove only join the walkable
	// union once Influence tier 1 is reached (25 Influence — three
	// exotic harvests, or one harvest plus... see Influence tuning).
	// One simple gate, no lock system.
	public const int GateTier = 1;

	// Tier-2 unlock (feat/tier2): the starlight-preserves recipe
	// (1 strange corn + 2 berries, eaten with F for a full energy
	// restore) only exists once the farm has changed this far.
	// Tier 3 stays flavour — see NOTES.md.
	public const int PreservesTier = 2;

	public static int Tier(int influence) =>
		influence >= 75 ? 3 : influence >= 50 ? 2 : influence >= 25 ? 1 : 0;

	public static string TierName(int tier) => tier switch
	{
		3 => "Gloom Hollow",
		2 => "The farm is changing",
		1 => "Something stirs",
		_ => "Sunny Acres"
	};

	public static string TierMessage(int tier) => tier switch
	{
		3 => "The farm hums with strange light. The village will notice.",
		2 => "Shadows linger a little longer here now.",
		1 => "The corn hums faintly at dusk. Something is stirring.",
		_ => ""
	};

	public static Color Tint(int tier) => tier switch
	{
		3 => new Color(0.55f, 0.45f, 0.95f),
		2 => new Color(0.7f, 0.6f, 1f),
		1 => new Color(0.85f, 0.8f, 1f),
		_ => Colors.White
	};
}
