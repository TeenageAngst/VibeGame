// Wave-B integration notes (staging handoff, resolved): parented to
// MenuBryce's LayerRoot at the origin, exactly like the ornaments - the
// field rings the origin at radius ~3.6..5.4 with base y 0.9..3.1 plus
// ~0.2..0.45 drift, so solids occupy y ~0.45..3.55: they crown the menu,
// never cover it. Wiring lives in MenuBryce._Ready/_Process (Accent pushed
// every frame; the setter's RetintEpsilon guard makes retints happen only on
// meaningful palette changes). Uniform name: the iridescent shader declares
// accent_tint : source_color (vec3, sRGB components passed as-is per the
// pass-as-is ruling). Rotation is the spec'd componentwise axis*(t*speed)
// Euler form; if the tumbling ever reads wrong the exact form is
// `node.Basis = new Basis(axis, angle)`.

using Godot;

/// <summary>
/// BRYCE wave-A revolving prism/pyramid field: ~14 floating solids -
/// triangular prisms (PrismMesh, MenuDemo core precedent) and 4-sided
/// pyramids (RadialSegments=4 CylinderMesh cone, MenuDecor precedent) -
/// tumbling slowly on individual axes while drifting on lazy Lissajous
/// paths around the scene's upper volume (ring radius ~3.6..5.4, y
/// ~0.45..3.55: crowns the menu without covering it).
///
/// MATERIALS (shared, three families): chrome white - opaque SHADED mirror
/// (Metallic 1 / satin Roughness 0.25; was unshaded flat
/// near-white, whose camera-facing faces read as hard-edged white cards in
/// captures), so the opaque pass can never blend-order-swap; accent gel - three shared hue-shifted variants
/// (h, h+0.13, h+0.26, the orb hue step) at unshaded alpha 0.9 with depth
/// write OFF (sort-lock, MenuWorld.cs:323 pattern), retinted from the
/// Accent setter ONLY when the value changes meaningfully; and one
/// iridescent ShaderMaterial - fresnel rim (menu_chrome exponent) plus a
/// cosine hue ring driven by view angle, pulled partway toward the live
/// accent tint. ~1/3 of the field carries the accent (i % 3 == 2).
///
/// Perf (60fps constraint): two shared meshes + per-instance scale set once,
/// all Lissajous/spin parameters precomputed in _Ready, Tick writes struct
/// transforms only - zero per-frame heap allocations.
/// </summary>
public partial class BrycePrisms : Node3D
{
	private const int Count = 14;
	private const int AccentVariants = 3;

	// Field layout: ring radius 3.6..5.4 around the origin, base y 0.9..3.1.
	private const float RingRadiusMin = 3.6f;
	private const float RingRadiusSpan = 1.8f;
	private const float BaseYMin = 0.9f;
	private const float BaseYSpan = 2.2f;

	// Lissajous drift: per-axis amplitude (x/z 0.6..1.5, y 0.2..0.45) and
	// slow per-axis frequencies (~0.10..0.35 rad/s), phases full-ring.
	private const float AmpXZMin = 0.6f;
	private const float AmpXZSpan = 0.9f;
	private const float AmpYMin = 0.2f;
	private const float AmpYSpan = 0.25f;
	private const float FreqXMin = 0.12f;
	private const float FreqXSpan = 0.16f;
	private const float FreqYMin = 0.15f;
	private const float FreqYSpan = 0.2f;
	private const float FreqZMin = 0.1f;
	private const float FreqZSpan = 0.15f;

	// Tumble: 0.15..0.55 rad/s, sign alternating by index; per-instance
	// scale 0.6..1.15 over the two shared meshes.
	private const float RotSpeedMin = 0.15f;
	private const float RotSpeedSpan = 0.4f;
	private const float ScaleMin = 0.6f;
	private const float ScaleSpan = 0.55f;

	// Accent gel: orb hue step and alpha (BryceOrnaments verbatim); the
	// retint epsilon is the summed |drgb| below which a setter write is a
	// no-op (MenuBryce pushes the same accent every frame).
	private const float AccentHueStep = 0.13f;
	private const float GelAlpha = 0.9f;
	private const float RetintEpsilon = 0.004f;

	private Color _accent;

