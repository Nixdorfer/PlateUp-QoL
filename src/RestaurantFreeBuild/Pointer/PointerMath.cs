using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RestaurantFreeBuild.Pointer;

/// <summary>
/// Pure helpers for pointer targeting, reach and camera zoom. No Unity or game types, so the
/// logic can be unit-tested offline (see tests/PointerMathTests).
/// Tiles are integer grid coordinates (x, y) where world (x, 0, z) rounds to tile (x, z).
/// </summary>
public static class PointerMath
{
	public const int MinArm = 1;

	public const int MaxArm = 10;

	public const float MinZoom = 0.4f;

	public const float MaxZoom = 2.2f;

	/// <summary>Zoom change per wheel notch (10%).</summary>
	public const float ZoomPerNotch = 0.1f;

	/// <summary>Player-centred camera turns on automatically above this building size.</summary>
	public const int AutoCentreMaxX = 16;

	public const int AutoCentreMaxY = 12;

	public static int ClampArm(int arm)
	{
		return arm < MinArm ? MinArm : (arm > MaxArm ? MaxArm : arm);
	}

	/// <summary>Rounds half away from the negative side, so -0.5 rounds to 0 and 0.5 to 1, like a floor(v + 0.5).</summary>
	public static int RoundTile(float v)
	{
		return (int)Math.Floor(v + 0.5f);
	}

	/// <summary>Chessboard distance: 1 means one of the 8 tiles around.</summary>
	public static int Chebyshev(int ax, int ay, int bx, int by)
	{
		return Math.Max(Math.Abs(bx - ax), Math.Abs(by - ay));
	}

	public static bool InArmReach(int ax, int ay, int bx, int by, int arm)
	{
		return Chebyshev(ax, ay, bx, by) <= ClampArm(arm);
	}

	/// <summary>
	/// 8-connected line from a (exclusive) to b (inclusive). Every step moves to one of the 8
	/// neighbours, so consecutive tiles can be checked with an adjacent-only reach test.
	/// <paramref name="biasHigh"/> picks how exact .5 ties are rounded (two candidate lines).
	/// </summary>
	public static List<(int x, int y)> LineTiles(int ax, int ay, int bx, int by, bool biasHigh)
	{
		List<(int, int)> list = new List<(int, int)>();
		int n = Chebyshev(ax, ay, bx, by);
		for (int i = 1; i <= n; i++)
		{
			double t = (double)i / n;
			double fx = ax + (bx - ax) * t;
			double fy = ay + (by - ay) * t;
			int x = biasHigh ? (int)Math.Floor(fx + 0.5) : (int)Math.Ceiling(fx - 0.5);
			int y = biasHigh ? (int)Math.Floor(fy + 0.5) : (int)Math.Ceiling(fy - 0.5);
			list.Add((x, y));
		}
		return list;
	}

	/// <summary>
	/// Whether b can be reached from a without passing a blocked edge. <paramref name="step"/> is the
	/// game's adjacent reach test (from x, from y, to x, to y). Neighbours use it directly; longer
	/// distances walk either of the two 8-connected lines and pass if one of them is clear.
	/// </summary>
	public static bool LineReach(int ax, int ay, int bx, int by, Func<int, int, int, int, bool> step)
	{
		int n = Chebyshev(ax, ay, bx, by);
		if (n == 0)
		{
			return true;
		}
		if (n == 1)
		{
			return step(ax, ay, bx, by);
		}
		return WalkLine(ax, ay, bx, by, biasHigh: true, step) || WalkLine(ax, ay, bx, by, biasHigh: false, step);
	}

	private static bool WalkLine(int ax, int ay, int bx, int by, bool biasHigh, Func<int, int, int, int, bool> step)
	{
		int cx = ax;
		int cy = ay;
		foreach ((int x, int y) in LineTiles(ax, ay, bx, by, biasHigh))
		{
			if ((x != cx || y != cy) && !step(cx, cy, x, y))
			{
				return false;
			}
			cx = x;
			cy = y;
		}
		return true;
	}

