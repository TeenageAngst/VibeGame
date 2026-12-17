using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>Baked face styles: plain navy label (grid tiles), chrome bar
/// (menu bars), chrome-gradient title, chrome banner (PRESS START).</summary>
public enum FaceStyle { NavyLabel, BarLabel, ChromeTitle, ChromeBanner }

/// <summary>Right-side glyph drawn on a chrome bar face (spec §3/§4).</summary>
public enum BarGlyph { None, Chevron, RadioOn, RadioOff, Play }

/// <summary>
/// Bakes menu face textures. Bar faces follow the reference canvas spec:
/// 1024x140 chrome gradient + 16% accent wash + left stripe/highlight +
/// two rivets + diamond glyph, with embossed label/sub and a right-side
/// value/glyph. Title uses the CSS chrome-text gradient stops. Results are
/// cached by style+label+sub+accent.
/// </summary>
public partial class MenuBaker : Node
{
	private static readonly Dictionary<string, ImageTexture> Cache = new();

	// Reference chrome ramp stops (color, position) for bar/banner faces (§4).
	private static readonly (Color Color, float At)[] BarRamp =
	{
		(Hex("ffffff"), 0f), (Hex("c3d9e8"), 0.30f), (Hex("6d8aa3"), 0.49f),
		(Hex("eef9ff"), 0.53f), (Hex("93b4ca"), 0.78f), (Hex("e6f5ff"), 1f),
	};

	// CSS .chromeText gradient stops for the title (§3).
	private static readonly (Color Color, float At)[] TitleRamp =
	{
		(Hex("ffffff"), 0f), (Hex("d9f3ff"), 0.28f), (Hex("5f87a3"), 0.49f),
		(Hex("eaf9ff"), 0.53f), (Hex("7fb6d9"), 0.72f), (Hex("ffffff"), 1f),
	};

	private static Color Hex(string h) => new(
		Convert.ToInt32(h.Substring(0, 2), 16) / 255f,
		Convert.ToInt32(h.Substring(2, 2), 16) / 255f,
		Convert.ToInt32(h.Substring(4, 2), 16) / 255f);

	private readonly SubViewport _vp = new();
	private readonly TextureRect _faceBg = new();
	private readonly ColorRect _bg = new();
	private readonly Label _labelShadow = new();
	private readonly Label _label = new();
	private readonly Label _sub = new();
	private readonly Label _value = new();
	private readonly Polygon2D _glyph = new();
	private readonly Polygon2D _glyphInner = new();

	public MenuBaker()
	{
		_vp.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;

		_vp.AddChild(_bg);
		_bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_vp.AddChild(_faceBg);
		_faceBg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_faceBg.StretchMode = TextureRect.StretchModeEnum.Scale;
		_vp.AddChild(_glyph);
		_vp.AddChild(_glyphInner);
		_vp.AddChild(_labelShadow);
		_vp.AddChild(_label);
		_vp.AddChild(_sub);
		_vp.AddChild(_value);
		_labelShadow.AddThemeColorOverride("font_color", new Color(1f, 1f, 1f, 0.9f));
		_label.AddThemeColorOverride("font_color", Hex("06263f"));
		_sub.AddThemeColorOverride("font_color", new Color(0.024f, 0.149f, 0.247f, 0.78f));
		_value.AddThemeColorOverride("font_color", Hex("8a0050"));
		_value.HorizontalAlignment = HorizontalAlignment.Right;

		AddChild(_vp);
	}

	public async Task<ImageTexture> BakeAsync(string label, FaceStyle style = FaceStyle.NavyLabel, string? sub = null, bool iconLeft = false)
	{
		string key = $"{style}|{label}|{sub ?? ""}|{iconLeft}";
		if (Cache.TryGetValue(key, out var cached))
			return cached;

		var tex = style switch
		{
			FaceStyle.BarLabel => await BakeBarFace(label, sub, null, BarGlyph.Chevron, Hex("00e5ff")),
			FaceStyle.ChromeTitle => await BakeChromeText(label, sub),
			FaceStyle.ChromeBanner => await BakeBanner(label),
			_ => await BakeNavyLabel(label),
		};
		Cache[key] = tex;
		return tex;
	}