	/// <summary>Live accent. Setting it re-tints the three accent-gel
	/// variants (one HSV decomposition + FromHsv writes, struct-only) and the
	/// iridescent accent_tint uniform - but ONLY when the value changes
	/// meaningfully (RetintEpsilon guard), so the every-frame push from
	/// MenuBryce._Process costs a compare, never a retint.</summary>
	public Color Accent
	{
		get => _accent;
		set
		{
			if (Mathf.Abs(value.R - _tintedAs.R) + Mathf.Abs(value.G - _tintedAs.G)
				+ Mathf.Abs(value.B - _tintedAs.B) < RetintEpsilon) return;
			_tintedAs = value;
			_accent = value;
			RetintAccent();
		}
	}

	// Shared geometry: one prism + one pyramid for the whole field; size
	// variety comes from per-instance scale (set once in _Ready).
	private Mesh _prismMesh = null!;
	private Mesh _pyramidMesh = null!;

	// Shared materials: chrome white + the three accent-gel variants + the
	// iridescent shader material.
	private StandardMaterial3D _chromeMat = null!;

	// White-card artifact fix (final review): the chrome-white family used to
	// be UNshaded flat near-white, so every camera-facing triangle/quad face
	// presented as a hard-edged white CARD (bryce-09-meta mid-right, bryce-06-
	// swarm mid-frame - opaque solids occluding the toroidal ring behind).
	// Two guards now: the family is shaded mirror chrome (below), so the
	// solids read as metal at every distance, and Tick shrinks any solid
	// approaching the camera to nothing inside [NearFadeIn, NearFadeOut] -
	// the field reaches z +6.9 against a camera at z 7.7-9.4, so without the
	// shrink a solid could still fill the screen up close. Camera cached once
	// in _Ready (MenuBryce._cam pattern); distances are struct math.
	private const float NearFadeIn = 2.0f;   // scale 0 at/below this camera distance
	private const float NearFadeOut = 4.5f;  // full scale at/above this distance
	private Camera3D? _cam;
	private readonly Vector3[] _baseScale = new Vector3[Count];
	private readonly StandardMaterial3D[] _accentMats = new StandardMaterial3D[AccentVariants];
	private ShaderMaterial _iridMat = null!;

	// Per-solid state, all precomputed in _Ready from a seeded RNG so the
	// layout is deterministic across runs (MenuWorld star-field pattern).
	private readonly MeshInstance3D[] _solids = new MeshInstance3D[Count];
	private readonly Vector3[] _center = new Vector3[Count];
	private readonly Vector3[] _amp = new Vector3[Count];
	private readonly Vector3[] _freq = new Vector3[Count];
	private readonly Vector3[] _phase = new Vector3[Count];
	private readonly Vector3[] _rotAxis = new Vector3[Count];
	private readonly float[] _rotSpeed = new float[Count];

	// Sentinel so the first Accent push always retints (see RetintEpsilon).
	private Color _tintedAs = new(-1f, -1f, -1f, -1f);

	public override void _Ready()
	{
		// ---- Shared geometry -------------------------------------------------
		_prismMesh = new PrismMesh { Size = new Vector3(0.5f, 0.85f, 0.5f) };
		_pyramidMesh = new CylinderMesh { TopRadius = 0f, BottomRadius = 0.4f, Height = 0.9f, RadialSegments = 4 };

		// ---- Shared materials ------------------------------------------------
		// Chrome white: OPAQUE shaded mirror (Metallic 1, the BryceMeta
		// recipe) whose engine IBL samples MenuBryce's live ReflectionProbe.
		// Was unshaded flat near-white, which read as a hard-edged white card
		// on every camera-facing face (the capture artifact); shaded metal
		// reflects the probe cubemap instead, so the same solids read as
		// chrome. Roughness 0.25 (satin, not the balls' mirror-sharp 0.06):
		// a FLAT face has one normal, so a sharp mirror on it reproduces one
		// environment band verbatim - the dark sea horizon band came back as
		// a flat DARK card face (bryce-06-swarm mid-frame). The wider lobe
		// mixes that band with the neighbouring sky/water and keeps every
		// facet a mid tone; curved chrome families keep 0.06. Still opaque -
		// the opaque pass can't blend-order-swap (the original sort-safety
		// reason stands, only the shading mode changed).
		_chromeMat = new StandardMaterial3D
		{
			Metallic = 1.0f,
			Roughness = 0.25f,
			AlbedoColor = new Color(0.85f, 0.92f, 1.0f),
		};

		// Near-camera fade reference: the scene camera, cached once (same
		// pattern as MenuBryce._cam - MenuWorld adds it before this node
		// enters the tree). Null-safe in Tick just in case.
		_cam = GetViewport().GetCamera3D();
		// Accent gel: three shared hue-shifted variants, unshaded alpha 0.9
		// with depth write OFF (sort-lock). Placeholder scene-cyan until the
		// first Accent push retints them.
		for (int k = 0; k < AccentVariants; k++)
		{
			_accentMats[k] = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
				AlbedoColor = new Color(0f, 0.898f, 1f, GelAlpha),
			};
		}
		// Iridescent: inline fresnel + view-angle hue ring (see below), opaque.
		_iridMat = new ShaderMaterial { Shader = new Shader { Code = IridShaderCode } };

