// Y2K menu backdrop: deep navy vertical gradient with twinkling sparkle points.
// Applied to a large plane behind everything; unshaded, no lights needed.
shader_type spatial;
render_mode unshaded, cull_disabled;

uniform vec3 deep_navy : source_color = vec3(0.01, 0.02, 0.07);
uniform vec3 mid_navy : source_color = vec3(0.06, 0.08, 0.24);
uniform float sparkle_speed = 0.5;
uniform float sparkle_threshold = 0.982;
uniform float cell_scale = 0.9;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

void fragment() {
	float h = clamp((v_world.y + 70.0) / 140.0, 0.0, 1.0);
	vec3 col = mix(deep_navy, mid_navy, h * h);

	vec2 gp = v_world.xy * cell_scale;
	vec2 cell = floor(gp);
	float r = hash21(cell);
	if (r > sparkle_threshold) {
		vec2 f = fract(gp) - 0.5;
		float d = 1.0 - smoothstep(0.02, 0.10, length(f));
		float twinkle = 0.55 + 0.45 * sin(TIME * sparkle_speed * 6.28318 + r * 91.7);
		vec3 tint = mix(vec3(0.75, 0.85, 1.0), vec3(0.9, 1.0, 0.95), fract(r * 17.0));
		col += tint * d * twinkle;
	}

	ALBEDO = col;
}
