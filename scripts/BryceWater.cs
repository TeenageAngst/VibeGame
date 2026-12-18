using Godot;

/// <summary>
/// BRYCE mirror water: the layer's first element. A 40x40 Gerstner-swell
/// plane floats 0.01 above the y=-3.35 checker floor so the checker hides
/// underneath. Three summed Gerstner waves (brief pitches 0.9/1.7/2.6, amps
/// 0.06/0.035/0.02, speeds 1.1/0.8/1.4) displace VERTEX and rebuild the
/// normal analytically, so the fragment fresnel - pow(1-|dot(N,V)|, 3)
/// mixing a deep accent-tinted color with a sky tint, the menu_chrome
/// precedent - shimmers across the crests instead of smearing flat. A 4x4
/// Bayer ordered dither kills Filmic/8-bit banding on the gradients, and an
/// emission floor keeps the tint saturated (review focus #3), never pastel.
///
/// Deliberately OPAQUE: the water then renders in the opaque pass, so it can
/// never blend-order-swap against the transparent halos/gel stack (review
/// focus #2), and its depth write hides the checker exactly as specified.
///
/// One Mesh + one Material for the family (60fps constraint); Tick only
/// pushes uniforms, no per-frame allocations.
/// </summary>
public partial class BryceWater : Node3D
{
	/// <summary>The water's shader material: uniforms accent:Vector3 (sRGB
	/// components passed through as-is, treated as linear source_color per
	/// the CrystalButton precedent) and time:float.</summary>
	public ShaderMaterial WaterMat { get; private set; } = null!;

	public override void _Ready()
	{
		WaterMat = new ShaderMaterial { Shader = new Shader { Code = WaterShaderCode } };
		AddChild(new MeshInstance3D
		{
			Name = "Surface",
			// PlaneMesh lies flat in XZ already (normal +Y) - no rotation
			// needed. 200x200 subdivisions: the shortest wavelength is
			// 2pi/2.6 ~= 2.4 units, so ~8 verts per wavelength keep the
			// crests smooth (80k tris, trivial on a 3070 Ti).
			Mesh = new PlaneMesh
			{
				Size = new Vector2(40f, 40f),
				SubdivideWidth = 200,
				SubdivideDepth = 200,
			},
			MaterialOverride = WaterMat,
		});
		// 0.01 above the y=-3.35 checker floor (same anti-z-fight trick as
		// the mountain bases) and centered on the floor's z=-6: the far edge
		// then lands past the fog end (fully fogged, no visible plane edge)
		// and the near edge sits behind the camera.
		Position = new Vector3(0f, -3.34f, -6f);
	}

	/// <summary>Push the swell clock (seconds). Called every frame from
	/// MenuBryce._Process; uniform write only, no allocations.</summary>
	public void Tick(float t) => WaterMat.SetShaderParameter("time", t);

