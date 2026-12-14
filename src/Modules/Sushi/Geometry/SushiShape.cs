using System;

namespace PlateUpQoL.Sushi.Geometry;

/// <summary>Pose on a lane: world position (x, z) and unit heading.</summary>
public readonly struct SushiPose
{
	public readonly SushiVec2 Position;

	public readonly SushiVec2 Heading;

	public SushiPose(SushiVec2 position, SushiVec2 heading)
	{
		Position = position;
		Heading = heading;
	}

	/// <summary>Yaw in degrees as Unity's Quaternion.LookRotation(heading on x/z) gives it (0 = +Z, 90 = +X).</summary>
	public float YawDegrees => (float)(Math.Atan2(Heading.X, Heading.Y) * 180.0 / Math.PI);

	public override string ToString() => Position + " -> " + Heading;
}

/// <summary>Analytic shape of a piece: points, headings, arc-length sampling, projection and quarters.</summary>
public static class SushiShape
{
	/// <summary>The two quarters on one side of the tile.</summary>
	public static SushiQuarter Half(SushiDir side)
	{
		switch (side)
		{
		case SushiDir.N:
			return SushiQuarter.NE | SushiQuarter.NW;
		case SushiDir.E:
			return SushiQuarter.NE | SushiQuarter.SE;
		case SushiDir.S:
			return SushiQuarter.SE | SushiQuarter.SW;
		default:
			return SushiQuarter.NW | SushiQuarter.SW;
		}
	}

	/// <summary>Corner quarter shared by two perpendicular sides.</summary>
	public static SushiQuarter Corner(SushiDir a, SushiDir b)
	{
		return Half(a) & Half(b);
	}

	/// <summary>Quarter of the tile containing a world point (points on a centre line go to N / E).</summary>
	public static SushiQuarter QuarterAt(SushiTile tile, SushiVec2 world)
	{
		float lx = world.X - tile.X;
		float ly = world.Y - tile.Y;
		bool east = lx >= 0f;
		bool north = ly >= 0f;
		if (north)
		{
			return east ? SushiQuarter.NE : SushiQuarter.NW;
		}
		return east ? SushiQuarter.SE : SushiQuarter.SW;
	}

	public static int Count(SushiQuarter q)
	{
		int n = 0;
		for (int b = (int)q; b != 0; b &= b - 1)
		{
			n++;
		}
		return n;
	}

	/// <summary>Side of a stroke heading <paramref name="heading" /> pressed at <paramref name="world" /> in <paramref name="tile" />.</summary>
	public static SushiSide SideAt(SushiTile tile, SushiVec2 world, SushiDir heading)
	{
		SushiVec2 local = world - tile.Centre;
		float right = SushiVec2.Dot(local, heading.Right().Vector());
		return right >= 0f ? SushiSide.Right : SushiSide.Left;
	}

	public static SushiVec2 Start(SushiPiece p) => p.EntryPort.Point;

	public static SushiVec2 End(SushiPiece p) => p.ExitPort.Point;

	/// <summary>Pose at arc distance <paramref name="s" /> (clamped to 0..Length) from the piece start.</summary>
	public static SushiPose Sample(SushiPiece p, float s)
	{
		float len = p.Length;
		if (s < 0f)
		{
			s = 0f;
		}
		else if (s > len)
		{
			s = len;
		}
		SushiVec2 c = p.Tile.Centre;
		if (!p.IsTurn || len <= 0f)
		{
			SushiVec2 dir = p.In.Vector();
			SushiVec2 off = p.EntryHalf.Vector() * SushiPiece.LaneOffset;
			return new SushiPose(c + off + dir * (s - 0.5f), dir);
		}
		float r = p.Radius;
		SushiVec2 corner = c + p.CornerLocal;
		SushiVec2 sv = p.Out.Vector() * -r;
		SushiVec2 ev = p.In.Vector() * r;
		double th = s / r;
		float cos = (float)Math.Cos(th);
		float sin = (float)Math.Sin(th);
		SushiVec2 pos = corner + sv * cos + ev * sin;
		SushiVec2 head = (sv * -sin + ev * cos).Normalized;
		return new SushiPose(pos, head);
	}

	/// <summary>Closest point of the piece to <paramref name="world" />: arc distance from the start and squared distance.</summary>
	public static float Project(SushiPiece p, SushiVec2 world, out float sqrDistance)
	{
		float len = p.Length;
		if (!p.IsTurn || len <= 0f)
		{
			SushiVec2 a = Start(p);
			float t = SushiVec2.Dot(world - a, p.In.Vector());
			t = t < 0f ? 0f : (t > 1f ? 1f : t);
			sqrDistance = (a + p.In.Vector() * t - world).SqrLength;
			return t;
		}
		float r = p.Radius;
		SushiVec2 corner = p.Tile.Centre + p.CornerLocal;
		SushiVec2 sv = p.Out.Vector() * -r;
		SushiVec2 ev = p.In.Vector() * r;
		SushiVec2 d = world - corner;
		double th = Math.Atan2(SushiVec2.Dot(d, ev), SushiVec2.Dot(d, sv));
		double max = Math.PI / 2.0;
		if (th < 0.0 || th > max)
		{
			// outside the sweep: the nearer end
			float ds = (corner + sv - world).SqrLength;
			float de = (corner + ev - world).SqrLength;
			th = de < ds ? max : 0.0;
		}
		float s = (float)(th * r);
		sqrDistance = (Sample(p, s).Position - world).SqrLength;
		return s;
	}
}
