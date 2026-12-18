using System.Collections.Generic;
using Godot;

/// <summary>
/// Shared shape builders, liquid shader and slosh physics for the BRYCE
/// maximalist backdrop layer. The mesh factories and FluidShaderCode are
/// deliberate verbatim copies of MenuDemo.CrystalButton's private
/// equivalents: scripts/MenuDemo.cs is zero-touch for the BRYCE plan
/// (controller ruling), so the pieces are duplicated here instead of being
/// refactored out. Later BRYCE tasks (water, columns, orbs, toroidals)
/// build on these.
/// </summary>
public static class BryceShapes
{
	/// <summary>Liquid-core shader: flowing bands, undulating meniscus that
	/// leans against container acceleration, sparkle streaks. Copy of
	/// MenuDemo.CrystalButton.FluidShader plus one deliberate wave-B
	/// divergence - the 4x4 Bayer ordered dither before the final output
	/// (BRYCE-exclusive: staircase slabs + slosh bowls; MenuDemo's private
	/// original stays untouched) - uniforms accent/time/boost/wobble/tilt/
	/// fillUp, driven per element family with one shared Material.</summary>
	public const string FluidShaderCode = @"
shader_type spatial;
render_mode unshaded, cull_disabled;
uniform vec3 accent : source_color = vec3(0.77, 0.0, 0.42);
uniform float time = 0.0;
uniform float boost = 0.0;   // hover + click energy
uniform vec2 wobble = vec2(0.0); // slosh tilt from movement
uniform float tilt = 0.0;  // surface lean from container acceleration
uniform float fillUp = 1.0; // 1 = pool at UV.y=0 end, 0 = at UV.y=1 end

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p)
{
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x),
	           mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

// 4x4 Bayer ordered dither (branchless, same closed form as BryceWater /
// BryceColumns) - kills Filmic/8-bit banding on the fluid gradients.
float bayer4(vec2 p)
{
	vec2 q = floor(p);
	float x0 = mod(q.x, 2.0), y0 = mod(q.y, 2.0);
	float x1 = mod(floor(q.x * 0.5), 2.0), y1 = mod(floor(q.y * 0.5), 2.0);
	float h0 = mod(2.0 * x0 + 3.0 * y0, 4.0);
	float h1 = mod(2.0 * x1 + 3.0 * y1, 4.0);
	return (4.0 * h0 + h1) / 16.0;
}

