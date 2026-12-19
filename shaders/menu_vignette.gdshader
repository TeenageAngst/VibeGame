// Screen vignette mirroring the reference: radial-gradient(ellipse at 50% 42%,
// transparent 52%, rgba(0,0,10,.55) 100%) (§5).
shader_type canvas_item;

void fragment() {
	vec2 p = (SCREEN_UV - vec2(0.5, 0.42)) * vec2(1.7, 1.0);
	float d = length(p);
	float a = smoothstep(0.52, 1.0, d) * 0.55;
	COLOR = vec4(0.0, 0.0, 0.04, a);
}