		// ---- Solids ----------------------------------------------------------
		var rng = new RandomNumberGenerator { Seed = 20261218 };
		for (int i = 0; i < Count; i++)
		{
			// Lazy Lissajous parameters: ring base + per-axis drift.
			float ringR = RingRadiusMin + rng.Randf() * RingRadiusSpan;
			float a = i * Mathf.Tau / Count + (rng.Randf() - 0.5f) * 0.5f;
			_center[i] = new Vector3(Mathf.Cos(a) * ringR, BaseYMin + rng.Randf() * BaseYSpan, Mathf.Sin(a) * ringR);
			_amp[i] = new Vector3(
				AmpXZMin + rng.Randf() * AmpXZSpan,
				AmpYMin + rng.Randf() * AmpYSpan,
				AmpXZMin + rng.Randf() * AmpXZSpan);
			_freq[i] = new Vector3(
				FreqXMin + rng.Randf() * FreqXSpan,
				FreqYMin + rng.Randf() * FreqYSpan,
				FreqZMin + rng.Randf() * FreqZSpan);
			_phase[i] = new Vector3(rng.Randf() * Mathf.Tau, rng.Randf() * Mathf.Tau, rng.Randf() * Mathf.Tau);

			// Tumble axis: random unit direction (degenerate-zero guard),
			// speed 0.15..0.55 rad/s with alternating sign.
			var axis = new Vector3(rng.Randf() * 2f - 1f, rng.Randf() * 2f - 1f, rng.Randf() * 2f - 1f);
			_rotAxis[i] = axis.Length() < 0.01f ? Vector3.Up : axis.Normalized();
			_rotSpeed[i] = (RotSpeedMin + rng.Randf() * RotSpeedSpan) * (i % 2 == 0 ? 1f : -1f);

			// Solid: alternating pyramid/prism over the two shared meshes,
			// scale set once (stored in _baseScale for the near-camera
			// shrink in Tick); material family i%3 (accent every third).
			var solid = new MeshInstance3D
			{
				Name = $"Solid{i}",
				Mesh = i % 2 == 0 ? _pyramidMesh : _prismMesh,
				MaterialOverride = i % 3 == 0 ? _chromeMat
					: i % 3 == 1 ? _iridMat
					: _accentMats[(i / 3) % AccentVariants],
				Scale = new Vector3(
					ScaleMin + rng.Randf() * ScaleSpan,
					ScaleMin + rng.Randf() * ScaleSpan,
					ScaleMin + rng.Randf() * ScaleSpan),
			};
			_baseScale[i] = solid.Scale;
			_solids[i] = solid;
			AddChild(solid);
		}