	/// <summary>
	/// Full reach rule for a pointer player: within arm length (Chebyshev), and if obstacles count,
	/// a clear 8-connected path.
	/// </summary>
	public static bool CanReachTile(int ax, int ay, int bx, int by, int arm, bool obstacles, Func<int, int, int, int, bool> step)
	{
		if (!InArmReach(ax, ay, bx, by, arm))
		{
			return false;
		}
		return !obstacles || LineReach(ax, ay, bx, by, step);
	}

	/// <summary>
	/// The farthest tile on the line towards b that the player can still reach (used as the
	/// interaction location when the pointer is out of reach). Returns false when not even the
	/// first step is reachable.
	/// </summary>
	public static bool FarthestReachable(int ax, int ay, int bx, int by, int arm, bool obstacles, Func<int, int, int, int, bool> step, out int rx, out int ry)
	{
		rx = ax;
		ry = ay;
		if (Chebyshev(ax, ay, bx, by) == 0)
		{
			return false;
		}
		arm = ClampArm(arm);
		bool found = false;
		int cx = ax;
		int cy = ay;
		foreach ((int x, int y) in LineTiles(ax, ay, bx, by, biasHigh: true))
		{
			if (Chebyshev(ax, ay, x, y) > arm)
			{
				break;
			}
			if (obstacles && !step(cx, cy, x, y))
			{
				break;
			}
			cx = x;
			cy = y;
			rx = x;
			ry = y;
			found = true;
		}
		return found;
	}

	/// <summary>Wheel up (positive notches) zooms in, i.e. a smaller distance factor.</summary>
	public static float ZoomStep(float current, float notches, float min = MinZoom, float max = MaxZoom)
	{
		if (float.IsNaN(current) || current <= 0f)
		{
			current = 1f;
		}
		float next = current * (float)Math.Pow(1.0 - ZoomPerNotch, notches);
		return next < min ? min : (next > max ? max : next);
	}

	/// <summary>Frame-rate independent exponential smoothing.</summary>
	public static float Damp(float current, float target, float sharpness, float dt)
	{
		if (dt <= 0f)
		{
			return current;
		}
		return current + (target - current) * (1f - (float)Math.Exp(-sharpness * dt));
	}

	/// <summary>
	/// Input System reports wheel notches as multiples of 120 on Windows, legacy Input as 1.
	/// Normalises either to notches.
	/// </summary>
	public static float NormaliseScroll(float raw)
	{
		if (Math.Abs(raw) >= 10f)
		{
			return raw / 120f;
		}
		return raw;
	}

	public static bool ShouldAutoCentre(int sizeX, int sizeY)
	{
		return sizeX > AutoCentreMaxX || sizeY > AutoCentreMaxY;
	}

	/// <summary>
	/// Ray (origin o, direction d) against the horizontal plane y = h. Returns false when the ray
	/// is parallel to the plane or points away from it.
	/// </summary>
	public static bool RayPlaneY(float ox, float oy, float oz, float dx, float dy, float dz, float h, out float px, out float pz)
	{
		px = 0f;
		pz = 0f;
		if (Math.Abs(dy) < 1E-06f)
		{
			return false;
		}
		float t = (h - oy) / dy;
		if (t <= 0f)
		{
			return false;
		}
		px = ox + dx * t;
		pz = oz + dz * t;
		return true;
	}
}

/// <summary>What a player's pointer says about where they want to interact. Per player.</summary>
public struct PointerState
{
	public int PlayerId;

	/// <summary>False = keyboard/mouse pointer targeting is off for this player (vanilla behaviour).</summary>
	public bool Active;

	/// <summary>Pointer ray hit on the floor plane (y = 0).</summary>
	public float GroundX;

	public float GroundZ;

	/// <summary>Pointer ray hit on the counter-top plane (catches tall appliances drawn over the floor behind them).</summary>
	public float TopX;

	public float TopZ;

	public int Arm;

	public bool Obstacles;

	public bool WalkThrough;

