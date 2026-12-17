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
	private Label _padMusic = null!;
	private readonly Stack<Screen> _stack = new();
	private readonly List<Orb> _orbs = new();
	private readonly List<Control> _footerBtns = new();
	private readonly List<(Label Glyph, Label Word)> _padParts = new();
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
	private bool _scalePrinted;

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
			// automated captures don't seize the owner's display.
			if (OS.GetEnvironment("VIBE_MENU_SHOTS") == "")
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
			BuildFooterPad();
			BuildOrbs();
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
		// The pad already shows a ♪ glyph before this label (glyph/word split).
		if (_padMusic != null) _padMusic.Text = StyleName(_audio.Style);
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

	private void BuildFooterPad()
	{
		// Glyph + word split: glyphs #c4006b, words #06263f (reference pad).
		var glyphs = new[] { "▲", "▼", "○", "△", "♪" };
		var words = new[] { "PREV", "NEXT", "SELECT", "BACK", "DnB" };
		Action[] actions =
		{
			() => _tiles.MoveVertical(-1),
			() => _tiles.MoveVertical(1),
			() => ActivateSelected(),
			() => Back(),
			() => { _audio.CycleMusicStyle(); SyncPadMusic(); Toast($"MUSIC · {StyleName(_audio.Style)}"); },
		};
		for (int i = 0; i < glyphs.Length; i++)
		{
			int index = i;
			var btn = new Control { Name = $"Pad{i}" };
			var bg = new ColorRect { Color = new Color(0.87f, 0.93f, 0.97f, 0.95f) };
			bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			btn.AddChild(bg);
			var box = new HBoxContainer
			{
				Alignment = BoxContainer.AlignmentMode.Center,
				MouseFilter = Control.MouseFilterEnum.Ignore,
			};
			box.SetAnchorsPreset(Control.LayoutPreset.FullRect);
			var gl = new Label { Text = glyphs[i], MouseFilter = Control.MouseFilterEnum.Ignore };
			gl.AddThemeColorOverride("font_color", new Color(0.769f, 0f, 0.42f)); // #c4006b
			var wd = new Label { Text = words[i], MouseFilter = Control.MouseFilterEnum.Ignore };
			wd.AddThemeColorOverride("font_color", new Color(0.024f, 0.149f, 0.247f)); // #06263f
			box.AddChild(gl);
			box.AddChild(wd);
			btn.AddChild(box);
			btn.GuiInput += evt =>
			{
				if (evt is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
					actions[index]();
			};
			btn.MouseFilter = Control.MouseFilterEnum.Stop;
			_hudLayer.AddChild(btn);
			_footerBtns.Add(btn);
			_padParts.Add((gl, wd));
			if (i == 4) _padMusic = wd;
		}
		LayoutHud(); // place pads now that they exist
	}

	private void BuildOrbs()
	{
		// Bottom corners per §1: ±min(visW/2-0.85, 6.4), y=-2.92. BACK magenta,
		// MUSIC cyan (§2). BACK hidden on main (handled in EnterScreen).
		float visW = FrustumWidth();
		float ox = Mathf.Min(visW / 2f - 0.85f, 6.4f);
		_orbs.Add(Orb.Create(new Vector3(-ox, -2.92f, 0f),
			new Color(1f, 0.18f, 0.53f), "BACK", Back));
		_orbs.Add(Orb.Create(new Vector3(ox, -2.92f, 0f),
			new Color(0f, 0.784f, 1f), "MUSIC", () => { _audio.CycleMusicStyle(); SyncPadMusic(); Toast($"MUSIC · {StyleName(_audio.Style)}"); }));
		foreach (var orb in _orbs) AddChild(orb);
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
		_pressStart = new Control { Name = "PressStart" };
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
		int padFont = Mathf.Max(8, (int)(12 * fs));
		int toastFont = Mathf.Max(9, (int)(14 * fs));
		int subFont = Mathf.Max(8, (int)(15 * fs));
		foreach (var l in new[] { _hudTopLeft, _stateLabel, _headTag, _bootNote })
			if (l != null) l.AddThemeFontSizeOverride("font_size", hudFont);
		_toast.AddThemeFontSizeOverride("font_size", toastFont);
		if (_titleSub != null) _titleSub.AddThemeFontSizeOverride("font_size", subFont);
		_panelText.AddThemeFontSizeOverride("font_size", toastFont);
		foreach (var (gl, wd) in _padParts)
		{
			gl.AddThemeFontSizeOverride("font_size", padFont);
			wd.AddThemeFontSizeOverride("font_size", padFont);
		}

		_hudDot.Position = new Vector2(16 * fs, 14 * fs);
		_hudDot.AddThemeFontSizeOverride("font_size", hudFont);
		_hudTopLeft.Position = new Vector2(16 * fs + 22 * fs, 14 * fs);
		_stateLabel.Size = new Vector2(324 * fs, 30 * fs);
		_stateLabel.Position = new Vector2(s.X - 324 * fs - 16 * fs, 14 * fs);

		// Title block: left 4.5vw, top 7.5vh (§1); glyph height = 0.128 of
		// canvas height (clamp(44,7.2vw,96)px @720). Baked texture is cropped
		// to glyph bounds, so block size follows the texture aspect.
		if (_titleBlock != null && _titleBlock.Texture != null)
		{
			var ts = _titleBlock.Texture.GetSize();
			float aspect = ts.X / (float)Mathf.Max(1, ts.Y);
			float blockH = 0.128f * s.Y / 0.8f; // glyphs fill ~80% of crop
			_titleBlock.Position = new Vector2(4.5f * vw, 7.5f * vh);
			_titleBlock.Size = new Vector2(blockH * aspect, blockH);
			if (_titleSub != null)
				_titleSub.Position = _titleBlock.Position + new Vector2(4f, blockH * 0.82f);
		}

		// Screen head: left 4.5vw, top 8vh; glyph = 0.0944 of canvas height.
		if (_headBlock != null && _headBlock.Texture != null)
		{
			var hs = _headBlock.Texture.GetSize();
			float aspect = hs.X / (float)Mathf.Max(1, hs.Y);
			float blockH = 0.0944f * s.Y / 0.8f;
			_headBlock.Position = new Vector2(4.5f * vw, 8f * vh);
			_headBlock.Size = new Vector2(blockH * aspect, blockH);
			if (_headTag != null)
				_headTag.Position = _headBlock.Position + new Vector2(4f, blockH * 0.82f + 4f * fs);
		}

		// Toast pill: bottom center, bottom:104px @720 (§5).
		_toast.Size = new Vector2(Mathf.Min(560f * fs, s.X * 0.5f), 44 * fs);
		_toastBg.Size = _toast.Size;
		_toast.Position = new Vector2((s.X - _toast.Size.X) / 2f, s.Y - 104 * fs - 44 * fs);
		_toastBg.Position = _toast.Position;

		// Footer pad: bottom center row of five (§6).
		float btnW = 150f * fs, btnH = 40f * fs, gap = 10f * fs;
		float totalW = btnW * 5 + gap * 4;
		for (int i = 0; i < _footerBtns.Count; i++)
		{
			_footerBtns[i].Position = new Vector2((s.X - totalW) / 2f + i * (btnW + gap), s.Y - 52 * fs);
			_footerBtns[i].Size = new Vector2(btnW, btnH);
		}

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

		// Panel: right 4vw, top 24vh, width min(430px, 42vw) (§1).
		float pw = Mathf.Min(430f * fs, s.X * 0.42f);
		float ph = s.Y * 0.52f;
		_panelBg.Position = new Vector2(s.X - pw - 4f * vw, 24f * vh);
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

		if (OS.GetEnvironment("VIBE_MENU_SHOTS") != "" && !_scalePrinted && _tiles.Tiles.Count > 0)
		{
			_scalePrinted = true;
			var cam = GetViewport().GetCamera3D();
			var t0 = _tiles.Tiles[0];
			GD.Print($"[ScaleProbe] cam={cam.GlobalPosition} fov={cam.Fov} bar0={t0.GlobalPosition} scale={t0.GlobalScale} canvas={GetViewport().GetVisibleRect().Size}");
		}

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

		public Action? ClickAction { get; set; }

		public static Orb Create(Vector3 pos, Color tint, string label, Action? action)
		{
			return new Orb
			{
				_base = pos,
				Position = pos,
				ClickAction = action,
				_phase = GD.Randf() * 6.28f,
				_tint = tint,
				_labelText = label,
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

			// Label sprite on the inward side (§5).
			var labelMesh = new Label3D
			{
				Text = _labelText,
				Position = new Vector3(Position.X < 0 ? 1.18f : -1.18f, 0, 0),
				PixelSize = 0.005f,
				Modulate = Colors.White,
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				NoDepthTest = true,
			};
			labelMesh.FontSize = 62;
			AddChild(labelMesh);

			AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 0.5f } });
			if (OS.GetEnvironment("VIBE_MENU_SHOTS") != "")
				GD.Print($"[Orb] {_labelText} built: pos={GlobalPosition} vis={Visible} inTree={IsInsideTree()} sphereInTree={_sphere.IsInsideTree()}");
		}

		public void Pulse() => Scale = Vector3.One * 1.25f;

		public void SetHover(bool on) => _hover = on;

		public override void _Process(double delta)
		{
			float t = (float)Time.GetTicksMsec() / 1000f;
			float dt = (float)delta;
			float hoverZ = _hover ? 0.4f : 0f;
			float hoverScale = _hover ? 0.22f : 0f;
			Vector3 target = _base + new Vector3(0, Mathf.Sin(t * 2.1f + _phase) * 0.09f, hoverZ);
			GlobalPosition = GlobalPosition.Lerp(target, 1f - Mathf.Exp(-8f * dt));
			Scale = Scale.Lerp(Vector3.One + Vector3.One * hoverScale, 1f - Mathf.Exp(-8f * dt));
			_core.Rotate(Vector3.Up, 2.2f * dt);
			_ring.RotateObjectLocal(Vector3.Forward, 1.6f * dt);
			float a = 0.55f + (_hover ? 0.45f : 0f) + Mathf.Sin(t * 2.2f + _phase) * 0.08f;
			_haloMat.AlbedoColor = new Color(_tint.R, _tint.G, _tint.B, a);
			_gelMat.AlbedoColor = new Color(_tint.R, _tint.G, _tint.B, _hover ? 1f : 0.92f);
		}
	}
}
