using System;

namespace PlateUpQoL.Sushi.Geometry;

// Pure C# (no Unity / game types): compiled into the mod and into tests/Sushi. Coordinates: a tile is an integer
// (X, Y) = LayoutPosition (x, y) = world (x, z); its centre is at (X, Y) and it spans +-0.5. North = +Y (= world +Z,
// up on the screen with the vanilla camera).

/// <summary>Travel / edge direction. Clockwise order: <c>Right()</c> = +1, <c>Left()</c> = -1.</summary>
public enum SushiDir : byte
{
	N = 0,
	E = 1,
	S = 2,
	W = 3
}

public static class SushiDirs
{
	public static readonly SushiDir[] All = { SushiDir.N, SushiDir.E, SushiDir.S, SushiDir.W };

	public static SushiDir Right(this SushiDir d) => (SushiDir)(((int)d + 1) & 3);

	public static SushiDir Left(this SushiDir d) => (SushiDir)(((int)d + 3) & 3);

	public static SushiDir Opposite(this SushiDir d) => (SushiDir)(((int)d + 2) & 3);

	public static bool Perpendicular(this SushiDir a, SushiDir b) => (((int)a ^ (int)b) & 1) == 1;

	/// <summary>Runs along the Y axis (N / S).</summary>
	public static bool Vertical(this SushiDir d) => ((int)d & 1) == 0;

	public static int Dx(this SushiDir d) => d == SushiDir.E ? 1 : (d == SushiDir.W ? -1 : 0);

	public static int Dy(this SushiDir d) => d == SushiDir.N ? 1 : (d == SushiDir.S ? -1 : 0);

	public static SushiVec2 Vector(this SushiDir d) => new SushiVec2(d.Dx(), d.Dy());

	public static char Letter(this SushiDir d) => "NESW"[(int)d];

	public static bool TryParse(char c, out SushiDir d)
	{
		int i = "NESW".IndexOf(char.ToUpperInvariant(c));
		d = (SushiDir)Math.Max(i, 0);
		return i >= 0;
	}

	/// <summary>Direction of the larger component of (dx, dy); ties go to the X axis. False for (0, 0).</summary>
	public static bool TryFromDelta(float dx, float dy, out SushiDir d)
	{
		d = SushiDir.N;
		if (dx == 0f && dy == 0f)
		{
			return false;
		}
		if (Math.Abs(dx) >= Math.Abs(dy))
		{
			d = dx > 0f ? SushiDir.E : SushiDir.W;
		}
		else
		{
			d = dy > 0f ? SushiDir.N : SushiDir.S;
		}
		return true;
	}
}

/// <summary>Integer tile position (= LayoutPosition; world x, z).</summary>
public readonly struct SushiTile : IEquatable<SushiTile>, IComparable<SushiTile>
{
	public readonly int X;

	public readonly int Y;

	public SushiTile(int x, int y)
	{
		X = x;
		Y = y;
	}

	public SushiTile Step(SushiDir d, int n = 1) => new SushiTile(X + d.Dx() * n, Y + d.Dy() * n);

	public SushiVec2 Centre => new SushiVec2(X, Y);

	/// <summary>The tile containing a world point (x, z).</summary>
	public static SushiTile At(SushiVec2 p) => new SushiTile((int)Math.Floor(p.X + 0.5f), (int)Math.Floor(p.Y + 0.5f));

	public static int Manhattan(SushiTile a, SushiTile b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

	public bool Equals(SushiTile o) => X == o.X && Y == o.Y;

	public override bool Equals(object obj) => obj is SushiTile t && Equals(t);

	public override int GetHashCode() => (X * 73856093) ^ (Y * 19349663);

	public int CompareTo(SushiTile o) => Y != o.Y ? Y.CompareTo(o.Y) : X.CompareTo(o.X);

	public static bool operator ==(SushiTile a, SushiTile b) => a.Equals(b);

	public static bool operator !=(SushiTile a, SushiTile b) => !a.Equals(b);

	public override string ToString() => X + "," + Y;
}

/// <summary>2D point / vector on the floor plane: X = world x, Y = world z.</summary>
public readonly struct SushiVec2 : IEquatable<SushiVec2>
{
	public readonly float X;

	public readonly float Y;

	public SushiVec2(float x, float y)
	{
		X = x;
		Y = y;
	}

	public float Length => (float)Math.Sqrt(X * X + Y * Y);

	public float SqrLength => X * X + Y * Y;

	public SushiVec2 Normalized
	{
		get
		{
			float l = Length;
			return l > 1e-6f ? new SushiVec2(X / l, Y / l) : default;
		}
	}

	public static SushiVec2 operator +(SushiVec2 a, SushiVec2 b) => new SushiVec2(a.X + b.X, a.Y + b.Y);

	public static SushiVec2 operator -(SushiVec2 a, SushiVec2 b) => new SushiVec2(a.X - b.X, a.Y - b.Y);

	public static SushiVec2 operator -(SushiVec2 a) => new SushiVec2(-a.X, -a.Y);

	public static SushiVec2 operator *(SushiVec2 a, float k) => new SushiVec2(a.X * k, a.Y * k);

	public static SushiVec2 operator *(float k, SushiVec2 a) => new SushiVec2(a.X * k, a.Y * k);

	public static float Dot(SushiVec2 a, SushiVec2 b) => a.X * b.X + a.Y * b.Y;

	public static float Distance(SushiVec2 a, SushiVec2 b) => (a - b).Length;

	public bool Approximately(SushiVec2 o, float eps = 1e-4f) => Math.Abs(X - o.X) <= eps && Math.Abs(Y - o.Y) <= eps;

	public bool Equals(SushiVec2 o) => X == o.X && Y == o.Y;

	public override bool Equals(object obj) => obj is SushiVec2 v && Equals(v);

	public override int GetHashCode() => X.GetHashCode() * 397 ^ Y.GetHashCode();

	public override string ToString() => X.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "," + Y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Edge between two orthogonally adjacent tiles; stored with <see cref="A" /> &lt; <see cref="B" />.</summary>
public readonly struct SushiEdge : IEquatable<SushiEdge>
{
	public readonly SushiTile A;

	public readonly SushiTile B;

	public SushiEdge(SushiTile a, SushiTile b)
	{
		if (a.CompareTo(b) <= 0)
		{
			A = a;
			B = b;
		}
		else
		{
			A = b;
			B = a;
		}
	}

	public static SushiEdge Of(SushiTile t, SushiDir d) => new SushiEdge(t, t.Step(d));

	public bool Equals(SushiEdge o) => A == o.A && B == o.B;

	public override bool Equals(object obj) => obj is SushiEdge e && Equals(e);

	public override int GetHashCode() => A.GetHashCode() * 31 ^ B.GetHashCode();

	public override string ToString() => A + "|" + B;
}