	/// <summary>Mirror-water shader. Vertex: 3 Gerstner swells displace
	/// VERTEX and rebuild NORMAL from the analytic tangent basis; fragment:
	/// fresnel mirror mix + emission floor + 4x4 Bayer ordered dither.</summary>
	public const string WaterShaderCode = @"
shader_type spatial;
render_mode unshaded, cull_back;

uniform vec3 accent : source_color = vec3(0.77, 0.0, 0.42);
uniform float time = 0.0;

varying vec3 v_normal_w;
varying vec3 v_view_w;

// One Gerstner wave: displaces along its travel direction and accumulates
// the analytic tangent/binormal so NORMAL can be rebuilt (a flat plane
// normal would make the fresnel a constant smear). Steepness q=1 is stable:
// sum(q*k*a) = 0.9*0.06 + 1.7*0.035 + 2.6*0.02 = 0.166 << 1, so crests
// never loop over.
void wave(vec2 dir, float amp, float pitch, float speed, vec2 p,
          inout vec3 tang, inout vec3 bitan, inout vec3 disp)
{
	float f = pitch * dot(dir, p) - speed * time;
	float c = cos(f), s = sin(f);
	float ka = pitch * amp;
	tang  += vec3(-dir.x * dir.x * ka * s,  dir.x * ka * c, -dir.x * dir.y * ka * s);
	bitan += vec3(-dir.x * dir.y * ka * s,  dir.y * ka * c, -dir.y * dir.y * ka * s);
	disp  += vec3(dir.x * amp * c, amp * s, dir.y * amp * c);
}

// 4x4 Bayer ordered dither, screen-space pixel pattern in [0,1): breaks up
// Filmic/8-bit banding on the water gradients. h(a,b) = (2a + 3b) mod 4 is
// the 2x2 Bayer cell; the 4x4 matrix is two interleaved levels of it
// (computed branchlessly so it compiles on every Godot 4 renderer).
float bayer4(vec2 p)
{
	vec2 q = floor(p);
	float x0 = mod(q.x, 2.0), y0 = mod(q.y, 2.0);
	float x1 = mod(floor(q.x * 0.5), 2.0), y1 = mod(floor(q.y * 0.5), 2.0);
	float h0 = mod(2.0 * x0 + 3.0 * y0, 4.0);
	float h1 = mod(2.0 * x1 + 3.0 * y1, 4.0);
	return (4.0 * h0 + h1) / 16.0;
}

void vertex()
{
	vec2 p = VERTEX.xz;
	vec3 tang = vec3(1.0, 0.0, 0.0);
	vec3 bitan = vec3(0.0, 0.0, 1.0);
	vec3 disp = vec3(0.0);
	// Three swells at the brief-specified pitches/amps/speeds; non-parallel
	// directions so they interfere instead of ribbing.
	wave(normalize(vec2(1.0, 0.30)),  0.060, 0.9, 1.1, p, tang, bitan, disp);
	wave(normalize(vec2(-0.70, 1.0)), 0.035, 1.7, 0.8, p, tang, bitan, disp);
	wave(normalize(vec2(0.40, -1.0)), 0.020, 2.6, 1.4, p, tang, bitan, disp);
	// Trough bias: the deepest trough is -(0.06+0.035+0.02) = -0.115; the
	// +0.16 keeps every trough above the y=-3.32 mountain-base rings (and
	// the y=-3.35 checker floor) even at perfect phase alignment, so neither
	// the checker nor cone flanks peek through the swell.
	disp.y += 0.16;
	VERTEX += disp;
	NORMAL = normalize(cross(bitan, tang));

	// World-space normal + camera->fragment vector for the fresnel: same
	// construction as shaders/menu_chrome.gdshader's vertex().
	v_normal_w = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vec4 wp = MODEL_MATRIX * vec4(VERTEX, 1.0);
	v_view_w = wp.xyz - INV_VIEW_MATRIX[3].xyz;
}

void fragment()
{
	vec3 n = normalize(v_normal_w);
	vec3 v = normalize(v_view_w);

	// Mirror fresnel (menu_chrome.gdshader:48-50): steep view = deep water,
	// grazing view = sky reflection. Wave-B polish: a 1.3 rim gain (clamped
	// so the mix never extrapolates past the sky tint) strengthens the rim;
	// the emission floor below is untouched - the >=0.35 saturation intent
	// still governs.
	float fres = min(pow(1.0 - abs(dot(n, v)), 3.0) * 1.3, 1.0);

	vec3 deep = accent * 0.45;
	vec3 sky = mix(vec3(0.62, 0.88, 1.0), accent, 0.35);
	vec3 col = mix(deep, sky, fres);

	// Emission floor (review focus #3): Filmic + 8-bit would crush the deep
	// tint toward washed-out pastel. Lift anything darker than 0.35
	// luminance uniformly (hue-preserving), then clamp so the tint never
	// bleaches past 1.0 white.
	float lum = dot(col, vec3(0.299, 0.587, 0.114));
	col *= max(lum, 0.35) / max(lum, 0.0001);
	col = min(col, vec3(1.0));

	// Ordered dither (FRAGCOORD is Godot's gl_FragCoord): kills gradient
	// banding on the swell.
	float bayer = bayer4(FRAGCOORD.xy);
	col += (bayer - 0.5) * 0.06;

	ALBEDO = max(col, vec3(0.0));
	EMISSION = ALBEDO * 0.12;
}
";
}