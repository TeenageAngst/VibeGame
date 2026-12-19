// §5 wireMat: accent-colored wireframe at opacity 0.5. Godot 4.7 exposes
// wireframe as a shader render_mode (BaseMaterial3D has no wireframe
// property), so wire decor (newgame shell, load ring, about sphere) uses
// this material; the accent color is retinted per palette from C#.
shader_type spatial;
render_mode wireframe, unshaded;

uniform vec3 wire_color : source_color = vec3(0.0, 0.898, 1.0);
uniform float wire_alpha : hint_range(0.0, 1.0) = 0.5;

void fragment() {
	ALBEDO = wire_color;
	ALPHA = wire_alpha;
	FOG = vec4(0.0); // keep the wireframe crisp against depth fog
}