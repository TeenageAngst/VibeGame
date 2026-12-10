using System;
using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// <summary>
/// Unified menu system: one UI-mode field and one reusable centred
/// panel (start / pause / tab / slot picker / confirm). The world is
/// frozen by gating _PhysicsProcess on <see cref="WorldFrozen"/> —
/// never by GetTree().Paused. Selection is plain labels (`> ` prefix,
/// highlight colour), so nothing can steal keyboard focus.
/// </summary>
public partial class Main : Node2D
{
	private enum UiMode { Playing, StartMenu, PauseMenu, TabMenu, SlotPicker, ConfirmNewGame }

	private enum MenuTab { Bag, Craft, Quests, Help }

	private enum MenuAction
	{
		None, NewGame, LoadGame, SaveGame, Resume, Exit,
		Slot1, Slot2, Slot3, Back, ConfirmYes, ConfirmNo
	}

	private enum MenuLineStyle { Body, Section, Dim, Good, Warn }

	// One rendered body line. Content builders return these, never
	// Labels: the renderer owns all presentation.
	private readonly record struct MenuLine(string Text, MenuLineStyle Style = MenuLineStyle.Body);

	private sealed class MenuSection
	{
		public string Title = "";
		public List<MenuLine> Lines = new();
	}

	private sealed class MenuOption
	{
		public string Text = "";
		public MenuAction Action;
		public bool Disabled;
	}

	// Pending boot state survives the scene reload that New Game / Load
	// uses. Set before ReloadCurrentScene, consumed at the end of _Ready.
	private static SaveData? _pendingLoad;
	private static bool _pendingNewGame;
	// Set when a pending load fails to apply. Survives the reload into
	// the start menu, where it is shown in red, and clears only when
	// the player starts or loads.
	private static string _bootError = "";

	private static readonly Color MenuAccent = new(1f, 0.9f, 0.55f);
	private static readonly Color MenuTextColor = new(0.88f, 0.88f, 0.9f);
	private static readonly Color MenuDimColor = new(0.6f, 0.6f, 0.66f);
	private static readonly Color MenuGoodColor = new(0.75f, 0.95f, 0.75f);
	private static readonly Color MenuWarnColor = new(1f, 0.6f, 0.5f);

	private UiMode _uiMode = UiMode.Playing;
	private MenuTab _menuTab = MenuTab.Bag;
	private int _menuIndex;
	private UiMode _menuReturnMode = UiMode.PauseMenu;
	private UiMode _confirmReturnMode = UiMode.SlotPicker;
	private bool _confirmOverwrite;
	private int _pendingSlot = -1;

	private Control _menuRoot = null!;
	private Label _menuTitle = null!;
	private Label _menuSubtitle = null!;
	private HBoxContainer _menuTabBar = null!;
	private HBoxContainer _menuContent = null!;
	private Label _menuFooter = null!;
	private readonly List<Label> _tabLabels = new();
	private readonly List<MenuOption> _menuOptions = new();

	private bool WorldFrozen => _uiMode is UiMode.StartMenu or UiMode.PauseMenu or UiMode.TabMenu or UiMode.SlotPicker or UiMode.ConfirmNewGame;