void fragment()
{
	// v runs from the pooling end toward the tip.
	float v = mix(1.0 - UV.y, UV.y, fillUp);

	// Undulating surface line that LEANS against container acceleration
	// (tilt), like liquid in a moving cup.
	float surface = 0.74 + sin(UV.x * 9.0 + time * 2.2) * 0.035 + boost * 0.04
		+ tilt * (UV.x - 0.5) * 2.0;
	float above = smoothstep(surface + 0.05, surface - 0.03, v); // 1 below the line

	// Flowing bands shear slightly with the lean.
	vec2 p = vec2(UV.x * 3.0 + wobble.x + tilt * 0.5, v * 3.0 - time * 0.9 + wobble.y);
	float n = noise(p) * 0.65 + noise(p * 2.3 + vec2(time * 0.35, 0.0)) * 0.35;

	vec3 deep = accent * (0.15 + 0.3 * n);
	vec3 bright = accent * (0.7 + boost * 0.5);
	vec3 col = mix(deep, bright, above * (0.5 + 0.5 * n));
	// Sparkle streaks riding the flow (soft pow: hard pow shimmered).
	col += accent * pow(noise(p * 4.0 + vec2(0.0, -time * 1.6)), 4.0) * 0.4 * above;

	// Ordered dither before the final output (ruled fix, wave B): the
	// BRYCE-exclusive copies of this shader (staircase slabs, slosh bowls)
	// both get the dither for free; MenuDemo's private original is untouched.
	col += (bayer4(FRAGCOORD.xy) - 0.5) * 0.06;

	ALBEDO = col;
	// Filled region reads as opaque liquid; above the meniscus the fluid mesh
	// stays glassy so the cap shows through to the background.
	ALPHA = mix(0.25, 0.98, above);
	EMISSION = col * (0.03 + above * (0.2 + boost * 0.35));
}
";

	/// <summary>Flat-shaded hex prism with a pyramidal tip, centered on the
	/// origin. radius = hex circumradius, height = total height. Verbatim copy
	/// of MenuDemo.CrystalButton.BuildQuartzMesh: per-face vertices +
	/// GenerateNormals for the faceted cut-gem read, object-space UVs with v
	/// running base -> tip so the fluid shader maps to the crystal's height.</summary>
	public static ArrayMesh QuartzMesh(float radius, float height)
	{
		float bodyTop = height * 0.32f;   // tip starts here
		float bodyBot = -height * 0.5f;
		var tris = new List<Vector3>();
		for (int i = 0; i < 6; i++)
		{
			float a0 = i * Mathf.Pi / 3f, a1 = (i + 1) * Mathf.Pi / 3f;
			var b0 = new Vector3(Mathf.Cos(a0) * radius, bodyBot, Mathf.Sin(a0) * radius);
			var b1 = new Vector3(Mathf.Cos(a1) * radius, bodyBot, Mathf.Sin(a1) * radius);
			var t0 = new Vector3(Mathf.Cos(a0) * radius, bodyTop, Mathf.Sin(a0) * radius);
			var t1 = new Vector3(Mathf.Cos(a1) * radius, bodyTop, Mathf.Sin(a1) * radius);
			tris.Add(b0); tris.Add(b1); tris.Add(t1);
			tris.Add(b0); tris.Add(t1); tris.Add(t0);
		}
		// Tip: hex fan to the apex. Base: hex fan (reversed winding).
		var apex = new Vector3(0f, height * 0.5f, 0f);
		for (int i = 0; i < 6; i++)
		{
			float a0 = i * Mathf.Pi / 3f, a1 = (i + 1) * Mathf.Pi / 3f;
			tris.Add(new Vector3(Mathf.Cos(a0) * radius, bodyTop, Mathf.Sin(a0) * radius));
			tris.Add(new Vector3(Mathf.Cos(a1) * radius, bodyTop, Mathf.Sin(a1) * radius));
			tris.Add(apex);
			tris.Add(new Vector3(Mathf.Cos(a1) * radius, bodyBot, Mathf.Sin(a1) * radius));
			tris.Add(new Vector3(Mathf.Cos(a0) * radius, bodyBot, Mathf.Sin(a0) * radius));
			tris.Add(new Vector3(0f, bodyBot, 0f));
		}
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		foreach (var v in tris)
		{
			// Object-space UVs: v runs bottom->top so the fluid shader's
			// vertical flow/meniscus maps to the crystal's height.
			st.SetUV(new Vector2(
				(v.X / radius + 1f) * 0.5f,
				(v.Y / height + 0.5f)));
			st.AddVertex(v);
		}
		st.GenerateNormals(); // flat: every face has its own vertices
		return st.Commit();
	}

	/// <summary>Flat-shaded hex cone: hexagonal base fan + side fan to the
	/// apex, tip UP, centered on the origin. radius = base circumradius.
	/// Verbatim copy of MenuDemo.CrystalButton.BuildConeMesh.</summary>
	public static ArrayMesh ConeMesh(float radius, float height)
	{
		float yBase = -height * 0.5f;
		var apex = new Vector3(0f, height * 0.5f, 0f);
		var tris = new List<Vector3>();
		for (int i = 0; i < 6; i++)
		{
			float a0 = i * Mathf.Pi / 3f, a1 = (i + 1) * Mathf.Pi / 3f;
			var b0 = new Vector3(Mathf.Cos(a0) * radius, yBase, Mathf.Sin(a0) * radius);
			var b1 = new Vector3(Mathf.Cos(a1) * radius, yBase, Mathf.Sin(a1) * radius);
			// Side: base -> apex (CCW seen from outside).
			tris.Add(b0); tris.Add(apex); tris.Add(b1);
			// Base cap: reversed winding, faces down.
			tris.Add(b1); tris.Add(new Vector3(0f, yBase, 0f)); tris.Add(b0);
		}
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		foreach (var v in tris)
		{
			// Object-space UVs: v runs base->tip so the fluid's flow and
			// meniscus map to the cone's height.
			st.SetUV(new Vector2(
				(v.X / radius + 1f) * 0.5f,
				(v.Y / height + 0.5f)));
			st.AddVertex(v);
		}
		st.GenerateNormals(); // flat: every face has its own vertices
		return st.Commit();
	}

	/// <summary>Maps a screen position to the world point where the camera
	/// ray through it crosses the z=2.2 plane - the plane the crystal footer
	/// row sits on, so BRYCE elements anchored this way never sort-jitter
	/// against the menu bars. Same ray construction as MenuDemo.Raycast.</summary>
	public static Vector3 UnprojectToZ22(Camera3D cam, Vector2 screen)
	{
		var from = cam.ProjectRayOrigin(screen);
		var dir = cam.ProjectRayNormal(screen);
		// Degenerate guard: a camera exactly parallel to the plane has no
		// crossing; park the point 10 units ahead instead of dividing by ~0.
		if (Mathf.IsZeroApprox(dir.Z)) return from + dir * 10f;
		float t = (2.2f - from.Z) / dir.Z;
		return from + dir * t;
	}

	/// <summary>Spring-damper slosh integrator for the liquid surface: the
	/// surface leans against container acceleration, so bob, hover-lift and
	/// clicks all slosh it. Verbatim port of MenuDemo.CrystalButton's tilt
	/// physics (spring 26, damper 5.5, tilt clamp +/-0.35). Seed with the
	/// element's starting y so the first Step doesn't spike.</summary>
	public sealed class SloshSim
	{
		private float _prevY;
		private float _prevVel;
		private float _tilt;
		private float _tiltVel;

		public SloshSim(float initialY)
		{
			_prevY = initialY;
		}

		/// <summary>Current surface lean, clamped to [-0.35, 0.35].</summary>
		public float Tilt => _tilt;

		/// <summary>Feed the container's current world y; dt is clamped to
		/// 0.05 internally so hitches don't explode the integrator.</summary>
		public void Step(float y, float dt)
		{
			dt = Mathf.Min(dt, 0.05f);
			float vel = (y - _prevY) / dt;
			float acc = (vel - _prevVel) / dt;
			_prevY = y;
			_prevVel = vel;
			float target = Mathf.Clamp(-acc * 0.02f, -0.3f, 0.3f);
			_tiltVel += (target - _tilt) * 26f * dt - _tiltVel * 5.5f * dt;
			_tilt = Mathf.Clamp(_tilt + _tiltVel * dt, -0.35f, 0.35f);
		}
	}
}