	public bool SameTargetAs(PointerState o)
	{
		return PlayerId == o.PlayerId && Active == o.Active && Arm == o.Arm && Obstacles == o.Obstacles && WalkThrough == o.WalkThrough && PointerMath.RoundTile(GroundX) == PointerMath.RoundTile(o.GroundX) && PointerMath.RoundTile(GroundZ) == PointerMath.RoundTile(o.GroundZ) && PointerMath.RoundTile(TopX) == PointerMath.RoundTile(o.TopX) && PointerMath.RoundTile(TopZ) == PointerMath.RoundTile(o.TopZ);
	}
}

/// <summary>
/// Compact text format for the client -> host pointer message (sent inside a vanilla
/// NameplateView.ResponseData string, see PointerTransport). Example:
/// "FBP1|3|1|5|1|0|2.5|-1.25|2.4|-1.1" = player 3, active, arm 5, obstacles on, walk-through off, ground, top.
/// </summary>
public static class PointerWire
{
	public const string Tag = "FBP1";

	public static string Format(PointerState s)
	{
		StringBuilder sb = new StringBuilder(64);
		sb.Append(Tag).Append('|').Append(s.PlayerId.ToString(CultureInfo.InvariantCulture)).Append('|').Append(s.Active ? '1' : '0')
			.Append('|')
			.Append(PointerMath.ClampArm(s.Arm).ToString(CultureInfo.InvariantCulture))
			.Append('|')
			.Append(s.Obstacles ? '1' : '0')
			.Append('|')
			.Append(s.WalkThrough ? '1' : '0')
			.Append('|')
			.Append(F(s.GroundX))
			.Append('|')
			.Append(F(s.GroundZ))
			.Append('|')
			.Append(F(s.TopX))
			.Append('|')
			.Append(F(s.TopZ));
		return sb.ToString();
	}

	public static bool TryParse(string text, out PointerState s)
	{
		s = default(PointerState);
		if (string.IsNullOrEmpty(text) || text.Length > 200 || !text.StartsWith(Tag + "|", StringComparison.Ordinal))
		{
			return false;
		}
		string[] p = text.Split('|');
		if (p.Length != 10)
		{
			return false;
		}
		if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) || !int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var arm))
		{
			return false;
		}
		if (!TryF(p[6], out var gx) || !TryF(p[7], out var gz) || !TryF(p[8], out var tx) || !TryF(p[9], out var tz))
		{
			return false;
		}
		s = new PointerState
		{
			PlayerId = id,
			Active = p[2] == "1",
			Arm = PointerMath.ClampArm(arm),
			Obstacles = p[4] == "1",
			WalkThrough = p[5] == "1",
			GroundX = gx,
			GroundZ = gz,
			TopX = tx,
			TopZ = tz
		};
		return true;
	}

	private static string F(float v)
	{
		if (float.IsNaN(v) || float.IsInfinity(v))
		{
			v = 0f;
		}
		return v.ToString("0.###", CultureInfo.InvariantCulture);
	}

	private static bool TryF(string s, out float v)
	{
		if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !float.IsNaN(v) && !float.IsInfinity(v) && Math.Abs(v) < 100000f)
		{
			return true;
		}
		v = 0f;
		return false;
	}
}

/// <summary>
/// Host-side table of the latest pointer state per player (filled directly for the host's own
/// players and from the request channel for clients). Entries expire so a disconnected or
/// silent client falls back to vanilla behaviour.
/// </summary>
public static class PointerRegistry
{
	public const float StaleAfterSeconds = 2f;

	private static readonly Dictionary<int, (PointerState state, float time)> Entries = new Dictionary<int, (PointerState, float)>();

	public static void Set(PointerState s, float now)
	{
		Entries[s.PlayerId] = (s, now);
	}

	public static bool TryGetFresh(int playerId, float now, out PointerState s)
	{
		if (Entries.TryGetValue(playerId, out var e) && now - e.time <= StaleAfterSeconds && now >= e.time - 1f)
		{
			s = e.state;
			return true;
		}
		s = default(PointerState);
		return false;
	}

	public static void Clear()
	{
		Entries.Clear();
	}

	public static int Count => Entries.Count;
}
