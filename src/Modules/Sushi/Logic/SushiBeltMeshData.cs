using System;
using System.Collections.Generic;
using PlateUpQoL.Sushi.Geometry;

namespace PlateUpQoL.Sushi.Logic;

/// <summary>3D point / vector of the pure mesh data (x, y = up, z), no Unity type.</summary>
public readonly struct SushiVec3
{
	public readonly float X;

	public readonly float Y;

	public readonly float Z;

	public SushiVec3(float x, float y, float z)
	{
		X = x;
		Y = y;
		Z = z;
	}

	public float Length => (float)Math.Sqrt(X * X + Y * Y + Z * Z);

	public override string ToString() => X.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "," + Y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "," + Z.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Procedural belt mesh (design §4.4 "寿司轨道 程序化", models-pipeline.md (a)): a cross-section swept along every lane piece —
/// body block (speed colour), two side rails (speed colour) and the belt surface between them (dark belt material). Lane width
/// 0.5, top of the rails <see cref="RailTop" /> (table height, so food sits like on a counter). Pure data: positions, normals and
/// two triangle lists (sub-mesh 0 = body / rails, sub-mesh 1 = belt surface); the game turns it into a UnityEngine.Mesh.
/// </summary>
public sealed class SushiBeltMeshData
{
	public const float HalfWidth = 0.25f;

	public const float RailWidth = 0.05f;

	public const float RailTop = 0.76f;

	public const float BeltTop = 0.705f;

	/// <summary>Height where a carrier's food rests (a little above the belt surface).</summary>
	public const float FoodHeight = 0.72f;

	/// <summary>Sweep steps of a quarter turn (straights need one).</summary>
	public const int TurnSteps = 6;

	public readonly List<SushiVec3> Positions = new List<SushiVec3>();

	public readonly List<SushiVec3> Normals = new List<SushiVec3>();

	/// <summary>Sub-mesh 0: body and rails (speed colour).</summary>
	public readonly List<int> Body = new List<int>();

	/// <summary>Sub-mesh 1: the belt surface.</summary>
	public readonly List<int> Belt = new List<int>();

	public int TriangleCount => (Body.Count + Belt.Count) / 3;

	/// <summary>Cross-section corners, left (-) to right (+) across the lane, (lateral, height).</summary>
	private static readonly float[,] Section =
	{
		{ -HalfWidth, 0f },
		{ -HalfWidth, RailTop },
		{ -HalfWidth + RailWidth, RailTop },
		{ -HalfWidth + RailWidth, BeltTop },
		{ HalfWidth - RailWidth, BeltTop },
		{ HalfWidth - RailWidth, RailTop },
		{ HalfWidth, RailTop },
		{ HalfWidth, 0f }
	};

	/// <summary>The belt surface is the segment between corner 3 and 4.</summary>
	private const int BeltSegment = 3;

	/// <summary>
	/// Mesh of the given pieces, positions relative to <paramref name="origin" /> (a tile centre for a tile view, or (0,0) for a
	/// whole-track preview). Lanes are swept in their travel direction; segments face outwards (left of the lane = -lateral).
	/// </summary>
	public static SushiBeltMeshData Build(IEnumerable<SushiPiece> pieces, SushiVec2 origin)
	{
		SushiBeltMeshData m = new SushiBeltMeshData();
		foreach (SushiPiece p in pieces)
		{
			if (p.IsValid)
			{
				m.AddPiece(p, origin);
			}
		}
		return m;
	}

	private void AddPiece(SushiPiece p, SushiVec2 origin)
	{
		int steps = p.IsTurn ? TurnSteps : 1;
		float len = p.Length;
		int corners = Section.GetLength(0);
		// sample poses along the piece
		SushiPose[] poses = new SushiPose[steps + 1];
		for (int i = 0; i <= steps; i++)
		{
			poses[i] = SushiShape.Sample(p, len * i / steps);
		}
		for (int seg = 0; seg < corners - 1; seg++)
		{
			float l0 = Section[seg, 0];
			float h0 = Section[seg, 1];
			float l1 = Section[seg + 1, 0];
			float h1 = Section[seg + 1, 1];
			List<int> tris = seg == BeltSegment ? Belt : Body;
			// outward normal in (lateral, height) space: the section runs up the left side, over the top and down the right side
			// (clockwise), so outward = the segment direction turned 90 degrees counter-clockwise
			float dl = l1 - l0;
			float dh = h1 - h0;
			float nl = -dh;
			float nh = dl;
			float nlen = (float)Math.Sqrt(nl * nl + nh * nh);
			if (nlen < 1e-6f)
			{
				continue;
			}
			nl /= nlen;
			nh /= nlen;
			int baseIndex = Positions.Count;
			for (int i = 0; i <= steps; i++)
			{
				SushiPose pose = poses[i];
				// left of the travel direction (x, z plane): (-hz, hx)
				SushiVec2 left = new SushiVec2(-pose.Heading.Y, pose.Heading.X);
				SushiVec2 a = pose.Position - left * l0 - origin;
				SushiVec2 b = pose.Position - left * l1 - origin;
				Positions.Add(new SushiVec3(a.X, h0, a.Y));
				Positions.Add(new SushiVec3(b.X, h1, b.Y));
				SushiVec2 nWorld = left * -nl;
				SushiVec3 n = new SushiVec3(nWorld.X, nh, nWorld.Y);
				Normals.Add(n);
				Normals.Add(n);
			}
			for (int i = 0; i < steps; i++)
			{
				int a0 = baseIndex + i * 2;
				int b0 = a0 + 1;
				int a1 = a0 + 2;
				int b1 = a0 + 3;
				// one quad per step, wound so its front face looks along the outward normal
				AddQuad(tris, a0, b0, b1, a1, Positions, n: Normals[a0]);
			}
		}
	}

	/// <summary>Adds the quad with the winding whose face normal agrees with <paramref name="n" /> (Unity: clockwise = front).</summary>
	private static void AddQuad(List<int> tris, int a0, int b0, int b1, int a1, List<SushiVec3> pos, SushiVec3 n)
	{
		SushiVec3 p0 = pos[a0];
		SushiVec3 p1 = pos[b0];
		SushiVec3 p2 = pos[b1];
		// front-face normal of (p0, p1, p2) in Unity (left-handed, clockwise front faces) = Vector3.Cross(p1 - p0, p2 - p0)
		float ux = p1.X - p0.X, uy = p1.Y - p0.Y, uz = p1.Z - p0.Z;
		float vx = p2.X - p0.X, vy = p2.Y - p0.Y, vz = p2.Z - p0.Z;
		float cx = uy * vz - uz * vy;
		float cy = uz * vx - ux * vz;
		float cz = ux * vy - uy * vx;
		bool asIs = cx * n.X + cy * n.Y + cz * n.Z >= 0f;
		if (asIs)
		{
			tris.Add(a0);
			tris.Add(b0);
			tris.Add(b1);
			tris.Add(a0);
			tris.Add(b1);
			tris.Add(a1);
		}
		else
		{
			tris.Add(a0);
			tris.Add(b1);
			tris.Add(b0);
			tris.Add(a0);
			tris.Add(a1);
			tris.Add(b1);
		}
	}

	/// <summary>Axis-aligned bounds (min, max) of all positions; zero when empty.</summary>
	public void Bounds(out SushiVec3 min, out SushiVec3 max)
	{
		if (Positions.Count == 0)
		{
			min = max = new SushiVec3(0f, 0f, 0f);
			return;
		}
		float x0 = float.MaxValue, y0 = float.MaxValue, z0 = float.MaxValue;
		float x1 = float.MinValue, y1 = float.MinValue, z1 = float.MinValue;
		foreach (SushiVec3 p in Positions)
		{
			x0 = Math.Min(x0, p.X);
			y0 = Math.Min(y0, p.Y);
			z0 = Math.Min(z0, p.Z);
			x1 = Math.Max(x1, p.X);
			y1 = Math.Max(y1, p.Y);
			z1 = Math.Max(z1, p.Z);
		}
		min = new SushiVec3(x0, y0, z0);
		max = new SushiVec3(x1, y1, z1);
	}

	/// <summary>True when every position / normal is finite and every normal has length 1.</summary>
	public bool Finite()
	{
		foreach (SushiVec3 p in Positions)
		{
			if (float.IsNaN(p.X) || float.IsNaN(p.Y) || float.IsNaN(p.Z) || float.IsInfinity(p.X) || float.IsInfinity(p.Y) || float.IsInfinity(p.Z))
			{
				return false;
			}
		}
		foreach (SushiVec3 n in Normals)
		{
			if (Math.Abs(n.Length - 1f) > 1e-3f)
			{
				return false;
			}
		}
		return true;
	}
}