	/// <summary>1024x140 chrome bar face per spec §4: gradient + accent wash +
	/// stripe/highlight + rivets + diamond, embossed label/sub, right glyph.</summary>
	public async Task<ImageTexture> BakeBarFace(string label, string? sub, string? value, BarGlyph glyph, Color accent)
	{
		string key = $"barface|{label}|{sub ?? ""}|{value ?? ""}|{glyph}|{accent}";
		if (Cache.TryGetValue(key, out var cached))
			return cached;

		_vp.TransparentBg = false;
		_vp.Size = new Vector2I(1024, 140);
		_faceBg.Texture = ChromeFace(accent);
		_bg.Visible = false;

		bool hasSub = !string.IsNullOrEmpty(sub);
		_sub.Visible = hasSub;
		_sub.Text = sub ?? "";
		_sub.Position = new Vector2(152, 92);
		_sub.AddThemeFontSizeOverride("font_size", 25);

		bool showValue = glyph == BarGlyph.None && !string.IsNullOrEmpty(value);
		_value.Visible = showValue;
		_value.Text = value ?? "";
		_value.Position = new Vector2(1024 - 240, 44);
		_value.Size = new Vector2(190, 56);
		_value.AddThemeFontSizeOverride("font_size", 40);

		_glyph.Visible = glyph != BarGlyph.None;
		_glyphInner.Visible = glyph == BarGlyph.RadioOff;
		if (_glyph.Visible)
		{
			_glyph.Polygon = GlyphPoints(glyph);
			_glyph.Color = glyph == BarGlyph.Chevron ? accent : Hex("8a0050");
		}
		if (_glyphInner.Visible)
		{
			_glyphInner.Polygon = Circle(new Vector2(952, 70), 9);
			// Face is a pure vertical gradient, so the ring's punch-through
			// color is exactly the ramp color at the glyph's row.
			_glyphInner.Color = RampAt(BarRamp, 70f / 139f);
		}

		_labelShadow.Text = label;
		_label.Text = label;
		// Italic slant rotates labels about their center; -6deg keeps the
		// rotated corners inside the 140px face (steeper slants clipped).
		_labelShadow.Position = new Vector2(150, 30); // emboss copy 4px below
		_label.Position = new Vector2(150, 26);
		float size = 56f;
		_label.AddThemeFontSizeOverride("font_size", (int)size);
		_labelShadow.AddThemeFontSizeOverride("font_size", (int)size);

		float slant = Mathf.DegToRad(-6f);
		_label.Rotation = slant;
		_labelShadow.Rotation = slant;
		_sub.Rotation = slant;
		_value.Rotation = slant;

		var tex = await GrabAsync();
		Cache[key] = tex;
		return tex;
	}

	/// <summary>Chrome-gradient title text on transparency (§3 .chromeText).</summary>
	private async Task<ImageTexture> BakeChromeText(string label, string? sub)
	{
		_vp.TransparentBg = true;
		_vp.Size = new Vector2I(1024, 320);
		_faceBg.Texture = null;
		_bg.Visible = false;

		_labelShadow.Visible = false;
		_value.Visible = false;
		_glyph.Visible = false;
		_glyphInner.Visible = false;
		// Chrome-text ramp tints the glyphs: bake them white first, then
		// multiply by the gradient (dark label color would kill it).
		_label.AddThemeColorOverride("font_color", Colors.White);
		_label.Text = label;
		_label.Position = new Vector2(48, 60);
		_label.AddThemeFontSizeOverride("font_size", 130);

		bool hasSub = !string.IsNullOrEmpty(sub);
		_sub.Visible = hasSub;
		_sub.Text = sub ?? "";
		_sub.Position = new Vector2(52, 268);
		_sub.AddThemeFontSizeOverride("font_size", 30);

		float slant = Mathf.DegToRad(-6f);
		_label.Rotation = slant;
		_sub.Rotation = slant;

		var img = await GrabRawAsync();
		ApplyRamp(img, TitleRamp, transparentAware: true);
		img = TrimAlpha(img, 6); // crop to glyph bounds so blocks size to real glyph height
		_labelShadow.Visible = true;
		_label.AddThemeColorOverride("font_color", Hex("06263f"));
		return ImageTexture.CreateFromImage(img);
	}

