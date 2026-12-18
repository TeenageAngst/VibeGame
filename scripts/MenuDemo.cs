using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// PROTOTYPE // DEMO - standalone Y2K menu vibe test mirroring the reference
/// demo as closely as Godot allows: six screens (boot gate, main, newgame,
/// load, settings, credits, about) each with its own palette crossfade,
/// chrome bars with slide-in + selection motion, corner back/music orbs,
/// toasts, a scrolling credits panel, CRT scanlines and a flash on change.
/// Nothing here is wired into the game; the reusable pieces carry forward.
/// HUD chrome follows the reference's DOM layout (spec §1/§5/§8).
/// </summary>
public partial class MenuDemo : Node3D
{
	private enum Screen { Boot, Main, NewGame, Load, Settings, Credits, About }

	private MenuWorld _world = null!;
	private MenuTiles3D _tiles = null!;
	private MenuBaker _baker = null!;
	private MenuAudio _audio = null!;
	private readonly Stack<Screen> _stack = new();
	private readonly List<Orb> _orbs = new();
	private Orb? _musicOrb;
	private readonly List<CrystalButton> _crystalBtns = new();
	private Label _hudTopLeft = null!;
	private Label _hudDot = null!;

	private TextureRect _titleBlock = null!;
	private Label _titleSub = null!;
	private TextureRect _headBlock = null!;
	private Label _headTag = null!;
	private ColorRect _flash = null!;
	private ColorRect _crt = null!;
	private CanvasLayer _panelLayer = null!;
	private ColorRect _panelBg = null!;
	private ColorRect _panelBorder = null!;
	private Label _panelText = null!;
	private Control _panelClip = null!;
	private float _fs = 1.5f;
	private Vector2 _panelTextBase;
	private CanvasLayer _hudLayer = null!;
	private Label _stateLabel = null!;
	private Control _exitBtn = null!;
	private Label _exitLabel = null!;
	private ColorRect _toastBg = null!;
	private Label _toast = null!;
	private Control _bootOverlay = null!;
	private Control _pressStart = null!;
	private ColorRect _loadTrack = null!;
	private ColorRect _loadFill = null!;

	private Screen _screen = Screen.Boot;
	private bool _busy;
	private bool _bootPressed;
	private bool _crtOn = false; // owner directive: CRT filter off by default
	private bool _swayOn = true;
	private int _musicVol = 80;
	private int _sfxVol = 80;
	private string _difficulty = "NORMAL";
	private float _creditsScroll;

	/// <summary>X center of the crystal footer row: screen middle, under the
	/// menu. The row sits at z=2.2 (in front of the bars) and the bars are
	/// raised (MenuLayout.TopY) so the two never collide.</summary>
	private const float FooterCenterX = 0f;

	/// <summary>§6 credits panel rows, verbatim from the reference HTML:
	/// (role, name) pairs, role 10px tracked #8fd8ff, name 19px bold #fff.</summary>
	private static readonly (string Role, string Name)[] CreditRows =
	{
		("GAME DIRECTOR", "KITTYS"),
		("MENU SYSTEM", "CHROME & GEL DEPT."),
		("MUSIC", "174 BPM OF REGRET"),
		("SOUND EFFECTS", "ORGAN WAH · WHO"),
		("3D LANDSCAPES", "BRYCE, IN SPIRIT"),
		("SPECIAL THANKS", "THE MEMORY CARD"),
		("NO POLYGONS WERE", "HARMED · MUCH"),
	};

	private const string AboutText =
		"ABOUT THIS DEMO\n\n" +
		"A CLICK-THROUGH PROTOTYPE FOR THE\n" +
		"VIBEGAME MENU SYSTEM, BUILT LIKE IT IS\n" +
		"2001 AND NOBODY CAN STOP US.\n\n" +
		"EVERY MENU ITEM IS A REAL 3D CHROME BAR\n" +
		"FLOATING OVER A BRYCE-STYLE CHECKERBOARD\n" +
		"WORLD. EACH SCREEN GETS ITS OWN SHAPES\n" +
		"AND COLORS, SO YOU KNOW WHERE YOU ARE\n" +
		"FROM ACROSS THE ROOM.\n\n" +
		"FORWARD PLAYS THE BRIGHT ORGAN WAH.\n" +
		"BACK PLAYS THE DESCENDING WHOA.\n" +
		"THE MUSIC IS SYNTHESIZED LIVE -\n" +
		"DRUM & BASS, OR GABBA IF YOU ARE\n" +
		"FEELING UNWELL.\n";

	// Screen taglines, verbatim from the reference palette table (§2).
	private static string TaglineFor(Screen s) => s switch
	{
		Screen.NewGame => "Choose your punishment",
		Screen.Load => "Memory card · slot 1",
		Screen.Settings => "Adjust the machine",
		Screen.Credits => "The beautiful people",
		Screen.About => "What is this thing",
		_ => "",
	};

