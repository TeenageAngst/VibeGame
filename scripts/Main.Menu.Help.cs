using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Help tab: the full controls list, updated for the new menu keys.
/// The old H overlay is gone; this is where every key lives now.
public partial class Main : Node2D
{
	private List<MenuSection> BuildHelpSections()
	{
		return new List<MenuSection>
		{
			MakeSection("Farm",
				"Move — arrow keys / WASD",
				"E — interact with the highlighted target",
				"Space / Left-Click — attack (directional swing)",
				"Z — cycle the selected seed · V — toggle target highlight",
				"Q — sell corn · B — buy corn (10g) · R — eat corn",
				"F — eat a meal or preserves · G — fertilise a highlighted growing plot",
				"T — tame a nearby wild critter (feed it a strange corn)",
				"N — build mode (1–5 pick a building · mouse: place · right-click/Esc: cancel)",
				"X — demolish a building in build mode (half-cost refund)",
				"Esc — close a panel, or quit"),
			MakeSection("Menus",
				"Tab — menu (Bag / Craft / Quests / Help)",
				"C — open the Craft tab · H — open the Help tab",
				"M — pause · Esc — back / resume",
				"↑/↓ select · E/Enter confirm · ←/→ switch tabs"),
			MakeSection("Sombra's apothecary",
				"1 / 2 — buy · S — sell · Esc — close",
				"Talk to Sombra to open it; the world keeps ticking.")
		};
	}
}
