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
/// </summary>
public partial class MenuDemo : Node3D
{
	private enum Screen { Boot, Main, NewGame, Load, Settings, Credits, About }

	private MenuWorld _world = null!;
	private MenuTiles3D _tiles = null!;
	private MenuBaker _baker = null!;
	private readonly List<Tile3D> _footer = new();
	private readonly Stack<Screen> _stack = new();
	private readonly List<Orb> _orbs = new();

	private MeshInstance3D _banner = null!;
	private MeshInstance3D? _heading;
	private ColorRect _flash = null!;
	private ColorRect _crt = null!;
	private CanvasLayer _panelLayer = null!;
	private Label _panelText = null!;
	private ColorRect _loadTrack = null!;
	private ColorRect _loadFill = null!;
	private Label _stateLabel = null!;
	private Label _toast = null!;

	private Screen _screen = Screen.Boot;
	private bool _busy;
	private bool _bootPressed;
	private bool _musicOn = true;
	private bool _crtOn = true;
	private bool _swayOn = true;
	private Tile3D? _footerHover;
	private float _creditsScroll;

	private const string CreditsText =
		"VIBEGAME\n\n" +
		"DESIGN & VIBES ......... YOU\n" +
		"CODE ................... OPENCODE\n" +
		"ART .................... COMFYUI ROLLS\n" +
		"CLEANUP ............... PYTHON SCRIPTS\n" +
		"MOUNTAINS .............. BRYCE SPIRIT\n" +
		"CHROME ................ PAINTED ENV MAP\n" +
		"MUSIC ................. PENDING\n" +
		"........................ COMFYUI BACK BURNER\n" +
		"SCANLINES .............. CRT MEMORY\n" +
		"\n" +
		"THANK YOU FOR PLAYING THE DEMO DISC\n";

	private const string AboutText =
		"WHAT IS THIS THING\n\n" +
		"VIBEGAME IS A DARK-FANTASY FARM SIM\n" +
		"WRAPPED IN A Y2K DASHBOARD.\n\n" +
		"GROW CROPS. TRADE WITH BRAM.\n" +
		"CLIMB THE INFLUENCE TIERS.\n" +
		"TRY NOT TO GET EATEN.\n\n" +
		"THIS MENU IS THE PROTOTYPE DISC -\n" +
		"THE GAME ITSELF LIVES BEHIND THE\n" +
		"PRESS START SCREEN.\n";