	/// <summary>Crops an RGBA image to its alpha bounds + margin. Manual copy:
	/// Image.Crop's 4.7 signature is awkward and this runs once per bake.</summary>
	private static Image TrimAlpha(Image img, int margin)
	{
		Vector2I size = img.GetSize();
		var used = img.GetUsedRect();
		if (used.Size.X <= 0 || used.Size.Y <= 0) return img;
		int minX = Mathf.Max(0, used.Position.X - margin);
		int minY = Mathf.Max(0, used.Position.Y - margin);
		int maxX = Mathf.Min(size.X - 1, used.Position.X + used.Size.X - 1 + margin);
		int maxY = Mathf.Min(size.Y - 1, used.Position.Y + used.Size.Y - 1 + margin);
		int w = maxX - minX + 1, h = maxY - minY + 1;
		var outImg = Image.CreateEmpty(w, h, false, img.GetFormat());
		outImg.Fill(new Color(0, 0, 0, 0));
		for (int y = 0; y < h; y++)
			for (int x = 0; x < w; x++)
				outImg.SetPixel(x, y, img.GetPixel(minX + x, minY + y));
		return outImg;
	}

	private async Task<ImageTexture> BakeBanner(string label)
	{
		_vp.TransparentBg = false;
		_vp.Size = new Vector2I(1024, 256);
		_faceBg.Texture = ChromeFace(Hex("00e5ff"));
		_bg.Visible = false;

		_labelShadow.Text = label;
		_label.Text = label;
		_label.Position = new Vector2(250, 60);
		_labelShadow.Position = new Vector2(250, 64);
		_label.AddThemeFontSizeOverride("font_size", 104);
		_labelShadow.AddThemeFontSizeOverride("font_size", 104);
		_sub.Visible = false;
		_value.Visible = false;
		_glyph.Visible = false;
		_glyphInner.Visible = false;
		float slant = Mathf.DegToRad(-9f);
		_label.Rotation = slant;
		_labelShadow.Rotation = slant;

		return await GrabAsync();
	}

	private async Task<ImageTexture> BakeNavyLabel(string label)
	{
		_vp.TransparentBg = false;
		_vp.Size = new Vector2I(1024, 512);
		_faceBg.Texture = null;
		_bg.Visible = true;
		_bg.Color = new Color(0.05f, 0.06f, 0.14f);

		_labelShadow.Visible = false;
		_value.Visible = false;
		_glyph.Visible = false;
		_glyphInner.Visible = false;
		_sub.Visible = false;
		_label.Text = label;
		_label.Position = new Vector2(60, 190);
		_label.AddThemeFontSizeOverride("font_size", 92);
		_label.Rotation = 0;
		_sub.Rotation = 0;
		_value.Rotation = 0;

		var tex = await GrabAsync();
		_labelShadow.Visible = true;
		return tex;
	}

	private async Task<ImageTexture> GrabAsync() => ImageTexture.CreateFromImage(await GrabRawAsync());

	private async Task<Image> GrabRawAsync()
	{
		// Two frames so the viewport has definitely rendered the new content.
		await ToSignal(Engine.GetMainLoop(), SceneTree.SignalName.ProcessFrame);
		await ToSignal(Engine.GetMainLoop(), SceneTree.SignalName.ProcessFrame);
		return _vp.GetTexture().GetImage();
	}

