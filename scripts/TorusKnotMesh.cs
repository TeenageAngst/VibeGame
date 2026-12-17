using Godot;

/// <summary>
/// Procedural torus-knot tube mesh (p=2, q=3) for the chrome hero shape -
/// Godot ships no torus-knot primitive, so we sweep a circular tube along the
/// knot curve with a rotation-minimizing-ish frame. Vertices are emitted in
/// triangle order for SurfaceTool.
/// </summary>
public static class TorusKnotMesh
{
	public static Mesh Build(float radius = 1.0f, float tube = 0.26f, int segments = 240, int ringSegments = 18)
	{
		var centers = new Vector3[segments];
		var tangents = new Vector3[segments];
		for (int i = 0; i < segments; i++)
		{
			// p=2: the curve closes after two full turns.
			float u = Mathf.Tau * 2f * i / segments;
			centers[i] = KnotPoint(u, radius);
		}
		for (int i = 0; i < segments; i++)
		{
			tangents[i] = (centers[(i + 1) % segments] - centers[(i - 1 + segments) % segments]).Normalized();
		}

		// Per-ring frames: project the previous normal onto the plane
		// perpendicular to the current tangent (approximate RMF).
		var ringPos = new Vector3[segments, ringSegments];
		var ringNrm = new Vector3[segments, ringSegments];
		Vector3 prevNormal = Vector3.Up.Cross(tangents[0]);
		if (prevNormal.LengthSquared() < 0.001f) prevNormal = Vector3.Right.Cross(tangents[0]);
		prevNormal = prevNormal.Normalized();

		for (int i = 0; i < segments; i++)
		{
			Vector3 n = (prevNormal - tangents[i] * prevNormal.Dot(tangents[i]));
			n = n.LengthSquared() < 0.001f ? Vector3.Up.Cross(tangents[i]) : n;
			n = n.Normalized();
			prevNormal = n;
			Vector3 b = tangents[i].Cross(n).Normalized();
			for (int j = 0; j < ringSegments; j++)
			{
				float a = Mathf.Tau * j / ringSegments;
				Vector3 ring = n * Mathf.Cos(a) + b * Mathf.Sin(a);
				ringPos[i, j] = centers[i] + ring * tube;
				ringNrm[i, j] = ring;
			}
		}

		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		for (int i = 0; i < segments; i++)
		{
			int i2 = (i + 1) % segments;
			float uA = i / (float)segments;
			float uB = (i + 1) / (float)segments;
			for (int j = 0; j < ringSegments; j++)
			{
				int j2 = (j + 1) % ringSegments;
				float vA = j / (float)ringSegments;
				float vB = (j + 1) / (float)ringSegments;

				// First triangle of the quad.
				Emit(st, ringPos[i, j], ringNrm[i, j], uA, vA);
				Emit(st, ringPos[i, j2], ringNrm[i, j2], uA, vB);
				Emit(st, ringPos[i2, j2], ringNrm[i2, j2], uB, vB);
				// Second triangle.
				Emit(st, ringPos[i, j], ringNrm[i, j], uA, vA);
				Emit(st, ringPos[i2, j2], ringNrm[i2, j2], uB, vB);
				Emit(st, ringPos[i2, j], ringNrm[i2, j], uB, vA);
			}
		}
		return st.Commit();
	}

	private static void Emit(SurfaceTool st, Vector3 pos, Vector3 nrm, float u, float v)
	{
		st.SetUV(new Vector2(u, v));
		st.SetNormal(nrm);
		st.AddVertex(pos);
	}

	/// <summary>(p=2, q=3) knot point: radius factor 2 + cos(3u/2), height
	/// sin(3u/2) squashed a little for a wider silhouette.</summary>
	private static Vector3 KnotPoint(float u, float r)
	{
		float quOverP = 1.5f * u;
		float cx = (2f + Mathf.Cos(quOverP)) * 0.5f;
		return new Vector3(
			cx * Mathf.Cos(u) * r,
			Mathf.Sin(quOverP) * r * 0.55f,
			cx * Mathf.Sin(u) * r);
	}
}
