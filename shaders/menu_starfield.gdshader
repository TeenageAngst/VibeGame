// §2 sky shader, verbatim math: c = mix(horizon, top, pow(h, 0.75)) where
// h = clamp(normalize(vP).y * 1.6 + 0.28, 0, 1), plus the horizon glow band
// +0.35 * smoothstep(0.035, 0, |y + 0.06|). Drawn on the big sphere that
// encloses the scene; top/horizon are lerped 0.045/frame from C#.
//
// The FOG write is deliberate: it flags the shader CUSTOM_FOG_USED so
// Environment fog (near 14 / far 34) fades the floor and mountains but never
// swallows the sky - the reference keeps its sky sphere unfogged.
shader_type spatial;
render_mode unshaded, cull_disabled;

uniform vec3 top_color : source_color = vec3(0.024, 0.086, 0.29);    // 0x06164a
uniform vec3 horizon_color : source_color = vec3(0.122, 0.714, 1.0); // 0x1fb6ff
uniform float band_strength = 0.35;

varying vec3 v_dir;

void vertex() {
	// Sphere sits at the origin unscaled, so the object-space vertex is the
	// view direction (normalize(vP) in the reference).
	v_dir = normalize(VERTEX);
}

void fragment() {
	float h = clamp(v_dir.y * 1.6 + 0.28, 0.0, 1.0);
	vec3 col = mix(horizon_color, top_color, pow(h, 0.75));

	// Horizon glow band. The reference's smoothstep(0.035, 0, x) has reversed
	// edges (undefined in GLSL); 1 - smoothstep(0, 0.035, x) is the intended
	// equivalent.
	float glow = 1.0 - smoothstep(0.0, 0.035, abs(v_dir.y + 0.06));
	col += vec3(0.7, 0.95, 1.0) * band_strength * glow;

	ALBEDO = col;
	FOG = vec4(0.0); // fog exemption (CUSTOM_FOG_USED)
}