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
				"E — talk · plant · harvest · gather (nearest)",
				"Space — swing tool",
				"Q — sell corn · B — buy a seed (5g) · R — eat corn",
				"F — eat a meal or preserves · G — fertilise a growing plot",
				"T — tame a critter (feed it a strange corn)",
				"Esc — close a panel, or quit"),
			MakeSection("Menus",
				"Tab — menu (Bag / Craft / Quests / Help)",
				"C — open the Craft tab · H — open the Help tab",
				"M — pause · Esc — back / resume",
				"↑/↓ select · E/Enter confirm · ←/→ switch tabs"),
			MakeSection("Bram's shop",
				"1 / 2 / 3 — buy · S — sell · Esc — close",
				"Talk to Bram to open it; the world keeps ticking.")
		};
	}
}
