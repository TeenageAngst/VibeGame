// Bryce-style checkerboard floor: alternating ice-blue / deep-navy tiles in
// perspective (#e8f4ff / #10233f from the reference demo), fading into the
// palette's horizon color like the reference's fog.
shader_type spatial;
render_mode unshaded, cull_disabled;

uniform vec3 col_light : source_color = vec3(0.91, 0.96, 1.0);
uniform vec3 col_dark : source_color = vec3(0.063, 0.137, 0.247);
uniform vec3 horizon : source_color = vec3(0.122, 0.714, 1.0);
uniform float cell_size = 2.6;
uniform float fade_near = 14.0;
uniform float fade_far = 40.0;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 gp = v_world.xz / cell_size;
	float checker = mod(floor(gp.x) + floor(gp.y), 2.0);
	vec3 col = mix(col_dark, col_light, checker);

	float dist = length(v_world.xz - vec2(0.0, 8.0));
	float fade = 1.0 - smoothstep(fade_near, fade_far, dist);
	col = mix(horizon, col, fade);

	// Slow specular sheen sweeping across the tiles.
	float sheen = smoothstep(0.92, 1.0, sin(v_world.z * 0.06 - TIME * 0.4)) * 0.10;
	col += vec3(0.7, 0.9, 1.0) * sheen * fade;

	ALBEDO = col;
}