	public override async void _Ready()
	{
		try
		{
			// Shot-driver runs (VIBE_MENU_SHOTS set) stay windowed so
			// automated captures don't seize the owner's display. Owner
			// preference: windowed by default; opt into fullscreen with
			// VIBE_MENU_FULLSCREEN=1.
			if (OS.GetEnvironment("VIBE_MENU_FULLSCREEN") != ""
				&& OS.GetEnvironment("VIBE_MENU_SHOTS") == "")
				DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);

			_world = new MenuWorld { Name = "World" };
			AddChild(_world);

			_tiles = new MenuTiles3D { Name = "Tiles" };
			_world.TileAnchor.AddChild(_tiles);

			_baker = new MenuBaker { Name = "Baker" };
			AddChild(_baker);

			_audio = new MenuAudio { Name = "Audio" };
			AddChild(_audio);
			_ = _audio.PrebakeAsync(); // sfx/music join once rendered

			BuildHud();
			await BuildTitleBlock();
			BuildOrbs();
			BuildCrystalFooter();
			await EnterScreen(Screen.Boot);
		}
		catch (Exception e)
		{
			GD.PrintErr("[MenuDemo] boot failed: ", e);
		}
	}

	// ---------------------------------------------------------------- screens

	private static MenuPalette PaletteFor(Screen s) => s switch
	{
		Screen.NewGame => MenuWorld.NewGame,
		Screen.Load => MenuWorld.Load,
		Screen.Settings => MenuWorld.Settings,
		Screen.Credits => MenuWorld.Credits,
		Screen.About => MenuWorld.About,
		_ => MenuWorld.Main,
	};

	private (string Label, bool Disabled, string Sub, string? Value, BarGlyph Glyph, Action Action)[] BarsFor(Screen s) => s switch
	{
		Screen.Main => new (string, bool, string, string?, BarGlyph, Action)[]
		{
			("NEW GAME", false, "start a fresh save", null, BarGlyph.Chevron, () => _ = Goto(Screen.NewGame)),
			("LOAD GAME", false, "memory card · slot 1", null, BarGlyph.Chevron, () => _ = Goto(Screen.Load)),
			("SETTINGS", false, "sound · picture · sway", null, BarGlyph.Chevron, () => _ = Goto(Screen.Settings)),
			("CREDITS", false, "who made this", null, BarGlyph.Chevron, () => _ = Goto(Screen.Credits)),
			("ABOUT", false, "what is this thing", null, BarGlyph.Chevron, () => _ = Goto(Screen.About)),
		},
		Screen.NewGame => new (string, bool, string, string?, BarGlyph, Action)[]
		{
			("EASY", false, "cozy mode", null, Radio("EASY"), () => SelectDifficulty("EASY")),
			("NORMAL", false, "", null, Radio("NORMAL"), () => SelectDifficulty("NORMAL")),
			("HARD", false, "", null, Radio("HARD"), () => SelectDifficulty("HARD")),
			("INSANE", false, "you will die farming", null, Radio("INSANE"), () => SelectDifficulty("INSANE")),
			("START GAME", false, $"difficulty · {_difficulty}", null, BarGlyph.Play,
				() => FakeLoad("GENERATING WORLD…", "DEMO ENDS HERE · INSERT DISC 2")),
		},
		Screen.Load => new (string, bool, string, string?, BarGlyph, Action)[]
		{
			("SLOT 01", false, "day 42 · corn fields · 12:04", null, BarGlyph.Chevron,
				() => FakeLoad("LOADING SLOT 01…", "SLOT 01 LOADED (DEMO)")),
			("SLOT 02", true, "— empty —", null, BarGlyph.Chevron,
				() => { _audio.PlayError(); Toast("SLOT 02 IS EMPTY"); }),
			("SLOT 03", false, "day 07 · barn saved · 03:37", null, BarGlyph.Chevron,
				() => FakeLoad("LOADING SLOT 03…", "SLOT 03 LOADED (DEMO)")),
		},
		Screen.Settings => new (string, bool, string, string?, BarGlyph, Action)[]
		{
			("MUSIC STYLE", false, "", StyleName(_audio.Style), BarGlyph.None,
				() => { _audio.CycleMusicStyle(); SyncPadMusic(); Toast($"MUSIC · {StyleName(_audio.Style)}"); _ = RebuildBars(); }),
			("MUSIC VOLUME", false, "", $"{_musicVol}%", BarGlyph.None,
				() => { _musicVol = (_musicVol + 20) % 120; _audio.SetMusicVolume(_musicVol); _ = RebuildBars(); }),
			("SFX VOLUME", false, "", $"{_sfxVol}%", BarGlyph.None,
				() => { _sfxVol = (_sfxVol + 15) % 105; _audio.SetSfxVolume(_sfxVol); _audio.PlayTick(); _ = RebuildBars(); }),
			("CRT FILTER", false, "", _crtOn ? "ON" : "OFF", BarGlyph.None,
				() => { _crtOn = !_crtOn; _crt.Visible = _crtOn; _ = RebuildBars(); }),
			("CAMERA SWAY", false, "", _swayOn ? "HIGH" : "OFF", BarGlyph.None,
				() => { _swayOn = !_swayOn; _world.SwayEnabled = _swayOn; _ = RebuildBars(); }),
		},
		// Credits / about: panel only, no bars (§6).
		Screen.Credits => Array.Empty<(string, bool, string, string?, BarGlyph, Action)>(),
		Screen.About => Array.Empty<(string, bool, string, string?, BarGlyph, Action)>(),
		_ => Array.Empty<(string, bool, string, string?, BarGlyph, Action)>(),
	};

	private BarGlyph Radio(string d) => _difficulty == d ? BarGlyph.RadioOn : BarGlyph.RadioOff;

	/// <summary>Reference display names for the music style value (DnB/GABBA/OFF).</summary>
	private static string StyleName(MusicStyle s) => s switch
	{
		MusicStyle.Dnb => "DnB",
		MusicStyle.Gabba => "GABBA",
		_ => "OFF",
	};

	private async Task EnterScreen(Screen next, bool push = true)
	{
		if (_busy) return;
		_busy = true;
		try
		{
			if (push && _screen != Screen.Boot) _stack.Push(_screen);
			_screen = next;
			UpdateStateLabel();
			_world.SetPalette(PaletteFor(next));
			_world.SetSignature(SignatureFor(next));
			Flash();
			_world.PunchOut();
			_tiles.Clear();
			UpdatePanel(next);
			UpdateTitleAndHead(next);
			// Back orb is hidden on the main screen (§6).
			if (_orbs.Count > 0) _orbs[0].Visible = next != Screen.Main && next != Screen.Boot;
			_loadTrack.Visible = false;
			_loadFill.Visible = false;

			await ToSignal(GetTree().CreateTimer(0.22f), SceneTreeTimer.SignalName.Timeout);

			if (next != Screen.Boot)
				await _tiles.BuildRowsAsync(_baker, BarsFor(next));

			_world.PunchIn();
		}
		catch (Exception e)
		{
			GD.PrintErr("[MenuDemo] screen transition failed: ", e);
		}
		finally
		{
			_busy = false;
		}
	}

	private async Task Goto(Screen next) => await EnterScreen(next);

	private void Back()
	{
		if (_screen == Screen.Boot) return;
		// From main: error + toast (§6). Otherwise: back sfx + go main.
		if (_screen == Screen.Main)
		{
			_audio.PlayError();
			Toast("ALREADY HOME");
			return;
		}
		_audio.PlayBack();
		_stack.Clear();
		_ = EnterScreen(Screen.Main, push: false);
	}

	private void SelectDifficulty(string d)
	{
		_difficulty = d;
		_audio.PlayForward();
		Toast($"DIFFICULTY · {d}");
		_ = RebuildBars();
	}

	/// <summary>Fake load overlay then a toast (§6 START GAME / slots).</summary>
	private void FakeLoad(string label, string done)
	{
		_audio.PlayForward();
		_loadTrack.Visible = true;
		_loadFill.Visible = true;
		_loadFill.Size = new Vector2(0, 18);
		var tw = CreateTween();
		tw.TweenProperty(_loadFill, "size", new Vector2(420, 18), 0.9f)
			.SetTrans(Tween.TransitionType.Quad)
			.SetEase(Tween.EaseType.InOut);
		tw.TweenCallback(Callable.From(() =>
		{
			_loadTrack.Visible = false;
			_loadFill.Visible = false;
			_audio.PlayBack();
			_ = EnterScreen(Screen.Main, push: false);
			Toast(done);
		}));
	}

	private void SyncPadMusic()
	{
		// The MUSIC corner orb is the music readout: its label shows the
		// current style (the footer crystals are navigation only).
		_musicOrb?.SetLabel($"MUSIC · {StyleName(_audio.Style)}");
	}

	private async Task RebuildBars()
	{
		if (_busy || _screen == Screen.Boot) return;
		_tiles.Clear();
		await _tiles.BuildRowsAsync(_baker, BarsFor(_screen));
	}

	private static string SignatureFor(Screen s) => s switch
	{
		Screen.NewGame => "newgame",
		Screen.Load => "load",
		Screen.Settings => "settings",
		Screen.Credits => "credits",
		Screen.About => "about",
		_ => "main",
	};

	private void UpdateStateLabel()
	{
		string name = _screen switch
		{
			Screen.Boot => "BOOT",
			Screen.Main => "MAIN MENU",
			_ => _screen.ToString().ToUpperInvariant().Replace("NEWGAME", "NEW GAME"),
		};
		_stateLabel.Text = name + " · 60HZ";
	}

	/// <summary>Title block (main only) and screen head (others) per §1.</summary>
	private async void UpdateTitleAndHead(Screen s)
	{
		bool main = s == Screen.Main || s == Screen.Boot;
		var fade = CreateTween();
		fade.TweenProperty(_titleBlock, "modulate", new Color(1f, 1f, 1f, main ? 1f : 0f), 0.35f);
		fade.TweenProperty(_titleSub, "modulate", new Color(1f, 1f, 1f, main ? 1f : 0f), 0.35f);
		_titleBlock.MouseFilter = Control.MouseFilterEnum.Ignore;
		_titleSub.MouseFilter = Control.MouseFilterEnum.Ignore;

		bool head = !main;
		var fadeHead = CreateTween();
		fadeHead.TweenProperty(_headBlock, "modulate", new Color(1f, 1f, 1f, head ? 1f : 0f), 0.35f);
		fadeHead.TweenProperty(_headTag, "modulate", new Color(1f, 1f, 1f, head ? 1f : 0f), 0.35f);
		if (!head) return;

		string name = s.ToString().ToUpperInvariant() == "NEWGAME" ? "NEW GAME" : s.ToString().ToUpperInvariant();
		var tex = await _baker.BakeAsync(name, FaceStyle.ChromeTitle);
		_headBlock.Texture = tex;
		_headTag.Text = TaglineFor(s).ToUpperInvariant();
		LayoutHud(); // head block sizes from the baked texture aspect
	}

	// ---------------------------------------------------------------- pieces

	private async Task BuildTitleBlock()
	{
		var titleTex = await _baker.BakeAsync("VIBEGAME", FaceStyle.ChromeTitle);
		_titleBlock = new TextureRect
		{
			Name = "TitleBlock",
			Texture = titleTex,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspect,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_hudLayer.AddChild(_titleBlock);
		_titleSub = new Label
		{
			Name = "TitleSub",
			Text = "Y2K MENU SYSTEM · DEMO DISC",
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_titleSub.AddThemeFontSizeOverride("font_size", 19);
		_titleSub.AddThemeColorOverride("font_color", new Color(0.682f, 0.914f, 1f)); // #aee9ff
		_hudLayer.AddChild(_titleSub);
		LayoutHud(); // place title/sub now that they exist
	}

	private void BuildOrbs()
	{
		// Orbs join the crystal footer row (z=2.2, in front of the menu bars),
		// scaled down to sit level with the crystals. The row is centered right
		// of screen middle (FooterCenterX) to clear the left-aligned menu bars.
		// BACK magenta left flank, MUSIC cyan right (§2). BACK hidden on
		// main/boot (EnterScreen).
		float ox = 2.7f;
		_orbs.Add(Orb.Create(new Vector3(FooterCenterX - ox, -1.75f, 2.2f),
			new Color(1f, 0.18f, 0.53f), "BACK", Back, 0.6f));
		_musicOrb = Orb.Create(new Vector3(FooterCenterX + ox, -1.75f, 2.2f),
			new Color(0f, 0.784f, 1f), $"MUSIC · {StyleName(_audio.Style)}",
			() => { _audio.CycleMusicStyle(); SyncPadMusic(); Toast($"MUSIC · {StyleName(_audio.Style)}"); }, 0.6f);
		_orbs.Add(_musicOrb);
		foreach (var orb in _orbs) AddChild(orb);
	}

	/// <summary>3D crystal buttons for the footer: up-cone (green liquid),
	/// quartz SELECT, down-cone (blue liquid), flanked by the BACK and MUSIC
	/// orbs - five slots along the bottom. The row sits at z=2.2, IN FRONT of
	/// the menu bars (z~0.5), so it is never covered by the floating menu and
	/// the raycast always hits it first. Music lives on the orb + M key.</summary>
	private void BuildCrystalFooter()
	{
		float spacing = 1.6f;
		float startX = FooterCenterX - spacing; // 3 crystals around FooterCenterX
		float y = -1.75f;
		float z = 2.2f;

		var buttons = new[]
		{
			// Up cone + green liquid = move selection up.
			CrystalButton.Create(new Vector3(startX, y, z), "PREV",
				new Color(0.18f, 0.85f, 0.35f), CrystalButton.Shape.ConeUp,
				() => _tiles.MoveVertical(-1)),
			CrystalButton.Create(new Vector3(startX + spacing, y, z), "SELECT",
				new Color(0.769f, 0f, 0.42f), CrystalButton.Shape.Quartz,
				() => ActivateSelected()),
			// Down cone + blue liquid = move selection down.
			CrystalButton.Create(new Vector3(startX + spacing * 2, y, z), "NEXT",
				new Color(0.1f, 0.45f, 1f), CrystalButton.Shape.ConeDown,
				() => _tiles.MoveVertical(1)),
		};

		foreach (var btn in buttons)
		{
			_crystalBtns.Add(btn);
			AddChild(btn);
		}
	}

	/// <summary>World-space width of the camera frustum at z=0 (§1 layout math).</summary>
	private float FrustumWidth()
	{
		var cam = GetViewport().GetCamera3D();
		float fov = cam != null ? cam.Fov : 55f;
		float dist = cam != null ? Mathf.Abs(cam.Position.Z) : 9.4f;
		float visH = 2f * dist * Mathf.Tan(Mathf.DegToRad(fov) / 2f);
		var rect = GetViewport().GetVisibleRect();
		return visH * rect.Size.X / rect.Size.Y;
	}

	private void BuildHud()
	{
		var hud = new CanvasLayer { Name = "Hud", Layer = 10 };
		AddChild(hud);
		_hudLayer = hud;
		var cyan = new Color(0.55f, 0.85f, 0.95f);

		var dot = new Label
		{
			Text = "●",
			Position = new Vector2(16, 14),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		dot.AddThemeColorOverride("font_color", new Color(0.239f, 1f, 0.561f)); // #3dff8f
		hud.AddChild(dot);
		_hudDot = dot;

		var topLeft = new Label
		{
			Text = "MEMORY CARD · 8 MB",
			Position = new Vector2(16, 14),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		topLeft.AddThemeFontSizeOverride("font_size", 17);
		topLeft.AddThemeColorOverride("font_color", new Color(0.812f, 0.937f, 1f)); // #cfefff
		hud.AddChild(topLeft);
		_hudTopLeft = topLeft;

		_stateLabel = new Label
		{
			Size = new Vector2(324, 30),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			HorizontalAlignment = HorizontalAlignment.Right,
		};
		_stateLabel.AddThemeFontSizeOverride("font_size", 17);
		_stateLabel.AddThemeColorOverride("font_color", new Color(0.812f, 0.937f, 1f));
		hud.AddChild(_stateLabel);

		// EXIT pill, top-right corner (not in the reference; owner request).
		var exitBtn = new Control { Name = "ExitBtn" };
		var exitBg = new ColorRect
		{
			Color = new Color(0.87f, 0.93f, 0.97f, 0.95f),
			// Decorative fill must not eat the click; the parent Control is
			// the interactive element.
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		exitBg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		exitBtn.AddChild(exitBg);
		var exitLabel = new Label
		{
			Text = "✕ EXIT",
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		exitLabel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		exitLabel.HorizontalAlignment = HorizontalAlignment.Center;
		exitLabel.VerticalAlignment = VerticalAlignment.Center;
		exitLabel.AddThemeColorOverride("font_color", new Color(0.024f, 0.149f, 0.247f)); // #06263f
		exitBtn.AddChild(exitLabel);
		exitBtn.GuiInput += evt =>
		{
			if (evt is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
			{
				_audio.PlayBack();
				GetTree().Quit();
			}
		};
		exitBtn.MouseFilter = Control.MouseFilterEnum.Stop;
		_exitLabel = exitLabel;
		_hudLayer.AddChild(exitBtn);
		_exitBtn = exitBtn;

		// No persistent bottom hint lines: the reference only shows the two
		// note lines on the boot screen (handled by _bootNote).

		// Screen head (non-main screens): chrome name + tagline, top-left (§1).
		_headBlock = new TextureRect
		{
			Name = "HeadBlock",
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.KeepAspect,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Modulate = new Color(1f, 1f, 1f, 0f),
		};
		hud.AddChild(_headBlock);
		_headTag = new Label
		{
			Name = "HeadTag",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Modulate = new Color(1f, 1f, 1f, 0f),
		};
		_headTag.AddThemeFontSizeOverride("font_size", 17);
		_headTag.AddThemeColorOverride("font_color", new Color(0.875f, 0.957f, 1f)); // #dff4ff
		hud.AddChild(_headTag);

		// Toast: chrome pill, bottom center (§5).

		_toastBg = new ColorRect
		{
			Color = new Color(0.78f, 0.88f, 0.94f, 0.96f),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Modulate = new Color(1f, 1f, 1f, 0f),
		};
		hud.AddChild(_toastBg);
		_toast = new Label
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Modulate = new Color(1f, 1f, 1f, 0f),
		};
		_toast.AddThemeFontSizeOverride("font_size", 21);
		_toast.AddThemeColorOverride("font_color", new Color(0.024f, 0.149f, 0.247f)); // #06263f
		hud.AddChild(_toast);

		// Boot loading bar.
		_loadTrack = new ColorRect
		{
			Size = new Vector2(420, 18),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = new Color(0f, 0.078f, 0.196f, 0.8f),
			Visible = false,
		};
		hud.AddChild(_loadTrack);
		_loadFill = new ColorRect
		{
			Size = new Vector2(0, 18),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = new Color(0.098f, 0.89f, 1f), // #19e3ff
			Visible = false,
		};
		hud.AddChild(_loadFill);

		// Boot overlay: gradient wash + pulsing PRESS START + notes (§5).
		_bootOverlay = new Control { Name = "Boot" };
		_bootOverlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_bootOverlay.MouseFilter = Control.MouseFilterEnum.Ignore;
		var bootWash = new ColorRect { Color = new Color(0f, 0.008f, 0.07f, 0.4f), MouseFilter = Control.MouseFilterEnum.Ignore };
		bootWash.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_bootOverlay.AddChild(bootWash);
		// PRESS START is visual only; the whole boot screen is the click
		// target (handled in _UnhandledInput). Ignore so the button's rect
		// doesn't swallow clicks meant for that handler.
		_pressStart = new Control { Name = "PressStart", MouseFilter = Control.MouseFilterEnum.Ignore };
		var psBg = new ColorRect { Color = new Color(0.88f, 0.94f, 0.98f, 0.97f), MouseFilter = Control.MouseFilterEnum.Ignore };
		psBg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_pressStart.AddChild(psBg);
		var psTxt = new Label
		{
			Text = "PRESS START",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
		};
		psTxt.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		psTxt.AddThemeFontSizeOverride("font_size", 34);
		psTxt.AddThemeColorOverride("font_color", new Color(0.016f, 0.149f, 0.247f)); // #04263f
		_pressStart.AddChild(psTxt);
		_bootOverlay.AddChild(_pressStart);
		var bootNote = new Label
		{
			Text = "SOUND ON · HEADPHONES RECOMMENDED\nCLICK THE CHROME BARS · ARROW KEYS + ENTER WORK TOO",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			HorizontalAlignment = HorizontalAlignment.Center,
		};
		bootNote.AddThemeFontSizeOverride("font_size", 17);
		bootNote.AddThemeColorOverride("font_color", new Color(0.812f, 0.937f, 1f));
		_bootOverlay.AddChild(bootNote);
		_bootNote = bootNote;
		hud.AddChild(_bootOverlay);

		// Info panel (credits scroll / about), right side (§1).
		_panelLayer = new CanvasLayer { Name = "Panel", Layer = 12 };
		AddChild(_panelLayer);
		var panelBg = new ColorRect
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = new Color(0.02f, 0.05f, 0.12f, 0.88f),
		};
		_panelLayer.AddChild(panelBg);
		_panelBg = panelBg;
		var panelBorder = new ColorRect
		{
			Size = new Vector2(0, 4),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = new Color(0.55f, 0.85f, 0.95f),
		};
		_panelLayer.AddChild(panelBorder);
		_panelBorder = panelBorder;
		// Clip window: credits/about text scrolls INSIDE the dark panel box
		// (the reference scrolls an inner element, not the whole panel).
		_panelClip = new Control
		{
			Name = "PanelClip",
			MouseFilter = Control.MouseFilterEnum.Ignore,
			ClipContents = true,
		};
		_panelLayer.AddChild(_panelClip);
		_panelText = new Label
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			ClipText = true,
		};
		_panelText.AddThemeFontSizeOverride("font_size", 21);
		_panelText.AddThemeColorOverride("font_color", new Color(0.847f, 0.937f, 1f)); // #d8efff
		_panelText.AutowrapMode = TextServer.AutowrapMode.Off;
		_panelClip.AddChild(_panelText);

		// Vignette overlay (§5), under the CRT layer.
		var vigLayer = new CanvasLayer { Name = "Vignette", Layer = 29 };
		AddChild(vigLayer);
		var vig = new ColorRect
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = Colors.White,
		};
		vig.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		vig.Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_vignette.gdshader") };
		vigLayer.AddChild(vig);

		// CRT scanline overlay.
		var crtLayer = new CanvasLayer { Name = "Crt", Layer = 30 };
		AddChild(crtLayer);
		_crt = new ColorRect
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = Colors.White,
			Visible = _crtOn,
		};
		_crt.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_crt.Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_scanlines.gdshader") };
		crtLayer.AddChild(_crt);

		// Screen-change flash.
		var flashLayer = new CanvasLayer { Name = "Flash", Layer = 31 };
		AddChild(flashLayer);
		_flash = new ColorRect
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = new Color(0.85f, 0.95f, 1f),
			Modulate = new Color(1f, 1f, 1f, 0f),
		};
		_flash.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		flashLayer.AddChild(_flash);

		GetViewport().SizeChanged += LayoutHud;
		LayoutHud();
	}

	private Label _bootNote = null!;

	/// <summary>Positions HUD elements from the live viewport size so the
	/// menu fills any window. Reference CSS-px values (measured at 720p) are
	/// rescaled by fs = canvasHeight/720 so type stays proportionally
	/// identical to the reference at any resolution.</summary>
	private void LayoutHud()
	{
		var s = GetViewport().GetVisibleRect().Size;
		if (s.X < 1 || s.Y < 1) return;
		float fs = s.Y / 720f;
		float vw = s.X / 100f, vh = s.Y / 100f;

		int hudFont = Mathf.Max(8, (int)(11 * fs));
		int toastFont = Mathf.Max(9, (int)(14 * fs));
		int subFont = Mathf.Max(8, (int)(15 * fs));
		foreach (var l in new[] { _hudTopLeft, _stateLabel, _headTag, _bootNote })
			if (l != null) l.AddThemeFontSizeOverride("font_size", hudFont);
		_toast.AddThemeFontSizeOverride("font_size", toastFont);
		if (_titleSub != null) _titleSub.AddThemeFontSizeOverride("font_size", subFont);
		_panelText.AddThemeFontSizeOverride("font_size", toastFont);

		_hudDot.Position = new Vector2(16 * fs, 14 * fs);
		_hudDot.AddThemeFontSizeOverride("font_size", hudFont);
		_hudTopLeft.Position = new Vector2(16 * fs + 22 * fs, 14 * fs);
		_stateLabel.Size = new Vector2(324 * fs, 30 * fs);
		_stateLabel.Position = new Vector2(s.X - 324 * fs - 16 * fs - 110 * fs, 14 * fs);
		_exitLabel.AddThemeFontSizeOverride("font_size", hudFont);
		_exitBtn.Size = new Vector2(92 * fs, 34 * fs);
		_exitBtn.Position = new Vector2(s.X - 92 * fs - 16 * fs, 12 * fs);

		// Title block: RIGHT 4.5vw, top 6vh (joins the right-hand label
		// column); glyph height = 0.128 of canvas height (clamp(44,7.2vw,96)px
		// @720). Baked texture is cropped to glyph bounds, so block size
		// follows the texture aspect.
		if (_titleBlock != null && _titleBlock.Texture != null)
		{
			var ts = _titleBlock.Texture.GetSize();
			float aspect = ts.X / (float)Mathf.Max(1, ts.Y);
			float blockH = 0.128f * s.Y / 0.8f; // glyphs fill ~80% of crop
			float blockW = blockH * aspect;
			_titleBlock.Position = new Vector2(s.X - blockW - 4.5f * vw, 6f * vh);
			_titleBlock.Size = new Vector2(blockW, blockH);
			if (_titleSub != null)
				_titleSub.Position = new Vector2(
					s.X - 4.5f * vw - _titleSub.Size.X,
					_titleBlock.Position.Y + blockH * 0.82f);
		}

		// Screen head: RIGHT 4.5vw, below the title block (top 25vh); glyph =
		// 0.0944 of canvas height. Tagline right-aligned under the glyph.
		if (_headBlock != null && _headBlock.Texture != null)
		{
			var hs = _headBlock.Texture.GetSize();
			float aspect = hs.X / (float)Mathf.Max(1, hs.Y);
			float blockH = 0.0944f * s.Y / 0.8f;
			float blockW = blockH * aspect;
			_headBlock.Position = new Vector2(s.X - blockW - 4.5f * vw, 25f * vh);
			_headBlock.Size = new Vector2(blockW, blockH);
			if (_headTag != null)
				_headTag.Position = new Vector2(
					_headBlock.Position.X + blockW - _headTag.Size.X - 4f,
					_headBlock.Position.Y + blockH * 0.82f + 4f * fs);
		}

		// Toast pill: top center, clear of the title, head, and footer row.
		_toast.Size = new Vector2(Mathf.Min(560f * fs, s.X * 0.5f), 44 * fs);
		_toastBg.Size = _toast.Size;
		_toast.Position = new Vector2((s.X - _toast.Size.X) / 2f, 1.5f * vh);
		_toastBg.Position = _toast.Position;

		// Boot overlay bits: PRESS START above the notes, 15vh from bottom (§5).
		_pressStart.Position = new Vector2((s.X - 320f * fs) / 2f, s.Y * 0.72f);
		_pressStart.Size = new Vector2(320f * fs, 62f * fs);
		_bootNote.Position = new Vector2((s.X - 700f * fs) / 2f, s.Y * 0.72f + 78f * fs);
		_bootNote.Size = new Vector2(700f * fs, 60f * fs);

		// Loading bar: centered, above footer (§5).
		float lw = 420f * fs, lh = 18f * fs;
		_loadTrack.Position = new Vector2((s.X - lw) / 2f, s.Y - 160f * fs);
		_loadTrack.Size = new Vector2(lw, lh);
		_loadFill.Position = _loadTrack.Position;

		// Panel: right 4vw, top 40vh (below the right label column), width
		// min(430px, 42vw) (§1). Height trimmed so the bottom clears the
		// centered footer row.
		float pw = Mathf.Min(430f * fs, s.X * 0.42f);
		float ph = s.Y * 0.28f;
		_panelBg.Position = new Vector2(s.X - pw - 4f * vw, 40f * vh);
		_panelBg.Size = new Vector2(pw, ph);
		_panelBorder.Position = _panelBg.Position + new Vector2(0, -4 * fs);
		_panelBorder.Size = new Vector2(pw, 4 * fs);
		_panelClip.Position = _panelBg.Position + new Vector2(20 * fs, 14 * fs);
		_panelClip.Size = new Vector2(pw - 40 * fs, ph - 28 * fs);
		_fs = fs;
		_panelText.Size = _panelClip.Size;
	}

	private void UpdatePanel(Screen s)
	{
		bool show = s == Screen.Credits || s == Screen.About;
		_panelLayer.Visible = show;
		_creditsScroll = 0;
		if (s == Screen.Credits)
		{
			// Reference rows: role (small, tracked, #8fd8ff) over bold white
			// name, with an "CREDITS" header. Approximated with a plain label
			// (one font size) using caps roles + bold names.
			var sb = new System.Text.StringBuilder();
			sb.AppendLine("CREDITS").AppendLine();
			foreach (var (role, name) in CreditRows)
			{
				sb.AppendLine(role);
				sb.AppendLine(name);
				sb.AppendLine();
			}
			_panelText.Text = sb.ToString().TrimEnd();
			// Reference keyframes start at translateY(12%) of the panel, so
			// text is visible immediately instead of after a blank wait.
			_panelText.Position = new Vector2(0, _panelClip.Size.Y * 0.12f);
		}
		else if (s == Screen.About)
		{
			_panelText.Text = AboutText;
			_panelText.Position = new Vector2(0, 20 * _fs);
		}
	}

	private void Toast(string text)
	{
		_toast.Text = text;
		var tw = CreateTween();
		tw.TweenProperty(_toast, "modulate", new Color(1f, 1f, 1f, 1f), 0.25f);
		tw.TweenProperty(_toastBg, "modulate", new Color(1f, 1f, 1f, 1f), 0.25f);
		tw.TweenInterval(2.15f); // total 2400ms visible (§5)
		tw.TweenProperty(_toast, "modulate", new Color(1f, 1f, 1f, 0f), 0.25f);
		tw.TweenProperty(_toastBg, "modulate", new Color(1f, 1f, 1f, 0f), 0.25f);
	}

	private void Flash()
	{
		_flash.Modulate = new Color(1f, 1f, 1f, 0.55f);
		var tw = CreateTween();
		tw.TweenProperty(_flash, "modulate", new Color(1f, 1f, 1f, 0f), 0.45f);
	}

	private void PressStart()
	{
		if (_bootPressed || _busy) return;
		_bootPressed = true;
		_loadTrack.Visible = true;
		_loadFill.Visible = true;
		var tw = CreateTween();
		tw.TweenProperty(_bootOverlay, "modulate", new Color(1f, 1f, 1f, 0f), 0.55f); // boot fade (§5)
		tw.TweenProperty(_loadFill, "size", new Vector2(420, 18), 0.9f)
			.SetTrans(Tween.TransitionType.Quad)
			.SetEase(Tween.EaseType.InOut);
		tw.TweenCallback(Callable.From(() =>
		{
			_audio.PlayStart();
			_ = EnterScreen(Screen.Main, push: false);
			Toast("WELCOME TO VIBEGAME");
		}));
	}

	public override void _Process(double delta)
	{
		float t = (float)Time.GetTicksMsec() / 1000f;
		float dt = (float)delta;

		// PRESS START pulse: brightness 1 -> 1.18 over 1.15s (§5).
		if (_bootOverlay != null && _bootOverlay.Visible && _pressStart != null)
		{
			float pulse = 1f + Mathf.Sin(t * (Mathf.Tau / 1.15f)) * 0.09f;
			_pressStart.Scale = Vector2.One * pulse;
		}

		_tiles.SetAccent(_world.AccentCurrent);

		// Credits auto-scroll: 16s linear loop (§5).
		if (_screen == Screen.Credits && _panelLayer.Visible)
		{
			_creditsScroll -= dt * 60f * _fs;
			float loopEnd = -(_panelClip.Size.Y + _panelText.Size.Y);
			if (_creditsScroll < loopEnd) _creditsScroll = 0f;
			_panelText.Position = new Vector2(0, _panelClip.Size.Y * 0.12f + _creditsScroll);
		}
	}

	// ---------------------------------------------------------------- input

	public override void _UnhandledInput(InputEvent @event)
	{
		if (_screen == Screen.Boot)
		{
			bool pressed = @event is InputEventKey { Pressed: true } bk && !bk.Echo
				|| @event is InputEventMouseButton { Pressed: true };
			if (pressed) PressStart();
			return;
		}

		if (@event is InputEventKey k && k.Pressed && !k.Echo)
		{
			switch (k.Keycode)
			{
				case Key.Escape: Back(); return;
				case Key.M: _audio.CycleMusicStyle(); SyncPadMusic(); Toast($"MUSIC · {StyleName(_audio.Style)}"); return;
				case Key.Up or Key.W: _audio.PlayTick(); _tiles.MoveVertical(-1); return;
				case Key.Down or Key.S: _audio.PlayTick(); _tiles.MoveVertical(1); return;
				case Key.Left or Key.A: _audio.PlayTick(); _tiles.MoveHorizontal(-1); return;
				case Key.Right or Key.D: _audio.PlayTick(); _tiles.MoveHorizontal(1); return;
				case Key.Enter or Key.KpEnter or Key.E: ActivateSelected(); return;
			}
		}

		if (@event is InputEventMouseMotion motion)
		{
			var hit = Raycast(motion.Position);
			if (hit is Orb orb && orb.Visible)
			{
				orb.SetHover(true);
				Input.SetDefaultCursorShape(Input.CursorShape.PointingHand);
			}
			else if (hit is CrystalButton crystal && crystal.Visible)
			{
				crystal.SetHover(true);
				Input.SetDefaultCursorShape(Input.CursorShape.PointingHand);
			}
			else if (hit is Tile3D gridTile && !gridTile.Disabled)
			{
				// Hover selects grid bars (§4); footer is HUD now.
				int idx = _tiles.IndexOf(gridTile);
				var cur = _tiles.Focused;
				int curIdx = cur != null ? _tiles.IndexOf(cur) : -1;
				if (idx >= 0 && idx != curIdx)
				{
					_audio.PlayTick();
					_tiles.SetSelected(idx);
				}
				Input.SetDefaultCursorShape(Input.CursorShape.PointingHand);
			}
			else
			{
				foreach (var o in _orbs) o.SetHover(false);
				foreach (var c in _crystalBtns) c.SetHover(false);
				Input.SetDefaultCursorShape(Input.CursorShape.Arrow);
			}
		}
		else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
		{
			var hit = Raycast(click.Position);
			if (hit == null) return;

			if (hit is Orb orb)
			{
				orb.Pulse();
				orb.ClickAction?.Invoke();
				return;
			}
			if (hit is CrystalButton crystal)
			{
				crystal.Pulse();
				crystal.ClickAction?.Invoke();
				return;
			}
			if (hit is Tile3D tile)
			{
				if (tile.Disabled)
				{
					tile.FlashDisabled();
					return;
				}
				int clickIdx = _tiles.IndexOf(tile);
				if (clickIdx >= 0) _tiles.SetSelected(clickIdx);
				ActivateSelected();
			}
		}
	}

	private void ActivateSelected()
	{
		var tile = _tiles.Focused;
		if (tile == null)
		{
			// No bars (credits/about): Enter acts as back (§6).
			if (_tiles.Tiles.Count == 0) Back();
			return;
		}
		if (tile.Disabled) return;
		_audio.PlayForward();
		tile.Bounce();
		tile.ClickAction?.Invoke();
	}

	private Node3D? Raycast(Vector2 mousePos)
	{
		var vp = GetViewport();
		var cam = vp.GetCamera3D();
		if (cam == null) return null;

		var from = cam.ProjectRayOrigin(mousePos);
		var to = from + cam.ProjectRayNormal(mousePos) * 100f;
		var query = PhysicsRayQueryParameters3D.Create(from, to);
		query.CollideWithBodies = true;

		var hit = vp.GetWorld3D().DirectSpaceState.IntersectRay(query);
		if (hit.Count == 0) return null;
		return hit["collider"].AsGodotObject() as Node3D;
	}

	/// <summary>Clickable corner orb per §5: tinted gel sphere + chrome core +
	/// chrome ring + glow halo + inward label sprite.</summary>
	private sealed partial class Orb : StaticBody3D
	{
		private MeshInstance3D _sphere = null!;
		private MeshInstance3D _core = null!;
		private MeshInstance3D _ring = null!;
		private MeshInstance3D _halo = null!;
		private StandardMaterial3D _gelMat = null!;
		private StandardMaterial3D _haloMat = null!;
		private float _phase;
		private Color _tint;
		private bool _hover;
		private Vector3 _base;
		private string _labelText = "";
		private Label3D? _label;
		private float _scale = 1f;

		public Action? ClickAction { get; set; }

		public static Orb Create(Vector3 pos, Color tint, string label, Action? action, float scale = 1f)
		{
			return new Orb
			{
				_base = pos,
				Position = pos,
				ClickAction = action,
				_phase = GD.Randf() * 6.28f,
				_tint = tint,
				_labelText = label,
				_scale = scale,
				Scale = Vector3.One * scale,
			};
		}

		public override void _Ready()
		{
			// Gel sphere r0.42, opacity .92, emissive .45 (§5).
			_gelMat = new StandardMaterial3D
			{
				// Gel sphere per §5 (opacity .92). NOTE: unshaded + alpha +
				// emission together render nothing in 4.7 (verified by probe);
				// the emissive read comes from the halo plane instead.
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				AlbedoColor = new Color(_tint.R, _tint.G, _tint.B, 0.92f),
			};
			_sphere = new MeshInstance3D
			{
				Mesh = new SphereMesh { Radius = 0.42f, Height = 0.84f, RadialSegments = 32 },
				MaterialOverride = _gelMat,
			};
			AddChild(_sphere);

			// Chrome core icosahedron-ish r0.2, spins 2.2/1.3 (§5).
			_core = new MeshInstance3D
			{
				Mesh = new PrismMesh { Size = new Vector3(0.4f, 0.4f, 0.4f) },
				MaterialOverride = new StandardMaterial3D
				{
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
					AlbedoColor = new Color(0.949f, 0.973f, 1f),
				},
			};
			AddChild(_core);

			// Chrome ring (0.62, 0.045) rotX 1.25, z-spin 1.6 (§5).
			_ring = new MeshInstance3D
			{
				Mesh = new TorusMesh { InnerRadius = 0.62f, OuterRadius = 0.665f, Rings = 24, RingSegments = 8 },
				RotationDegrees = new Vector3(71.6f, 0, 0),
				MaterialOverride = new StandardMaterial3D
				{
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
					AlbedoColor = new Color(0.949f, 0.973f, 1f),
				},
			};
			AddChild(_ring);

			// Glow halo 1.9x1.9, base opacity .55 (§5).
			_haloMat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoTexture = MenuWorld.MakeGlowTexture(),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				AlbedoColor = new Color(_tint.R, _tint.G, _tint.B, 0.55f),
			};
			_halo = new MeshInstance3D
			{
				Mesh = new PlaneMesh { Size = new Vector2(1.9f, 1.9f) },
				Position = new Vector3(0, 0, -0.1f),
				MaterialOverride = _haloMat,
			};
			AddChild(_halo);

			// Label centered below the orb (footer row layout).
			_label = new Label3D
			{
				Text = _labelText,
				Position = new Vector3(0f, -1.05f, 0f),
				PixelSize = 0.005f,
				Modulate = Colors.White,
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				NoDepthTest = true,
			};
			_label.FontSize = 62;
			AddChild(_label);

			AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 0.5f } });
		}

		public void Pulse() => Scale = Vector3.One * 1.25f;

		public void SetHover(bool on) => _hover = on;

		/// <summary>Update the floating label (e.g. music orb shows style).</summary>
		public void SetLabel(string text)
		{
			_labelText = text;
			if (_label != null) _label.Text = text;
		}

		public override void _Process(double delta)
		{
			float t = (float)Time.GetTicksMsec() / 1000f;
			float dt = (float)delta;
			float hoverZ = _hover ? 0.4f : 0f;
			float hoverScale = _hover ? 0.22f : 0f;
			Vector3 target = _base + new Vector3(0, Mathf.Sin(t * 2.1f + _phase) * 0.09f, hoverZ);
			GlobalPosition = GlobalPosition.Lerp(target, 1f - Mathf.Exp(-8f * dt));
			Scale = Scale.Lerp(Vector3.One * _scale + Vector3.One * hoverScale * _scale, 1f - Mathf.Exp(-8f * dt));
			_core.Rotate(Vector3.Up, 2.2f * dt);
			_ring.RotateObjectLocal(Vector3.Forward, 1.6f * dt);
			float a = 0.55f + (_hover ? 0.45f : 0f) + Mathf.Sin(t * 2.2f + _phase) * 0.08f;
			_haloMat.AlbedoColor = new Color(_tint.R, _tint.G, _tint.B, a);
			_gelMat.AlbedoColor = new Color(_tint.R, _tint.G, _tint.B, _hover ? 1f : 0.92f);
		}
	}

	/// <summary>Footer crystal button: ONE faceted mesh (quartz or cone) whose
	/// shader paints glass outside and flowing liquid inside - a single
	/// transparent surface, so no nested-transparency sort flicker. The label
	/// is etched on the front face; hover/click add energy to the liquid.</summary>
	private sealed partial class CrystalButton : StaticBody3D
	{
		private MeshInstance3D _crystalMesh = null!;
		private MeshInstance3D _fluidMesh = null!;
		private Label3D _label = null!;
		private StandardMaterial3D _shellMat = null!;
		private ShaderMaterial _fluidMat = null!;
		private bool _hover;
		private float _clickPulse;
		private float _prevY;
		private float _prevVel;
		private float _tilt;
		private float _tiltVel;
		private Color _accentColor;
		private string _labelText = "";
		private float _phase;
		private Vector3 _base;
		private Shape _shape = Shape.Quartz;

		public Action? ClickAction { get; set; }
		public string LabelText => _labelText;

		/// <summary>Button silhouette: quartz crystal, up-pointing cone, or
		/// down-pointing cone (lava-lamp style, liquid fills toward the tip).</summary>
		public enum Shape { Quartz, ConeUp, ConeDown }

		// Liquid core: flowing bands with an undulating surface line. The glass
		// shell is a SEPARATE mesh drawn over it; the fluid mesh sits 3cm behind
		// the shell center so Godot's transparent sort (far-to-near) is stable
		// and never flips the two layers frame-to-frame (that flip was the
		// jitter). fillUp=0 for down cones so liquid pools toward the tip.
		private const string FluidShader = @"
shader_type spatial;
render_mode unshaded, cull_disabled;
uniform vec3 accent : source_color = vec3(0.77, 0.0, 0.42);
uniform float time = 0.0;
uniform float boost = 0.0;   // hover + click energy
uniform vec2 wobble = vec2(0.0); // slosh tilt from movement
uniform float tilt = 0.0;  // surface lean from container acceleration
uniform float fillUp = 1.0; // 1 = pool at UV.y=0 end, 0 = at UV.y=1 end

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p)
{
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x),
	           mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