	/// <summary>Procedural 1024x140 chrome face: vertical gradient, 16% accent
	/// wash, 18px accent stripe + 3px white highlight, rivets r16 at x=52/972,
	/// 30x30 diamond (45deg, accent fill, dark 4px stroke) at (112,70). §4.</summary>
	private static ImageTexture ChromeFace(Color accent)
	{
		const int W = 1024, H = 140;
		var img = Image.CreateEmpty(W, H, false, Image.Format.Rgba8);
		var rivetA = Hex("8fb2c9");
		var rivetB = Hex("3d5a73");
		var stroke = new Color(0.016f, 0.125f, 0.22f, 0.75f);
		var c52 = new Vector2(52, 70);
		var c972 = new Vector2(972, 70);
		for (int y = 0; y < H; y++)
		{
			float t = (float)y / (H - 1);
			Color baseCol = RampAt(BarRamp, t);
			for (int x = 0; x < W; x++)
			{
				Color c = baseCol.Lerp(accent, 0.16f); // accent wash
				if (x < 18) c = accent;                 // left stripe
				else if (x < 21) c = Colors.White;      // highlight line
				float d = new Vector2(x, y).DistanceTo(c52);
				if (d < 16) c = Rivet(d / 16f, rivetA, rivetB);
				d = new Vector2(x, y).DistanceTo(c972);
				if (d < 16) c = Rivet(d / 16f, rivetA, rivetB);
				int m = Math.Abs(x - 112) + Math.Abs(y - 70); // 45deg diamond
				if (m <= 21) c = m >= 17 ? stroke : accent;
				img.SetPixel(x, y, c);
			}
		}
		return ImageTexture.CreateFromImage(img);
	}

	private static Color Rivet(float t, Color a, Color b) =>
		t < 0.5f ? Colors.White.Lerp(a, t * 2f) : a.Lerp(b, (t - 0.5f) * 2f);

	/// <summary>Right-side glyph geometry: chevron / radio dot / ring / play.</summary>
	private static Vector2[] GlyphPoints(BarGlyph glyph)
	{
		Vector2 c = new(952, 70);
		switch (glyph)
		{
			case BarGlyph.Chevron:
				return new[] { c + new Vector2(-10, -22), c + new Vector2(14, 0), c + new Vector2(-10, 22), c + new Vector2(-2, 0) };
			case BarGlyph.RadioOn:
				return Circle(c, 14);
			case BarGlyph.RadioOff:
				return Circle(c, 14); // ring: inner punch drawn by _glyphInner
			case BarGlyph.Play:
				return new[] { c + new Vector2(-12, -18), c + new Vector2(16, 0), c + new Vector2(-12, 18) };
		}
		return Array.Empty<Vector2>();
	}

	private static Vector2[] Circle(Vector2 c, float r, int segs = 20)
	{
		var pts = new Vector2[segs];
		for (int i = 0; i < segs; i++)
		{
			float a = i / (float)segs * Mathf.Tau;
			pts[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
		}
		return pts;
	}

	private static void ApplyRamp(Image img, (Color, float)[] ramp, bool transparentAware)
	{
		Vector2I size = img.GetSize();
		for (int y = 0; y < size.Y; y++)
		{
			Color rampCol = RampAt(ramp, (float)y / (size.Y - 1));
			for (int x = 0; x < size.X; x++)
			{
				Color c = img.GetPixel(x, y);
				if (transparentAware && c.A < 0.05f) continue;
				c.R *= rampCol.R;
				c.G *= rampCol.G;
				c.B *= rampCol.B;
				img.SetPixel(x, y, c);
			}
		}
	}

	private static Color RampAt((Color Color, float At)[] ramp, float t)
	{
		for (int i = 0; i < ramp.Length - 1; i++)
		{
			if (t <= ramp[i + 1].At || i == ramp.Length - 2)
			{
				float span = Mathf.Max(0.0001f, ramp[i + 1].At - ramp[i].At);
				float f = Mathf.Clamp((t - ramp[i].At) / span, 0f, 1f);
				return ramp[i].Color.Lerp(ramp[i + 1].Color, f);
			}
		}
		return ramp[^1].Color;
	}
}