		// Accent set before _Ready passes the guard but finds no materials;
		// apply it now (sentinel _tintedAs.R == -1 means "never set").
		if (_tintedAs.R >= 0f) RetintAccent();
	}

	/// <summary>Advance the field: per-solid Lissajous drift around the base
	/// center + componentwise axis*(t*speed) tumble (spec form; see the
	/// integration notes for the exact axis-angle alternative). Called every
	/// frame from MenuBryce._Process while Enabled; struct transform writes
	/// only, no per-frame allocations.</summary>
	public void Tick(float t)
	{
		// Camera position read once per frame (struct property, no alloc);
		// when the camera is missing the shrink is skipped and every solid
		// keeps its _Ready scale.
		bool haveCam = _cam != null;
		Vector3 camPos = haveCam ? _cam!.GlobalPosition : Vector3.Zero;

		for (int i = 0; i < Count; i++)
		{
			Vector3 c = _center[i], amp = _amp[i], f = _freq[i], p = _phase[i];
			// Menu keep-out (owner rule): the Lissajous field reaches z +6,
			// so solids drifting through the bars'/footer's screen column in
			// front of those planes are pushed behind them. Struct math.
			Vector3 world = BryceShapes.MenuKeepOut(new Vector3(
				c.X + amp.X * Mathf.Sin(t * f.X + p.X),
				c.Y + amp.Y * Mathf.Sin(t * f.Y + p.Y),
				c.Z + amp.Z * Mathf.Cos(t * f.Z + p.Z)));
			_solids[i].GlobalPosition = world;

			Vector3 ax = _rotAxis[i];
			float ang = _rotSpeed[i] * t;
			_solids[i].Rotation = new Vector3(ax.X * ang, ax.Y * ang, ax.Z * ang);

			// Near-camera shrink (white-card artifact fix): the ring + drift
			// sweep solids to z +6.9 against a camera at z 7.7-9.4, so a
			// solid can pass within ~1 unit and fill the screen. Scale rides
			// a smooth ramp to zero inside [NearFadeIn, NearFadeOut] - the
			// shrink outpaces the perspective growth, so angular size never
			// balloons; far-field solids (the whole rest of the ring) keep
			// their full scale. Struct multiply, no allocations.
			if (haveCam)
			{
				float d = world.DistanceTo(camPos);
				float k = Mathf.Clamp((d - NearFadeIn) / (NearFadeOut - NearFadeIn), 0f, 1f);
				_solids[i].Scale = _baseScale[i] * k;
			}
		}
	}

	/// <summary>Re-tint the accent-gel variants (one HSV decomposition, then
	/// FromHsv per variant at h/h+0.13/h+0.26 - the orb hue step) and push
	/// accent_tint into the iridescent shader. Struct writes + one uniform
	/// push; called only from the Accent setter on meaningful change.</summary>
	private void RetintAccent()
	{
		if (_accentMats[0] == null) return; // setter before _Ready

		Accent.ToHsv(out float h, out float s, out float v);
		for (int k = 0; k < AccentVariants; k++)
		{
			Color shifted = Color.FromHsv(Mathf.PosMod(h + k * AccentHueStep, 1f), s, v);
			_accentMats[k].AlbedoColor = new Color(shifted.R, shifted.G, shifted.B, GelAlpha);
		}
		_iridMat.SetShaderParameter("accent_tint", new Vector3(Accent.R, Accent.G, Accent.B));
	}

	/// <summary>Iridescent shader. Vertex: world-space normal + view vector
	/// (INV_VIEW_MATRIX[3] camera position, menu_chrome verbatim). Fragment:
	/// fresnel rim at the chrome shader's exponent, a cosine-palette hue ring
	/// (IQ construction - a full hue loop from one scalar, no HSV conversion)
	/// driven by that fresnel term so the hue shifts with view angle, mixed
	/// partway toward the screen palette accent, plus a soft rim lift.
	/// Opaque - no ALPHA write, no blend-order exposure.</summary>
	public const string IridShaderCode = @"
shader_type spatial;
render_mode unshaded, cull_back;

uniform vec3 accent_tint : source_color = vec3(0.0, 0.898, 1.0);

varying vec3 v_normal_w;
varying vec3 v_view_w;

void vertex()
{
	v_normal_w = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vec4 wp = MODEL_MATRIX * vec4(VERTEX, 1.0);
	v_view_w = wp.xyz - INV_VIEW_MATRIX[3].xyz;
}

vec3 hueRing(float t)
{
	return 0.5 + 0.5 * cos(6.2831853 * (t + vec3(0.0, 0.33, 0.67)));
}

void fragment()
{
	vec3 n = normalize(v_normal_w);
	vec3 v = normalize(v_view_w);

	// Fresnel term, menu_chrome exponent.
	float fres = pow(1.0 - abs(dot(n, v)), 3.0);

	// Hue ring by view angle, pulled toward the palette accent; soft rim lift.
	vec3 col = hueRing(fres * 0.9 + 0.05);
	col = mix(col, accent_tint, 0.35);
	col += vec3(0.9, 0.95, 1.0) * fres * 0.3;

	ALBEDO = col;
}
";
}
