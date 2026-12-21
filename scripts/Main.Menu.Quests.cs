using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Quests tab: the three villager quests and their live state. No
/// spoilers beyond the current design — requirement, reward, state.
public partial class Main : Node2D
{
	private List<MenuSection> BuildQuestSections()
	{
		return new List<MenuSection>
		{
			MakeSection("Mabel",
				$"State: {QuestState(_tracerQuest)}",
				"Requirement: bring 3 corn",
				"Reward: 30g"),
			MakeSection("Pip",
				$"State: {QuestState(_dvaQuest)}",
				"Requirement: bring 2 berries",
				"Reward: 1 strange corn"),
			MakeSection("Bram",
				$"State: {QuestState(_sombraQuest)}",
				"Requirement: sell your first strange corn to Bram",
				"Reward: +10g on that sale")
		};
	}

	private static string QuestState(int state) => state switch
	{
		1 => "active",
		2 => "done",
		_ => "not offered"
	};
}
