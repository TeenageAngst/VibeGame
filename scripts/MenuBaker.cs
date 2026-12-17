using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>Baked face styles: plain navy label (grid tiles), chrome bar
/// (menu bars), chrome-gradient title, chrome banner (PRESS START).</summary>
public enum FaceStyle { NavyLabel, BarLabel, ChromeTitle, ChromeBanner }

/// <summary>
/// Bakes menu face textures by rendering a small 2D SubViewport and grabbing
/// the image, then post-processes pixels: bar/banner faces get the reference
/// demo's brushed-chrome gradient ramp + scanlines, the title gets its CSS
/// chrome-text gradient. Results are cached by style+label+sub.
/// </summary>
public partial class MenuBaker : Node
{
	private static readonly Dictionary<string, ImageTexture> Cache = new();

	// Brushed chrome ramp for bar/banner faces (reference label texture stops).
	private static readonly Color[] BarStops =
	{
		new(1f, 1f, 1f), new(0.765f, 0.851f, 0.910f), new(0.427f, 0.541f, 0.639f),
		new(0.933f, 0.976f, 1f), new(0.576f, 0.706f, 0.792f), new(0.902f, 0.961f, 1f),
	};

	// Chrome-text gradient for the title (reference CSS background-clip stops).
	private static readonly Color[] TitleStops =
	{
		new(1f, 1f, 1f), new(0.851f, 0.953f, 1f), new(0.373f, 0.529f, 0.639f),
		new(0.918f, 0.976f, 1f), new(0.498f, 0.714f, 0.851f), new(1f, 1f, 1f),
	};

	private readonly SubViewport _vp = new();
	private readonly ColorRect _bg = new();
	private readonly ColorRect _accentBar = new();
	private readonly Polygon2D _diamond = new();
	private readonly CenterContainer _center = new();
	private readonly HBoxContainer _row = new();
	private readonly VBoxContainer _text = new();
	private readonly Label _label = new();
	private readonly Label _sub = new();

	public MenuBaker()
	{
		_vp.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;

		_vp.AddChild(_bg);
		_accentBar.Size = new Vector2(1024, 8);
		_accentBar.Color = new Color(0.30f, 1.00f, 0.55f);
		_vp.AddChild(_accentBar);

		_diamond.Polygon = new Vector2[] { new(14, 0), new(28, 14), new(14, 28), new(0, 14) };
		_diamond.Color = new Color(0.85f, 0.92f, 1f);
		_vp.AddChild(_diamond);

		_vp.AddChild(_center);
		_center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		_center.AddChild(_row);
		_row.AddChild(_text);
		_text.AddChild(_label);
		_text.AddChild(_sub);
		_label.AddThemeColorOverride("font_color", Colors.White);
		_sub.AddThemeColorOverride("font_color", new Color(0.6f, 0.9f, 1f));
		_sub.AddThemeFontSizeOverride("font_size", 40);

		AddChild(_vp);
	}

	public async Task<ImageTexture> BakeAsync(string label, FaceStyle style = FaceStyle.NavyLabel, string? sub = null, bool iconLeft = false)
	{
		string key = $"{style}|{label}|{sub ?? ""}|{iconLeft}";
		if (Cache.TryGetValue(key, out var cached))
			return cached;

		Vector2I size = style switch
		{
			FaceStyle.NavyLabel => new(1024, 512),
			FaceStyle.BarLabel => new(1024, 256),
			FaceStyle.ChromeTitle => new(1024, 320),
			FaceStyle.ChromeBanner => new(1024, 256),
			_ => new(1024, 512),
		};
		_vp.Size = size;
		_vp.TransparentBg = style == FaceStyle.ChromeTitle;

		_bg.Color = style switch
		{
			FaceStyle.NavyLabel => new Color(0.05f, 0.06f, 0.14f),
			FaceStyle.BarLabel => new Color(0.62f, 0.70f, 0.78f),
			FaceStyle.ChromeTitle => new Color(0, 0, 0, 0),
			FaceStyle.ChromeBanner => new Color(0.78f, 0.85f, 0.92f),
			_ => new Color(0.05f, 0.06f, 0.14f),
		};

		_accentBar.Visible = style == FaceStyle.NavyLabel;
		_accentBar.Position = new Vector2(0, size.Y - 8);

		bool hasSub = !string.IsNullOrEmpty(sub) && style is FaceStyle.BarLabel or FaceStyle.ChromeTitle;
		_sub.Visible = hasSub;
		_sub.Text = sub ?? "";

		_diamond.Visible = style is FaceStyle.BarLabel or FaceStyle.ChromeBanner;
		_diamond.Position = new Vector2(48, size.Y / 2f - 14);

		_label.Text = label;
		_label.AddThemeFontSizeOverride("font_size", style switch
		{
			FaceStyle.NavyLabel => 92,
			FaceStyle.BarLabel => 78,
			FaceStyle.ChromeTitle => 150,
			FaceStyle.ChromeBanner => 104,
			_ => 92,
		});
		_label.AddThemeColorOverride("font_color",
			style is FaceStyle.BarLabel or FaceStyle.ChromeBanner
				? new Color(0.07f, 0.14f, 0.25f) // dark engraved text on chrome
				: Colors.White);

		// Italic slant like the reference's chrome type (CanvasItem.Rotation, radians).
		bool italic = style is FaceStyle.BarLabel or FaceStyle.ChromeTitle or FaceStyle.ChromeBanner;
		float slant = italic ? Mathf.DegToRad(-9f) : 0f;
		_label.Rotation = slant;
		_sub.Rotation = slant;

		_center.OffsetLeft = iconLeft ? 280 : 0;

		// Two frames so the viewport has definitely rendered the new content.
		await ToSignal(Engine.GetMainLoop(), SceneTree.SignalName.ProcessFrame);
		await ToSignal(Engine.GetMainLoop(), SceneTree.SignalName.ProcessFrame);

		var img = _vp.GetTexture().GetImage();
		var tex = ImageTexture.CreateFromImage(PostProcess(img, style));
		Cache[key] = tex;
		return tex;
	}

	/// <summary>Applies the chrome ramp + scanlines to opaque pixels. The
	/// title pass skips transparent pixels so the gradient only tints glyphs.</summary>
	private static Image PostProcess(Image img, FaceStyle style)
	{
		if (style == FaceStyle.NavyLabel)
			return img;

		Vector2I size = img.GetSize();
		Color[] stops = style == FaceStyle.ChromeTitle ? TitleStops : BarStops;
		for (int y = 0; y < size.Y; y++)
		{
			float t = (float)y / (size.Y - 1);
			Color ramp = Ramp(stops, t);
			float scan = y % 3 == 0 ? 0.86f : 1.0f;
			for (int x = 0; x < size.X; x++)
			{
				Color c = img.GetPixel(x, y);
				if (c.A < 0.05f)
					continue;
				// Tint RGB only - scanlines must not punch alpha holes.
				c.R *= ramp.R * scan;
				c.G *= ramp.G * scan;
				c.B *= ramp.B * scan;
				img.SetPixel(x, y, c);
			}
		}
		return img;
	}

	private static Color Ramp(Color[] stops, float t)
	{
		float f = t * (stops.Length - 1);
		int i = Mathf.Min((int)f, stops.Length - 2);
		return stops[i].Lerp(stops[i + 1], f - i);
	}
}