void fragment()
{
	// v runs from the pooling end toward the tip.
	float v = mix(1.0 - UV.y, UV.y, fillUp);

	// Undulating surface line that LEANS against container acceleration
	// (tilt), like liquid in a moving cup.
	float surface = 0.74 + sin(UV.x * 9.0 + time * 2.2) * 0.035 + boost * 0.04
		+ tilt * (UV.x - 0.5) * 2.0;
	float above = smoothstep(surface + 0.05, surface - 0.03, v); // 1 below the line

	// Flowing bands shear slightly with the lean.
	vec2 p = vec2(UV.x * 3.0 + wobble.x + tilt * 0.5, v * 3.0 - time * 0.9 + wobble.y);
	float n = noise(p) * 0.65 + noise(p * 2.3 + vec2(time * 0.35, 0.0)) * 0.35;

	vec3 deep = accent * (0.15 + 0.3 * n);
	vec3 bright = accent * (0.7 + boost * 0.5);
	vec3 col = mix(deep, bright, above * (0.5 + 0.5 * n));
	// Sparkle streaks riding the flow (soft pow: hard pow shimmered).
	col += accent * pow(noise(p * 4.0 + vec2(0.0, -time * 1.6)), 4.0) * 0.4 * above;

	ALBEDO = col;
	// Filled region reads as opaque liquid; above the meniscus the fluid mesh
	// stays glassy so the cap shows through to the background.
	ALPHA = mix(0.25, 0.98, above);
	EMISSION = col * (0.03 + above * (0.2 + boost * 0.35));
}
";

		public static CrystalButton Create(Vector3 pos, string label, Color accent, Action? action) =>
			Create(pos, label, accent, Shape.Quartz, action);

		public static CrystalButton Create(Vector3 pos, string label, Color accent, Shape shape, Action? action)
		{
			return new CrystalButton
			{
				_base = pos,
				Position = pos,
				_labelText = label,
				_accentColor = accent,
				_shape = shape,
				_phase = GD.Randf() * 6.28f,
				ClickAction = action,
			};
		}

		public override void _Ready()
		{
			bool cone = _shape != Shape.Quartz;
			// Glass shell: faceted quartz crystal or cone (flat-shaded, per-face
			// vertices) - cut-gem / lava-lamp read. Sized ~20% down from the
			// first pass so the row clears the menu bars.
			_crystalMesh = new MeshInstance3D
			{
				Mesh = cone ? BuildConeMesh(0.37f, 0.88f) : BuildQuartzMesh(0.34f, 0.92f),
			};
			if (_shape == Shape.ConeDown) _crystalMesh.RotationDegrees = new Vector3(180f, 0f, 0f);
			_shellMat = new StandardMaterial3D
			{
				// UNshaded: the shell is a milky glass tint over the liquid.
				// Lit + low roughness made its specular blow the liquid to
				// white now that the sort order reliably draws it on top.
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				AlbedoColor = new Color(0.92f, 0.96f, 1.0f, 0.1f),
				// No depth write so the fluid inside always shows through.
				DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
			};
			_crystalMesh.MaterialOverride = _shellMat;
			AddChild(_crystalMesh);

			// Fluid core: narrower silhouette, shader-animated. Sits 3cm BEHIND
			// the shell center: Godot sorts transparents far-to-near, so this
			// locks fluid-first / shell-second and kills the sort flicker.
			_fluidMesh = new MeshInstance3D
			{
				Mesh = cone ? BuildConeMesh(0.26f, 0.68f) : BuildQuartzMesh(0.24f, 0.68f),
				Position = new Vector3(0f, 0f, -0.03f),
			};
			if (_shape == Shape.ConeDown) _fluidMesh.RotationDegrees = new Vector3(180f, 0f, 0f);
			_fluidMat = new ShaderMaterial { Shader = new Shader { Code = FluidShader } };
			_fluidMat.SetShaderParameter("accent", new Vector3(_accentColor.R, _accentColor.G, _accentColor.B));
			_fluidMat.SetShaderParameter("fillUp", _shape == Shape.ConeDown ? 0f : 1f);
			_fluidMesh.MaterialOverride = _fluidMat;
			AddChild(_fluidMesh);

			// Label etched on the front face. Cones taper, so the label sits
			// near the wide end: below for an up cone, above for a down cone.
			float labelY = _shape == Shape.ConeDown ? 0.28f : _shape == Shape.ConeUp ? -0.28f : -0.22f;
			_label = new Label3D
			{
				Text = _labelText,
				Position = new Vector3(0f, labelY, 0.42f),
				PixelSize = 0.004f,
				Modulate = MenuPalette.Hex(0x06263f),
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				NoDepthTest = true,
			};
			_label.FontSize = 44;
			AddChild(_label);

			// Collision for raycast detection.
			AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 0.6f } });
			_prevY = Position.Y; // seed the slosh integrator (avoids a first-frame spike)
		}

		/// <summary>Flat-shaded hex cone: hexagonal base fan + side fan to the
		/// apex, tip UP, centered on the origin. radius = base circumradius.</summary>
		private static ArrayMesh BuildConeMesh(float radius, float height)
		{
			float yBase = -height * 0.5f;
			var apex = new Vector3(0f, height * 0.5f, 0f);
			var tris = new List<Vector3>();
			for (int i = 0; i < 6; i++)
			{
				float a0 = i * Mathf.Pi / 3f, a1 = (i + 1) * Mathf.Pi / 3f;
				var b0 = new Vector3(Mathf.Cos(a0) * radius, yBase, Mathf.Sin(a0) * radius);
				var b1 = new Vector3(Mathf.Cos(a1) * radius, yBase, Mathf.Sin(a1) * radius);
				// Side: base -> apex (CCW seen from outside).
				tris.Add(b0); tris.Add(apex); tris.Add(b1);
				// Base cap: reversed winding, faces down.
				tris.Add(b1); tris.Add(new Vector3(0f, yBase, 0f)); tris.Add(b0);
			}
			var st = new SurfaceTool();
			st.Begin(Mesh.PrimitiveType.Triangles);
			foreach (var v in tris)
			{
				// Object-space UVs: v runs base->tip so the fluid's flow and
				// meniscus map to the cone's height.
				st.SetUV(new Vector2(
					(v.X / radius + 1f) * 0.5f,
					(v.Y / height + 0.5f)));
				st.AddVertex(v);
			}
			st.GenerateNormals(); // flat: every face has its own vertices
			return st.Commit();
		}

		/// <summary>Flat-shaded hex prism with a pyramidal tip, centered on the
		/// origin. radius = hex circumradius, height = total height.</summary>
		private static ArrayMesh BuildQuartzMesh(float radius, float height)
		{
			float bodyTop = height * 0.32f;   // tip starts here
			float bodyBot = -height * 0.5f;
			var tris = new List<Vector3>();
			for (int i = 0; i < 6; i++)
			{
				float a0 = i * Mathf.Pi / 3f, a1 = (i + 1) * Mathf.Pi / 3f;
				var b0 = new Vector3(Mathf.Cos(a0) * radius, bodyBot, Mathf.Sin(a0) * radius);
				var b1 = new Vector3(Mathf.Cos(a1) * radius, bodyBot, Mathf.Sin(a1) * radius);
				var t0 = new Vector3(Mathf.Cos(a0) * radius, bodyTop, Mathf.Sin(a0) * radius);
				var t1 = new Vector3(Mathf.Cos(a1) * radius, bodyTop, Mathf.Sin(a1) * radius);
				tris.Add(b0); tris.Add(b1); tris.Add(t1);
				tris.Add(b0); tris.Add(t1); tris.Add(t0);
			}
			// Tip: hex fan to the apex. Base: hex fan (reversed winding).
			var apex = new Vector3(0f, height * 0.5f, 0f);
			for (int i = 0; i < 6; i++)
			{
				float a0 = i * Mathf.Pi / 3f, a1 = (i + 1) * Mathf.Pi / 3f;
				tris.Add(new Vector3(Mathf.Cos(a0) * radius, bodyTop, Mathf.Sin(a0) * radius));
				tris.Add(new Vector3(Mathf.Cos(a1) * radius, bodyTop, Mathf.Sin(a1) * radius));
				tris.Add(apex);
				tris.Add(new Vector3(Mathf.Cos(a1) * radius, bodyBot, Mathf.Sin(a1) * radius));
				tris.Add(new Vector3(Mathf.Cos(a0) * radius, bodyBot, Mathf.Sin(a0) * radius));
				tris.Add(new Vector3(0f, bodyBot, 0f));
			}
			var st = new SurfaceTool();
			st.Begin(Mesh.PrimitiveType.Triangles);
			foreach (var v in tris)
			{
				// Object-space UVs: v runs bottom->top so the fluid shader's
				// vertical flow/meniscus maps to the crystal's height.
				st.SetUV(new Vector2(
					(v.X / radius + 1f) * 0.5f,
					(v.Y / height + 0.5f)));
				st.AddVertex(v);
			}
			st.GenerateNormals(); // flat: every face has its own vertices
			return st.Commit();
		}

		public void SetHover(bool on) => _hover = on;

		/// <summary>Click feedback: pulse the liquid AND jolt the surface so
		/// it sloshes against the container wall.</summary>
		public void Pulse()
		{
			_clickPulse = 1f;
			_tiltVel += 2.2f;
		}

		public override void _Process(double delta)
		{
			float t = (float)Time.GetTicksMsec() / 1000f;
			float dt = Mathf.Min((float)delta, 0.05f);

			// Gentle sway + bob around the base position (no drift). The shell
			// does NOT spin - the label is etched on its front face - and the
			// fluid does NOT spin either: its pattern lives in object-space UVs
			// and spinning popped the bands across flat facets (visible jitter).
			// The shader's upward flow carries the liquid motion instead.
			float flip = _shape == Shape.ConeDown ? Mathf.Pi : 0f;
			var sway = Mathf.Sin(t * 0.9f + _phase) * 0.12f;
			_crystalMesh.Rotation = new Vector3(flip, sway, 0f);
			float y = _base.Y + Mathf.Sin(t * 1.5f + _phase) * 0.05f + (_hover ? 0.06f : 0f);
			GlobalPosition = _base + new Vector3(0f, y - _base.Y, 0f);

			// Liquid physics: the surface leans against container acceleration
			// via a spring-damper, so bob, hover-lift and clicks all slosh it.
			float vel = (y - _prevY) / dt;
			float acc = (vel - _prevVel) / dt;
			_prevY = y;
			_prevVel = vel;
			float target = Mathf.Clamp(-acc * 0.02f, -0.3f, 0.3f);
			_tiltVel += (target - _tilt) * 26f * dt - _tiltVel * 5.5f * dt;
			_tilt = Mathf.Clamp(_tilt + _tiltVel * dt, -0.35f, 0.35f);

			// Fluid energy: hover + decaying click pulse; slosh from the bob.
			// The fluid mesh keeps its flip rotation from _Ready and never
			// spins (spinning popped the UV bands across flat facets).
			if (_clickPulse > 0f) _clickPulse = Mathf.Max(0f, _clickPulse - dt * 3.5f);
			float boost = (_hover ? 0.4f : 0f) + _clickPulse * 0.7f;
			float bobVel = Mathf.Cos(t * 1.5f + _phase) * 0.05f * 1.5f;
			_fluidMat.SetShaderParameter("time", t + _phase);
			_fluidMat.SetShaderParameter("boost", boost);
			_fluidMat.SetShaderParameter("wobble", new Vector2(bobVel * 2.0f, -bobVel * 3.0f));
			_fluidMat.SetShaderParameter("tilt", _tilt);

			// Glass shell brightens on hover.
			float shellAlpha = 0.1f + (_hover ? 0.06f : 0f) + _clickPulse * 0.1f;
			_shellMat.AlbedoColor = new Color(0.92f, 0.96f, 1.0f, shellAlpha);
		}
	}
}