	private void BuildMenuUi()
	{
		_menuRoot = new Control
		{
			Name = "MenuRoot",
			Visible = false,
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		_menuRoot.SetAnchorsPreset(Control.LayoutPreset.FullRect);

		var dim = new ColorRect
		{
			Name = "MenuDim",
			Color = new Color(0f, 0f, 0f, 0.62f),
			MouseFilter = Control.MouseFilterEnum.Ignore
		};
		dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_menuRoot.AddChild(dim);

		var panel = new PanelContainer { Name = "MenuPanel" };
		panel.SetAnchorsPreset(Control.LayoutPreset.Center);
		panel.OffsetLeft = -450;
		panel.OffsetTop = -280;
		panel.OffsetRight = 450;
		panel.OffsetBottom = 280;
		panel.AddThemeStyleboxOverride("panel", PanelStyle());

		var vbox = new VBoxContainer();
		vbox.AddThemeConstantOverride("separation", 10);
		_menuTitle = MakeHudLabel("", 34, MenuAccent);
		_menuSubtitle = MakeHudLabel("", 18, MenuDimColor);
		_menuTabBar = new HBoxContainer { Visible = false };
		_menuTabBar.AddThemeConstantOverride("separation", 26);
		foreach (var tabName in new[] { "Bag", "Craft", "Quests", "Help" })
		{
			var label = MakeHudLabel(tabName, 20, MenuDimColor);
			_tabLabels.Add(label);
			_menuTabBar.AddChild(label);
		}
		_menuContent = new HBoxContainer
		{
			SizeFlagsVertical = Control.SizeFlags.ExpandFill
		};
		_menuContent.AddThemeConstantOverride("separation", 28);
		_menuFooter = MakeHudLabel("", 16, MenuDimColor);
		vbox.AddChild(_menuTitle);
		vbox.AddChild(_menuSubtitle);
		vbox.AddChild(_menuTabBar);
		vbox.AddChild(_menuContent);
		vbox.AddChild(_menuFooter);
		panel.AddChild(vbox);
		_menuRoot.AddChild(panel);
		GetNode<CanvasLayer>("UI").AddChild(_menuRoot);
	}

	// Consume the static pending boot state at the end of _Ready.
	private void ApplyBootState()
	{
		var load = _pendingLoad;
		var newGame = _pendingNewGame;
		_pendingNewGame = false;

		if (load != null)
		{
			try
			{
				ApplySave(load);
			}
			catch (Exception e)
			{
				// Do not boot into Playing with a half-applied save.
				// Drop it, remember why, and reload into the start
				// menu; the next _Ready sees no pending state.
				_pendingLoad = null;
				_bootError = OneLine($"Load failed: {e.Message}");
				GD.PrintErr($"[save] Failed to apply save: {e.Message}");
				// Keep the world frozen for the rest of this frame;
				// the reload lands on the start menu next frame.
				_uiMode = UiMode.StartMenu;
				GetTree().ReloadCurrentScene();
				return;
			}
			_pendingLoad = null;
			_bootError = "";
			_uiMode = UiMode.Playing;
			GD.Print("[menu] Loaded save.");
		}
		else if (newGame)
		{
			_bootError = "";
			_uiMode = UiMode.Playing;
			GD.Print("[menu] New game started.");
		}
		else
		{
			GD.Print("[menu] Start menu opened.");
			EntryStartMenu();
			return;
		}
		RefreshMenu();
	}

	private static string OneLine(string text)
	{
		var line = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
		return line.Length > 90 ? line[..87] + "..." : line;
	}

	private void RefreshMenu()
	{
		if (_menuRoot == null) return;
		_menuSubtitle.AddThemeColorOverride("font_color", MenuDimColor);
		_menuRoot.Visible = _uiMode != UiMode.Playing;
		if (!_menuRoot.Visible) return;

		_menuTabBar.Visible = _uiMode == UiMode.TabMenu;
		ClearMenuContent();
		switch (_uiMode)
		{
			case UiMode.StartMenu: BuildStartMenu(); break;
			case UiMode.PauseMenu: BuildPauseMenu(); break;
			case UiMode.TabMenu: BuildTabMenu(); break;
			case UiMode.SlotPicker: BuildSlotPicker(); break;
			case UiMode.ConfirmNewGame: BuildConfirmMenu(); break;
			default: break;
		}
	}

	private void BuildStartMenu()
	{
		_menuTitle.Text = "VibeGame";
		if (_bootError.Length > 0)
		{
			_menuSubtitle.Text = _bootError;
			_menuSubtitle.AddThemeColorOverride("font_color", MenuWarnColor);
		}
		else
		{
			_menuSubtitle.Text = "A small farm at the edge of something strange.";
		}
		_menuOptions.Clear();
		_menuOptions.Add(new MenuOption { Text = "New Game", Action = MenuAction.NewGame });
		var hasSaves = HasAnySave();
		_menuOptions.Add(new MenuOption
		{
			Text = hasSaves ? "Load Game" : "Load Game  (no saves)",
			Action = MenuAction.LoadGame,
			Disabled = !hasSaves
		});
		_menuOptions.Add(new MenuOption { Text = "Exit", Action = MenuAction.Exit });
		ClampMenuIndex();
		RenderOptions();
		_menuFooter.Text = "↑/↓ select  ·  E/Enter confirm";
	}

	private void BuildPauseMenu()
	{
		_menuTitle.Text = "Paused";
		_menuSubtitle.Text = $"{CurrentAreaName()} — the world holds its breath.";
		_menuOptions.Clear();
		_menuOptions.Add(new MenuOption { Text = "Resume", Action = MenuAction.Resume });
		_menuOptions.Add(new MenuOption { Text = "Save Game", Action = MenuAction.SaveGame });
		_menuOptions.Add(new MenuOption { Text = "Load Game", Action = MenuAction.LoadGame });
		_menuOptions.Add(new MenuOption { Text = "New Game", Action = MenuAction.NewGame });
		_menuOptions.Add(new MenuOption { Text = "Exit", Action = MenuAction.Exit });
		ClampMenuIndex();
		RenderOptions();
		_menuFooter.Text = "↑/↓ select  ·  E/Enter confirm  ·  Esc resume";
	}

	private void BuildTabMenu()
	{
		_menuTitle.Text = "Menu";
		_menuSubtitle.Text = $"{CurrentAreaName()}  ·  {_gold}g  ·  Influence {_influence} / {Influence.Max}";
		_menuOptions.Clear();
		RefreshTabBar();
		switch (_menuTab)
		{
			case MenuTab.Bag:
				RenderSections(BuildBagSections(), twoColumns: true);
				break;
			case MenuTab.Craft:
				RenderSections(BuildCraftSections(), twoColumns: false);
				break;
			case MenuTab.Quests:
				RenderSections(BuildQuestSections(), twoColumns: false);
				break;
			case MenuTab.Help:
				RenderSections(BuildHelpSections(), twoColumns: false);
				break;
		}
		_menuFooter.Text = "←/→ tabs  ·  1–5 craft  ·  Tab/Esc close";
	}

	private void RefreshTabBar()
	{
		var names = new[] { "Bag", "Craft", "Quests", "Help" };
		for (var i = 0; i < _tabLabels.Count; i++)
		{
			var active = (MenuTab)i == _menuTab;
			_tabLabels[i].Text = active ? $"[ {names[i]} ]" : names[i];
			_tabLabels[i].AddThemeColorOverride("font_color", active ? MenuAccent : MenuDimColor);
		}
	}

	private void BuildSlotPicker()
	{
		_menuTitle.Text = _slotLoadMode ? "Load Game" : "Save Game";
		_menuSubtitle.Text = _slotError.Length > 0
			? _slotError
			: _slotMessage.Length > 0 ? _slotMessage : "Choose a slot.";
		if (_slotError.Length > 0)
			_menuSubtitle.AddThemeColorOverride("font_color", MenuWarnColor);
		_menuOptions.Clear();
		for (var i = 0; i < SlotCount; i++)
		{
			var info = _slots[i];
			_menuOptions.Add(new MenuOption
			{
				Text = info.HasFile ? $"Slot {i + 1}  —  {info.Summary}" : $"Slot {i + 1}  —  Empty",
				Action = (MenuAction)((int)MenuAction.Slot1 + i)
			});
		}
		_menuOptions.Add(new MenuOption { Text = "Back", Action = MenuAction.Back });
		ClampMenuIndex();
		RenderOptions();
		_menuFooter.Text = "↑/↓ select  ·  E/Enter confirm  ·  Esc back";
	}

	private void BuildConfirmMenu()
	{
		if (_confirmOverwrite)
		{
			_menuTitle.Text = "Overwrite Save?";
			_menuSubtitle.Text = $"Slot {_pendingSlot} already has a save. This cannot be undone.";
		}
		else
		{
			_menuTitle.Text = "Start New Game?";
			_menuSubtitle.Text = "Your current farm will be cleared.";
		}
		_menuOptions.Clear();
		_menuOptions.Add(new MenuOption { Text = "Yes", Action = MenuAction.ConfirmYes });
		_menuOptions.Add(new MenuOption { Text = "No", Action = MenuAction.ConfirmNo });
		ClampMenuIndex();
		RenderOptions();
		_menuFooter.Text = "↑/↓ select  ·  E/Enter confirm  ·  Esc cancel";
	}

	private void RenderOptions()
	{
		var vbox = new VBoxContainer();
		vbox.AddThemeConstantOverride("separation", 8);
		for (var i = 0; i < _menuOptions.Count; i++)
		{
			var option = _menuOptions[i];
			var selected = i == _menuIndex;
			var prefix = selected ? "> " : "   ";
			var color = option.Disabled ? MenuDimColor
				: selected ? MenuAccent
				: MenuTextColor;
			vbox.AddChild(MakeHudLabel(prefix + option.Text, 22, color));
		}
		_menuContent.AddChild(vbox);
	}

	private void RenderSections(List<MenuSection> sections, bool twoColumns)
	{
		if (!twoColumns)
		{
			var column = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
			column.AddThemeConstantOverride("separation", 14);
			foreach (var section in sections) AddSection(column, section);
			_menuContent.AddChild(column);
			return;
		}

		var left = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		var right = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		left.AddThemeConstantOverride("separation", 14);
		right.AddThemeConstantOverride("separation", 14);

		var total = 0;
		foreach (var section in sections) total += section.Lines.Count + 1;
		var running = 0;
		foreach (var section in sections)
		{
			if (running < total / 2) AddSection(left, section);
			else AddSection(right, section);
			running += section.Lines.Count + 1;
		}
		_menuContent.AddChild(left);
		_menuContent.AddChild(right);
	}

	private void AddSection(VBoxContainer parent, MenuSection section)
	{
		var box = new VBoxContainer();
		box.AddThemeConstantOverride("separation", 1);
		box.AddChild(MakeHudLabel(section.Title, 19, MenuAccent));
		foreach (var line in section.Lines)
		{
			var color = line.Style switch
			{
				MenuLineStyle.Dim => MenuDimColor,
				MenuLineStyle.Good => MenuGoodColor,
				MenuLineStyle.Warn => MenuWarnColor,
				_ => MenuTextColor
			};
			box.AddChild(MakeHudLabel("  " + line.Text, 17, color));
		}
		parent.AddChild(box);
	}

	private void ClearMenuContent()
	{
		foreach (var child in _menuContent.GetChildren())
		{
			_menuContent.RemoveChild(child);
			child.QueueFree();
		}
	}

	private static MenuSection MakeSection(string title, params string[] lines)
	{
		var section = new MenuSection { Title = title };
		foreach (var line in lines) section.Lines.Add(new MenuLine(line));
		return section;
	}

	private void ClampMenuIndex()
	{
		_menuIndex = _menuOptions.Count == 0
			? 0
			: Mathf.Clamp(_menuIndex, 0, _menuOptions.Count - 1);
	}

	private void MoveSelection(int direction)
	{
		if (_menuOptions.Count == 0) return;
		_menuIndex = (_menuIndex + direction + _menuOptions.Count) % _menuOptions.Count;
		RefreshMenu();
	}

	private void EntryStartMenu()
	{
		_uiMode = UiMode.StartMenu;
		_menuIndex = 0;
		RefreshMenu();
	}

	private void OpenPauseMenu()
	{
		_uiMode = UiMode.PauseMenu;
		_menuIndex = 0;
		RefreshMenu();
	}

	private void ResumeGame()
	{
		_uiMode = UiMode.Playing;
		RefreshMenu();
	}

	private void OpenTabMenu(MenuTab tab)
	{
		_menuTab = tab;
		_uiMode = UiMode.TabMenu;
		RefreshMenu();
	}

	private void CloseTabMenu()
	{
		_uiMode = UiMode.Playing;
		RefreshMenu();
	}

	private void CycleTab(int direction)
	{
		const int count = 4;
		_menuTab = (MenuTab)(((int)_menuTab + direction + count) % count);
		RefreshMenu();
	}

	private void StartNewGame()
	{
		_pendingLoad = null;
		_pendingNewGame = true;
		_bootError = "";
		GD.Print("[menu] Starting a new game.");
		GetTree().ReloadCurrentScene();
	}

	private void OpenConfirmNewGame()
	{
		_confirmOverwrite = false;
		_pendingSlot = -1;
		_confirmReturnMode = UiMode.PauseMenu;
		_uiMode = UiMode.ConfirmNewGame;
		_menuIndex = 1; // default to No — destructive
		RefreshMenu();
	}

	private void HandleMenuKey(Key key)
	{
		switch (_uiMode)
		{
			case UiMode.StartMenu:
				if (IsUpKey(key)) MoveSelection(-1);
				else if (IsDownKey(key)) MoveSelection(1);
				else if (IsConfirmKey(key)) ConfirmSelection();
				break;
			case UiMode.PauseMenu:
				if (IsUpKey(key)) MoveSelection(-1);
				else if (IsDownKey(key)) MoveSelection(1);
				else if (IsConfirmKey(key)) ConfirmSelection();
				else if (key == Key.Escape || key == Key.M) ResumeGame();
				break;
			case UiMode.TabMenu:
				if (key == Key.Escape || key == Key.Tab) CloseTabMenu();
				else if (key is Key.Left or Key.A) CycleTab(-1);
				else if (key is Key.Right or Key.D) CycleTab(1);
				else if (_menuTab == MenuTab.Craft && key >= Key.Key1 && key <= Key.Key5)
				{
					CraftRecipe((int)key - (int)Key.Key1 + 1);
					RefreshMenu();
				}
				break;
			case UiMode.SlotPicker:
				if (IsUpKey(key)) MoveSelection(-1);
				else if (IsDownKey(key)) MoveSelection(1);
				else if (IsConfirmKey(key)) ConfirmSelection();
				else if (key == Key.Escape) BackOutOfSlotPicker();
				break;
			case UiMode.ConfirmNewGame:
				if (IsUpKey(key)) MoveSelection(-1);
				else if (IsDownKey(key)) MoveSelection(1);
				else if (IsConfirmKey(key)) ConfirmSelection();
				else if (key == Key.Escape) CancelConfirm();
				break;
		}
	}

	private void ConfirmSelection()
	{
		if (_menuIndex < 0 || _menuIndex >= _menuOptions.Count) return;
		var option = _menuOptions[_menuIndex];
		if (option.Disabled) return;
		switch (option.Action)
		{
			case MenuAction.NewGame:
				if (_uiMode == UiMode.StartMenu) StartNewGame();
				else OpenConfirmNewGame();
				break;
			case MenuAction.LoadGame:
				OpenSlotPicker(loadMode: true);
				break;
			case MenuAction.SaveGame:
				OpenSlotPicker(loadMode: false);
				break;
			case MenuAction.Resume:
				ResumeGame();
				break;
			case MenuAction.Exit:
				GetTree().Quit();
				break;
			case MenuAction.Slot1:
			case MenuAction.Slot2:
			case MenuAction.Slot3:
				HandleSlot((int)option.Action - (int)MenuAction.Slot1);
				break;
			case MenuAction.Back:
				BackOutOfSlotPicker();
				break;
			case MenuAction.ConfirmYes:
				HandleConfirmYes();
				break;
			case MenuAction.ConfirmNo:
				CancelConfirm();
				break;
		}
	}

	private static bool IsConfirmKey(Key key) => key is Key.Enter or Key.KpEnter or Key.E;

	private static bool IsUpKey(Key key) => key is Key.Up or Key.W;

	private static bool IsDownKey(Key key) => key is Key.Down or Key.S;
}
