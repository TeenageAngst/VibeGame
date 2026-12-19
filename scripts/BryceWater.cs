using Godot;

/// <summary>
/// BRYCE mirror water: the layer's first element. A 120x40 Gerstner-swell
/// plane floats 0.01 above the y=-3.35 checker floor so the checker hides
/// underneath (the open-air vista pass widened it 40 -> 120 in X so the
/// sea meets the horizon with no side edge anywhere in the frustum).
///
/// Owner complaint round ("Where's the water?"): the first cut's swells
/// (pitches 0.9/1.7/2.6, amps 0.06/0.035/0.02, max slope ~0.17) and its
/// pow(1-|dot(N,V)|,3) fresnel read as pale flat mist at the menu camera -
/// the slope band was sub-perceptual and the fresnel sat at ~0 everywhere
/// the camera looks steeply down (the whole near band). The water now:
///  - carries ~3x the normal slope (amps 0.075/0.050/0.035 at pitches
///    2.2/3.4/5.2 - wavelengths 2.9/1.8/1.2 units, crest-resolvable at the
///    6-14 unit camera distance) with a far-field calm ramp so the fogged
///    horizon stays glassy;
///  - reflects the painted sky: the fragment maps the mirror direction
///    through the ChromeShaderCode env ramp (white horizon band, deep
///    zenith) - a true probe-fed reflection is NOT reachable from a custom
///    shader in Godot 4.7 (MenuBryce's verified finding: refprobe1_texture
///    binds standard programs only), so the ramp stands in for the probe;
///  - keeps a near-field fresnel FLOOR (0.30) so the steep-view band shows
///    the reflection mix instead of washing flat, with the pow term still
///    driving the grazing rim to full sky;
///  - runs a sun glint path (mirror-direction pow around a high-ahead sun)
///    from the near field to the fogged horizon - the strongest "this is
///    water" cue there is.
/// The vertical band stays checker-to-grid legal: troughs -3.29 (above the
/// -3.32 base rings and the -3.35 checker), crests -2.97 (BryceGrids'
/// GridY=-2.88 clears them by 0.09, the raised successor of the old
/// -3.0/-3.065 pairing). A 4x4 Bayer ordered dither kills Filmic/8-bit
/// banding on the gradients, and an emission floor keeps the tint saturated
/// (review focus #3), never pastel.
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
			// needed. 600x200 subdivisions over 120x40: cell 0.2 on both
			// axes, so the shortest wavelength (2pi/5.2 ~= 1.2 units) still
			// gets ~6 verts per wavelength and the crests stay smooth
			// (240k tris, trivial on a 3070 Ti even under the probe's
			// six capture passes).
			Mesh = new PlaneMesh
			{
				Size = new Vector2(120f, 40f),
				SubdivideWidth = 600,
				SubdivideDepth = 200,
			},
			MaterialOverride = WaterMat,
		});
		// 0.01 above the y=-3.35 checker floor (same anti-z-fight trick as
		// the mountain bases) and centered on the floor's z=-6: the far edge
		// then lands past the fog end (fully fogged, no visible plane edge),
		// the near edge sits behind the camera, and the X extent (was 40,
		// now 120) pushes the side edges to x +/-60 - a point that far out
		// only enters the frustum at depth >= ~65 while the plane's deepest
		// point sits at depth ~35, so no side edge can ever be seen.
		Position = new Vector3(0f, -3.34f, -6f);
	}

	/// <summary>Push the swell clock (seconds). Called every frame from
	/// MenuBryce._Process; uniform write only, no allocations.</summary>
	public void Tick(float t) => WaterMat.SetShaderParameter("time", t);

	/// <summary>Mirror-water shader. Vertex: 3 Gerstner swells (3x slope,
	/// far-field calm ramp) displace VERTEX and rebuild NORMAL from the
	/// analytic tangent basis; fragment: painted-env reflection through the
	/// chrome ramp + near-field fresnel floor + sun glint path + emission
	/// floor + 4x4 Bayer ordered dither.</summary>
	public const string WaterShaderCode = @"
shader_type spatial;
render_mode unshaded, cull_back;

uniform vec3 accent : source_color = vec3(0.77, 0.0, 0.42);
uniform float time = 0.0;

varying vec3 v_normal_w;
varying vec3 v_view_w;

// One Gerstner wave: displaces along its travel direction and accumulates
// the analytic tangent/binormal so NORMAL can be rebuilt (a flat plane
// normal would make the fresnel a constant smear). Steepness q=1 stays
// stable: sum(q*k*a) = 2.2*0.075 + 3.4*0.050 + 5.2*0.035 = 0.517 < 1, so
// crests never loop over.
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