	public override async void _Ready()
	{
		try
		{
			_world = new MenuWorld { Name = "World" };
			AddChild(_world);

			_tiles = new MenuTiles3D { Name = "Tiles" };
			_world.TileAnchor.AddChild(_tiles);

			_baker = new MenuBaker { Name = "Baker" };
			AddChild(_baker);

			BuildHud();
			await BuildTitleAndBanner();
			await BuildFooterPad();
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

	private (string Label, bool Disabled, string Sub, Action Action)[] BarsFor(Screen s) => s switch
	{
		Screen.Main => new (string, bool, string, Action)[]
		{
			("NEW GAME", false, "start a fresh save", () => _ = Goto(Screen.NewGame)),
			("LOAD GAME", false, "memory card · 1 slot used", () => _ = Goto(Screen.Load)),
			("SETTINGS", false, "sound · picture · sway", () => _ = Goto(Screen.Settings)),
			("CREDITS", false, "who made this", () => _ = Goto(Screen.Credits)),
			("ABOUT", false, "what is this thing", () => _ = Goto(Screen.About)),
		},
		Screen.NewGame => new (string, bool, string, Action)[]
		{
			("PEASANT", false, "gentle vibes", () => Toast("difficulty locked in the demo")),
			("FARMER", false, "honest work", () => Toast("difficulty locked in the demo")),
			("MAGNATE", false, "gold go brrr", () => Toast("difficulty locked in the demo")),
			("IRONMAN", true, "no saves · no mercy", () => { }),
			("BACK", false, "back to main menu", Back),
		},
		Screen.Load => new (string, bool, string, Action)[]
		{
			("SLOT 1", false, "VIBEFARM · 12 days · diablo tier", () => Toast("slot 1 loaded (demo)")),
			("SLOT 2", true, "empty", () => { }),
			("SLOT 3", true, "empty", () => { }),
			("BACK", false, "back to main menu", Back),
		},
		Screen.Settings => new (string, bool, string, Action)[]
		{
			("MUSIC", false, _musicOn ? "on · dnb pending" : "off · dnb pending",
				() => { _musicOn = !_musicOn; Toast(_musicOn ? "music on (track pending)" : "music off"); _ = RebuildBars(); }),
			("CRT", false, _crtOn ? "on" : "off",
				() => { _crtOn = !_crtOn; _crt.Visible = _crtOn; _ = RebuildBars(); }),
			("SWAY", false, _swayOn ? "on" : "off",
				() => { _swayOn = !_swayOn; _world.SwayEnabled = _swayOn; _ = RebuildBars(); }),
			("BACK", false, "back to main menu", Back),
		},
		Screen.Credits => new (string, bool, string, Action)[] { ("BACK", false, "back to main menu", Back) },
		Screen.About => new (string, bool, string, Action)[] { ("BACK", false, "back to main menu", Back) },
		_ => Array.Empty<(string, bool, string, Action)>(),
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
			_banner.Visible = next == Screen.Boot || next == Screen.Main;
			_loadTrack.Visible = false;
			_loadFill.Visible = false;

			await ToSignal(GetTree().CreateTimer(0.22f), SceneTreeTimer.SignalName.Timeout);

			await UpdateHeadingAsync(next);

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
		if (_stack.Count > 0) _ = EnterScreen(_stack.Pop(), push: false);
		else _ = EnterScreen(Screen.Main, push: false);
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

	private void UpdateStateLabel() =>
		_stateLabel.Text = (_screen == Screen.Boot ? "BOOT" : _screen.ToString().ToUpperInvariant()) + " · 60HZ";

	/// <summary>Chrome screen heading above the bars ("NEW GAME", "SETTINGS"...).</summary>
	private async Task UpdateHeadingAsync(Screen s)
	{
		string? text = s switch
		{
			Screen.NewGame => "NEW GAME",
			Screen.Load => "LOAD GAME",
			Screen.Settings => "SETTINGS",
			Screen.Credits => "CREDITS",
			Screen.About => "ABOUT",
			_ => null,
		};
		if (text == null)
		{
			if (_heading != null) _heading.Visible = false;
			return;
		}

		var tex = await _baker.BakeAsync(text, FaceStyle.ChromeTitle);
		if (_heading == null)
		{
			_heading = new MeshInstance3D
			{
				Name = "Heading",
				Position = new Vector3(1.5f, 2.4f, -1.8f),
				RotationDegrees = new Vector3(90, 0, 0),
			};
			AddChild(_heading);
		}
		_heading.Mesh = new PlaneMesh { Size = new Vector2(3.9f, 1.22f) };
		_heading.MaterialOverride = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoTexture = tex,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		_heading.Visible = true;
		_heading.Scale = Vector3.One * 0.7f;
		var tw = CreateTween();
		tw.TweenProperty(_heading, "scale", Vector3.One, 0.35f)
			.SetTrans(Tween.TransitionType.Back)
			.SetEase(Tween.EaseType.Out);
	}

	// ---------------------------------------------------------------- pieces

	private async Task BuildTitleAndBanner()
	{
		var titleTex = await _baker.BakeAsync("VIBEGAME", FaceStyle.ChromeTitle, "Y2K MENU SYSTEM · DEMO DISC");
		var title = new MeshInstance3D
		{
			Name = "Title",
			Mesh = new PlaneMesh { Size = new Vector2(5.2f, 1.62f) },
			Position = new Vector3(-2.4f, 2.5f, -2.0f),
			RotationDegrees = new Vector3(90, 0, 0),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoTexture = titleTex,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			},
		};
		AddChild(title);

		var bannerTex = await _baker.BakeAsync("PRESS START", FaceStyle.ChromeBanner);
		_banner = new MeshInstance3D
		{
			Name = "Banner",
			Mesh = new PlaneMesh { Size = new Vector2(3.0f, 0.75f) },
			Position = new Vector3(0.75f, -1.5f, -1.1f),
			RotationDegrees = new Vector3(90, 0, 0),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoTexture = bannerTex,
			},
		};
		AddChild(_banner);
	}

	private async Task BuildFooterPad()
	{
		var labels = new[] { "PREV", "NEXT", "SELECT", "BACK", "DnB" };
		Action[] actions =
		{
			() => _tiles.MoveVertical(-1),
			() => _tiles.MoveVertical(1),
			() => ActivateSelected(),
			() => Back(),
			() => Toast("DnB track pending - ComfyUI back burner"),
		};
		for (int i = 0; i < labels.Length; i++)
		{
			var face = await _baker.BakeAsync(labels[i], FaceStyle.BarLabel);
			var tile = new Tile3D();
			tile.Build(labels[i], face, null, bar: true, faceSize: new Vector2(1.05f, 0.36f));
			tile.Position = new Vector3(-2.4f + i * 1.2f, -2.55f, -1.5f);
			tile.SetBase(tile.Position);
			AddChild(tile);
			_footer.Add(tile);
			tile.ClickAction = actions[i];
		}
	}

	private void BuildOrbs()
	{
		_orbs.Add(Orb.Create(new Vector3(-4.8f, 2.3f, -2.2f),
			new Color(1f, 0.18f, 0.53f), Back));                        // back orb, magenta
		_orbs.Add(Orb.Create(new Vector3(4.8f, 2.3f, -2.2f),
			new Color(0f, 0.784f, 1f), () => Toast(_musicOn ? "music on (track pending)" : "music off"))); // music orb, cyan
		foreach (var orb in _orbs) AddChild(orb);
	}

	private void BuildHud()
	{
		var hud = new CanvasLayer { Name = "Hud", Layer = 10 };
		AddChild(hud);
		var cyan = new Color(0.55f, 0.85f, 0.95f);

		var topLeft = new Label
		{
			Text = "● MEMORY CARD · 8 MB",
			Position = new Vector2(16, 14),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		topLeft.AddThemeFontSizeOverride("font_size", 20);
		topLeft.AddThemeColorOverride("font_color", cyan);
		hud.AddChild(topLeft);

		_stateLabel = new Label
		{
			Position = new Vector2(940, 14),
			Size = new Vector2(324, 30),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_stateLabel.AddThemeFontSizeOverride("font_size", 20);
		_stateLabel.AddThemeColorOverride("font_color", cyan);
		hud.AddChild(_stateLabel);

		var line1 = new Label
		{
			Text = "SOUND ON · HEADPHONES RECOMMENDED",
			Position = new Vector2(390, 636),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		line1.AddThemeFontSizeOverride("font_size", 18);
		line1.AddThemeColorOverride("font_color", cyan);
		hud.AddChild(line1);

		var line2 = new Label
		{
			Text = "CLICK THE CHROME BARS · ARROW KEYS + ENTER WORK TOO",
			Position = new Vector2(340, 664),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		line2.AddThemeFontSizeOverride("font_size", 18);
		line2.AddThemeColorOverride("font_color", cyan);
		hud.AddChild(line2);

		// Toast, top center.
		_toast = new Label
		{
			Position = new Vector2(340, 90),
			Size = new Vector2(600, 30),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Modulate = new Color(1f, 1f, 1f, 0f),
		};
		_toast.AddThemeFontSizeOverride("font_size", 22);
		_toast.AddThemeColorOverride("font_color", new Color(0.85f, 0.95f, 1f));
		hud.AddChild(_toast);

		// Boot loading bar.
		_loadTrack = new ColorRect
		{
			Size = new Vector2(420, 12),
			Position = new Vector2(430, 560),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = new Color(0.04f, 0.5f, 0.84f),
			Visible = false,
		};
		hud.AddChild(_loadTrack);
		_loadFill = new ColorRect
		{
			Size = new Vector2(0, 12),
			Position = new Vector2(430, 560),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = new Color(0.1f, 0.89f, 1f),
			Visible = false,
		};
		hud.AddChild(_loadFill);

		// Info panel (credits scroll / about).
		_panelLayer = new CanvasLayer { Name = "Panel", Layer = 12 };
		AddChild(_panelLayer);
		var panelBg = new ColorRect
		{
			Size = new Vector2(560, 420),
			Position = new Vector2(360, 150),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = new Color(0.02f, 0.05f, 0.12f, 0.88f),
		};
		_panelLayer.AddChild(panelBg);
		var panelBorder = new ColorRect
		{
			Size = new Vector2(560, 4),
			Position = new Vector2(360, 146),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = new Color(0.55f, 0.85f, 0.95f),
		};
		_panelLayer.AddChild(panelBorder);
		_panelText = new Label
		{
			Size = new Vector2(520, 400),
			Position = new Vector2(380, 160),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			ClipText = true,
		};
		_panelText.AddThemeFontSizeOverride("font_size", 22);
		_panelText.AddThemeColorOverride("font_color", new Color(0.8f, 0.92f, 1f));
		_panelLayer.AddChild(_panelText);

		// CRT scanline overlay.
		var crtLayer = new CanvasLayer { Name = "Crt", Layer = 30 };
		AddChild(crtLayer);
		_crt = new ColorRect
		{
			Size = new Vector2(1280, 720),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = Colors.White,
		};
		_crt.Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_scanlines.gdshader") };
		crtLayer.AddChild(_crt);

		// Screen-change flash.
		var flashLayer = new CanvasLayer { Name = "Flash", Layer = 31 };
		AddChild(flashLayer);
		_flash = new ColorRect
		{
			Size = new Vector2(1280, 720),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Color = new Color(0.85f, 0.95f, 1f),
			Modulate = new Color(1f, 1f, 1f, 0f),
		};
		flashLayer.AddChild(_flash);
	}

	private void UpdatePanel(Screen s)
	{
		bool show = s == Screen.Credits || s == Screen.About;
		_panelLayer.Visible = show;
		_creditsScroll = 0;
		if (s == Screen.Credits)
		{
			_panelText.Text = CreditsText;
			_panelText.Position = new Vector2(380, 560); // starts below, scrolls up
		}
		else if (s == Screen.About)
		{
			_panelText.Text = AboutText;
			_panelText.Position = new Vector2(380, 170);
		}
	}

	private void Toast(string text)
	{
		_toast.Text = text;
		var tw = CreateTween();
		tw.TweenProperty(_toast, "modulate", new Color(1f, 1f, 1f, 1f), 0.15f);
		tw.TweenInterval(1.4f);
		tw.TweenProperty(_toast, "modulate", new Color(1f, 1f, 1f, 0f), 0.6f);
	}

	private void Flash()
	{
		_flash.Modulate = new Color(1f, 1f, 1f, 0.5f);
		var tw = CreateTween();
		tw.TweenProperty(_flash, "modulate", new Color(1f, 1f, 1f, 0f), 0.3f);
	}

	private void PressStart()
	{
		if (_bootPressed || _busy) return;
		_bootPressed = true;
		_loadTrack.Visible = true;
		_loadFill.Visible = true;
		var tw = CreateTween();
		tw.TweenProperty(_loadFill, "size", new Vector2(420, 12), 0.9f)
			.SetTrans(Tween.TransitionType.Quad)
			.SetEase(Tween.EaseType.InOut);
		tw.TweenCallback(Callable.From(() => _ = EnterScreen(Screen.Main, push: false)));
	}

	public override void _Process(double delta)
	{
		float t = (float)Time.GetTicksMsec() / 1000f;
		float dt = (float)delta;

		if (_banner != null && _banner.Visible)
			_banner.Scale = Vector3.One * (1f + Mathf.Sin(t * 2.4f) * 0.03f);

		_tiles.SetAccent(_world.AccentCurrent);
		foreach (var tile in _footer) tile.Accent = _world.AccentCurrent;

		// Credits auto-scroll.
		if (_screen == Screen.Credits && _panelLayer.Visible)
		{
			_creditsScroll -= dt * 40f;
			if (_creditsScroll < -820f) _creditsScroll = 0f;
			_panelText.Position = new Vector2(380, 560f + _creditsScroll);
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
				case Key.M: Toast(_musicOn ? "music on (track pending)" : "music off"); return;
				case Key.Up or Key.W: _tiles.MoveVertical(-1); return;
				case Key.Down or Key.S: _tiles.MoveVertical(1); return;
				case Key.Left or Key.A: _tiles.MoveHorizontal(-1); return;
				case Key.Right or Key.D: _tiles.MoveHorizontal(1); return;
				case Key.Enter or Key.KpEnter or Key.E: ActivateSelected(); return;
			}
		}

		if (@event is InputEventMouseMotion motion)
		{
			var hit = Raycast(motion.Position);
			if (hit is Tile3D tile && !tile.Disabled && _footer.Contains(tile))
			{
				if (_footerHover != tile)
				{
					_footerHover?.SetFocused(false);
					tile.SetFocused(true);
					_footerHover = tile;
				}
			}
			else if (hit is Tile3D gridTile && !gridTile.Disabled)
			{
				int idx = _tiles.IndexOf(gridTile);
				if (idx >= 0) _tiles.SetSelected(idx);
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
				if (_footer.Contains(tile))
				{
					tile.Bounce();
					tile.ClickAction?.Invoke();
					return;
				}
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
		if (tile == null || tile.Disabled) return;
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

		/// <summary>Clickable corner orb: chrome sphere with a tinted glow.</summary>
		private sealed partial class Orb : StaticBody3D
		{
			private MeshInstance3D _mesh = null!;
			private StandardMaterial3D _glowMat = null!;
			private float _phase;
			private Color _tint;

			public Action? ClickAction { get; set; }

			public static Orb Create(Vector3 pos, Color tint, Action? action)
			{
				return new Orb
				{
					Position = pos,
					ClickAction = action,
					_phase = GD.Randf() * 6.28f,
					_tint = tint,
				};
			}

			public override void _Ready()
			{
				var chrome = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_chrome.gdshader") };
				_mesh = new MeshInstance3D
				{
					Mesh = new SphereMesh { Radius = 0.34f, Height = 0.68f, RadialSegments = 48 },
					MaterialOverride = chrome,
				};
				AddChild(_mesh);

				_glowMat = new StandardMaterial3D
				{
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
					AlbedoTexture = MenuWorld.MakeGlowTexture(),
					Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
					AlbedoColor = new Color(_tint.R, _tint.G, _tint.B, 0.3f),
				};
				AddChild(new MeshInstance3D
				{
					Mesh = new PlaneMesh { Size = new Vector2(1.1f, 1.1f) },
					Position = new Vector3(0, 0, -0.1f),
					RotationDegrees = new Vector3(90, 0, 0),
					MaterialOverride = _glowMat,
				});
				AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 0.4f } });
			}

			public void Pulse() => Scale = Vector3.One * 1.25f;

			public override void _Process(double delta)
			{
				float t = (float)Time.GetTicksMsec() / 1000f;
				float dt = (float)delta;
				Scale = Scale.Lerp(Vector3.One, 1f - Mathf.Exp(-6f * dt));
				_mesh.Rotate(Vector3.Up, 0.6f * dt);
				if (_glowMat != null)
				{
					float a = 0.30f + Mathf.Sin(t * 2.2f + _phase) * 0.10f;
					_glowMat.AlbedoColor = new Color(_tint.R, _tint.G, _tint.B, a);
				}
			}
		}
	}