// Five-stop vertical env ramp, verbatim BryceShapes.ChromeShaderCode stops:
// #0a2a7a -> #37c8ff (42%) -> #ffffff (52%) -> #123a66 (58%) -> #04102e.
// The water mirrors this painted sky along the mirror direction, so every
// swell carries moving reflected content (the white horizon band sweeping
// the crests) instead of a flat tint - the stand-in for the ReflectionProbe
// a custom shader cannot sample in Godot 4.7 (MenuBryce's verified finding).
vec3 ramp(float t)
{
	if (t < 0.42) return mix(vec3(0.039, 0.165, 0.478), vec3(0.216, 0.784, 1.0), t / 0.42);
	if (t < 0.52) return mix(vec3(0.216, 0.784, 1.0), vec3(1.0), (t - 0.42) / 0.10);
	if (t < 0.58) return mix(vec3(1.0), vec3(0.071, 0.227, 0.400), (t - 0.52) / 0.06);
	return mix(vec3(0.071, 0.227, 0.400), vec3(0.016, 0.063, 0.180), clamp((t - 0.58) / 0.42, 0.0, 1.0));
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
	// Far-field calm: scale every amp down to 50% past the fog onset (fog
	// begins ~14 units out, world z ~ -4 = local z ~ 2; half-amped by world
	// z -20). The fogged far field stays glassy while the camera-visible
	// near/mid band carries the full swell. The analytic normal skips the
	// d(amp)/dz gradient term - it is ~1% of the k*amp terms over the 12-
	// unit ramp, far below the dither floor.
	float calm = 0.5 + 0.5 * smoothstep(-14.0, -2.0, p.y);
	// Three swells, non-parallel directions so they interfere instead of
	// ribbing. Pitches 2.2/3.4/5.2 (wavelengths 2.9/1.8/1.2 units) with
	// amps 0.075/0.050/0.035: max slope ~0.52 (vs the first cut's 0.17) so
	// the normals swing +-26 degrees and the fresnel/glint visibly ride the
	// crests at the 6-14 unit menu camera distance.
	wave(normalize(vec2(1.0, 0.30)),  0.075 * calm, 2.2, 1.1, p, tang, bitan, disp);
	wave(normalize(vec2(-0.70, 1.0)), 0.050 * calm, 3.4, 0.8, p, tang, bitan, disp);
	wave(normalize(vec2(0.40, -1.0)), 0.035 * calm, 5.2, 1.4, p, tang, bitan, disp);
	// Trough bias: the deepest trough is -(0.075+0.050+0.035) = -0.16; the
	// +0.21 keeps every trough at y >= -3.29, above the y=-3.32 mountain-
	// base rings and the y=-3.35 checker floor even at perfect phase
	// alignment, so neither the checker nor cone flanks peek through. The
	// highest crest is -2.97; BryceGrids' GridY=-2.88 clears it by 0.09.
	disp.y += 0.21;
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
	vec3 r = reflect(v, n);

	// Painted-sky reflection: the mirror direction sampled through the env
	// ramp (white horizon band at r.y ~ 0, deep blue away from it), tinted
	// 22% toward the live accent so the sea rides the palette. Near-field
	// reflections land in the deep-blue stops, the grazing rim in the white
	// horizon band - a real near-to-far reflection gradient, not a flat mix.
	vec3 sky = mix(ramp(clamp(r.y * 0.5 + 0.5, 0.0, 1.0)), accent, 0.22);

	// Mirror fresnel with a NEAR-FIELD FLOOR: pow(1-|dot(n,v)|, 3) alone sat
	// at ~0.001 wherever the camera looks steeply down - the entire near
	// band washed to the flat deep tint (the pale-mist complaint). The
	// 0.30 base keeps the reflection mix visible under the steep view; the
	// pow-2 term still drives the grazing rim to full sky.
	float fres = clamp(0.30 + 0.70 * pow(1.0 - abs(dot(n, v)), 2.0), 0.0, 1.0);

	vec3 deep = accent * 0.34;
	vec3 col = mix(deep, sky, fres);

	// Sun glint path: the key light reads high AHEAD-left (the mirror
	// direction off near-field water points forward-up, so a sun behind the
	// camera - the painted env's -0.4/0.65/+0.35 - could never glint here;
	// documented deviation). Tight pow sparkles the wave faces toward
	// white-hot, the wide pow lays a soft sheen band down toward the fogged
	// horizon: the classic 90s Bryce mirror-sea glitter road.
	vec3 sunDir = normalize(vec3(-0.28, 0.30, -1.0));
	float sd = max(dot(r, sunDir), 0.0);
	col += vec3(1.0, 0.97, 0.90) * (pow(sd, 120.0) * 1.5 + pow(sd, 10.0) * 0.10);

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