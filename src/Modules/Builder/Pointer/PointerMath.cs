using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlateUpQoL.Builder.Pointer;

/// <summary>
/// Pure helpers for pointer targeting, reach and camera zoom. No Unity or game types, so the
/// logic can be unit-tested offline (see tests/PointerMathTests).
/// Tiles are integer grid coordinates (x, y) where world (x, 0, z) rounds to tile (x, z).
/// </summary>
public static class PointerMath
{
	public const int MinArm = 1;

	public const int MaxArm = 10;

	/// <summary>Default wheel zoom range (user 2026-12-14: closest 0.5×, farthest 2×; was 0.4–2.2).</summary>
	public const float MinZoom = 0.5f;

	public const float MaxZoom = 2f;

	/// <summary>Zoom range of the mouse wheel in play (F1 → Builder → Camera; set by the settings binding).</summary>
	public static float WheelMinZoom = MinZoom;

	public static float WheelMaxZoom = MaxZoom;

	/// <summary>Zoom change per wheel notch (10%).</summary>
	public const float ZoomPerNotch = 0.1f;

	/// <summary>Player-centred camera turns on automatically above this building size.</summary>
	public static int AutoCentreMaxX = 16;

	public static int AutoCentreMaxY = 12;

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
	/// Gate of the C key (pointer facing on / off), same guards as X: not while the F8 editor is open,
	/// not while some UI owns the input (text field, F6 / F7 / other mod windows, pause menu), not in
	/// build mode, and not when the game itself has a (rebound) action on that key.
	/// </summary>
	public static bool FacingHotkeyAccepted(bool editing, bool uiBlocked, bool buildMode, bool keyBoundInGame)
	{
		return !editing && !uiBlocked && !buildMode && !keyBoundInGame;
	}

	/// <summary>
	/// True when one of the Input System binding paths is the given keyboard key ("&lt;Keyboard&gt;/c",
	/// case-insensitive; the game's own maps write e.g. "&lt;Keyboard&gt;/P").
	/// </summary>
	public static bool BindsKeyboardKey(IEnumerable<string> paths, string key)
	{
		if (paths == null || string.IsNullOrEmpty(key))
		{
			return false;
		}
		string wanted = "<Keyboard>/" + key;
		foreach (string path in paths)
		{
			if (path != null && string.Equals(path.Trim(), wanted, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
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

	/// <summary>
	/// Pointer first, vanilla as the safety net. The pointed object wins when it is within reach;
	/// a held appliance goes to the pointed empty tile; everything else (nothing under the pointer,
	/// object out of reach, a pointer choice the game found impossible) keeps the vanilla facing target.
	/// </summary>
	public static InteractionChoice ChooseInteraction(bool pickedReachable, bool holdingAppliance, bool pointedTileUsable, bool rejected)
	{
		if (rejected)
		{
			return InteractionChoice.Vanilla;
		}
		if (pickedReachable)
		{
			return InteractionChoice.PointerTarget;
		}
		if (holdingAppliance && pointedTileUsable)
		{
			return InteractionChoice.PointerLocation;
		}
		return InteractionChoice.Vanilla;
	}

	/// <summary>
	/// L key (ping) at the pointer (WP10, design §2.D2). The press frame (Notify) takes the object under the pointer at any distance,
	/// through walls, and the pointed floor point as the location; the release frame (when the vanilla MakePing puts the marker at
	/// the attempt location) only moves the location, and only for a Look attempt (a Grab / Act pressed or held in the release
	/// frame keeps the drop / act location the pointer logic chose). Needs an active pointer (keyboard + mouse, pointer on) and the
	/// per-player option; otherwise vanilla (marker in front of the chef, target = what the chef faces).
	/// </summary>
	public static PingOverride ChoosePing(bool pointerActive, bool pingAtPointer, bool notifyPress, bool pingReleased, bool lookAttempt)
	{
		if (!pointerActive || !pingAtPointer)
		{
			return PingOverride.None;
		}
		if (notifyPress)
		{
			return PingOverride.TargetAndLocation;
		}
		return pingReleased && lookAttempt ? PingOverride.LocationOnly : PingOverride.None;
	}

	/// <summary>Stable key of an interaction choice (what, where, holding what).</summary>
	public static long ChoiceKey(int kind, int a, int b, int held)
	{
		unchecked
		{
			long h = 1469598103934665603L;
			h = (h ^ kind) * 1099511628211L;
			h = (h ^ a) * 1099511628211L;
			h = (h ^ b) * 1099511628211L;
			h = (h ^ held) * 1099511628211L;
			return h;
		}
	}

	/// <summary>
	/// Depth (along the view direction) of the farthest floor point inside the view frustum: the four
	/// frustum corner rays are intersected with the floor plane y = <paramref name="floorY"/>. A corner
	/// ray at or above the horizon sees the floor up to <paramref name="cap"/>. Only the y components of
	/// the camera height and basis matter. Vertical FOV in degrees, aspect = width / height.
	/// </summary>
	public static float FrustumFloorDepth(float camY, float forwardY, float rightY, float upY, float fovDeg, float aspect, float floorY, float cap)
	{
		double ty = Math.Tan(fovDeg * 0.5 * Math.PI / 180.0);
		double tx = ty * aspect;
		double h = camY - floorY;
		double depth = 0.0;
		for (int sx = -1; sx <= 1; sx += 2)
		{
			for (int sy = -1; sy <= 1; sy += 2)
			{
				// Corner ray with unit depth: forward + right * sx * tx + up * sy * ty.
				double dy = forwardY + rightY * sx * tx + upY * sy * ty;
				if (dy >= -1e-4 || h <= 0.0)
				{
					return cap;
				}
				depth = Math.Max(depth, h / -dy);
			}
		}
		return (float)Math.Min(depth, cap);
	}

	/// <summary>
	/// Far clip distance that keeps every corner of a box (world min/max) in view from a camera
	/// position, plus a margin; never below <paramref name="current"/>.
	/// </summary>
	public static float FarClipFor(float cx, float cy, float cz, float minX, float minY, float minZ, float maxX, float maxY, float maxZ, float margin, float current)
	{
		double far = 0.0;
		foreach (float x in new float[2] { minX, maxX })
		{
			foreach (float y in new float[2] { minY, maxY })
			{
				foreach (float z in new float[2] { minZ, maxZ })
				{
					double dx = x - cx;
					double dy = y - cy;
					double dz = z - cz;
					far = Math.Max(far, Math.Sqrt(dx * dx + dy * dy + dz * dz));
				}
			}
		}
		float needed = (float)far + margin;
		return needed > current ? needed : current;
	}
}

/// <summary>Result of <see cref="PointerMath.ChooseInteraction"/>.</summary>
public enum InteractionChoice
{
	Vanilla,
	PointerTarget,
	PointerLocation,
	/// <summary>L key at the pointer: Notify target = object under the pointer (any distance), location = pointed floor point.</summary>
	PointerPing
}

/// <summary>Result of <see cref="PointerMath.ChoosePing"/>.</summary>
public enum PingOverride
{
	None,
	/// <summary>Press frame (Notify): target and location from the pointer.</summary>
	TargetAndLocation,
	/// <summary>Release frame: only the location (where MakePing puts the marker).</summary>
	LocationOnly
}

/// <summary>
/// Remembers, per player, a pointer choice that the game's interaction systems found impossible
/// (result None on the next frame) while vanilla would have chosen something else. That choice
/// then falls back to vanilla until the pointer, its target or the held item changes, or until the
/// retry window has passed (the world changes under a still pointer: an order is placed, a hob is
/// freed); the retry happens on a look frame only, so a press never hits a still-impossible choice.
/// A pointer target can thus never make an interaction impossible (e.g. the HQ location map) and
/// the highlight flickers at most once per retry window.
/// </summary>
public sealed class PointerFallback
{
	private struct Entry
	{
		public bool Pending;

		public long Key;

		public long VanillaKey;

		public bool Rejected;

		public long RejectedKey;

		public int RejectedFrame;
	}

	/// <summary>A rejection is retried after this many frames (the world changes: orders, free hobs, cooked food).</summary>
	public const int RetryFrames = 20;

	private readonly Dictionary<int, Entry> Entries = new Dictionary<int, Entry>();

	/// <summary>
	/// True = the pointer choice <paramref name="key"/> was found impossible recently: use vanilla.
	/// After <see cref="RetryFrames"/> the rejection expires, but only on a frame where retrying is
	/// harmless (<paramref name="canRetry"/> = a look frame, no button pressed), so a press never
	/// lands on a choice that is still impossible.
	/// </summary>
	public bool IsRejected(int player, long key, int frame, bool canRetry)
	{
		if (!Entries.TryGetValue(player, out Entry e) || !e.Rejected || e.RejectedKey != key)
		{
			return false;
		}
		if (canRetry && frame - e.RejectedFrame >= RetryFrames)
		{
			e.Rejected = false;
			Entries[player] = e;
			return false;
		}
		return true;
	}

	public bool IsRejected(int player, long key)
	{
		return Entries.TryGetValue(player, out Entry e) && e.Rejected && e.RejectedKey == key;
	}

	/// <summary>Drops a rejection that no longer matches what the player points at.</summary>
	public void Forget(int player, long currentKey)
	{
		if (Entries.TryGetValue(player, out Entry e) && e.Rejected && e.RejectedKey != currentKey)
		{
			e.Rejected = false;
			Entries[player] = e;
		}
	}

	/// <summary>The pointer choice <paramref name="key"/> was written this frame (vanilla would have been <paramref name="vanillaKey"/>).</summary>
	public void Wrote(int player, long key, long vanillaKey)
	{
		Entries.TryGetValue(player, out Entry e);
		e.Pending = true;
		e.Key = key;
		e.VanillaKey = vanillaKey;
		Entries[player] = e;
	}

	/// <summary>Vanilla was kept this frame: nothing to judge next frame.</summary>
	public void KeptVanilla(int player)
	{
		if (Entries.TryGetValue(player, out Entry e) && e.Pending)
		{
			e.Pending = false;
			Entries[player] = e;
		}
	}

	/// <summary>Result of last frame's attempt (any interaction system found it possible or performed it).</summary>
	public void Observe(int player, bool possible, int frame = 0)
	{
		if (!Entries.TryGetValue(player, out Entry e) || !e.Pending)
		{
			return;
		}
		e.Pending = false;
		if (!possible && e.Key != e.VanillaKey)
		{
			e.Rejected = true;
			e.RejectedKey = e.Key;
			e.RejectedFrame = frame;
		}
		Entries[player] = e;
	}

	/// <summary>Self-test hook: marks a choice as impossible.</summary>
	public void ForceReject(int player, long key, int frame = 0)
	{
		Entries.TryGetValue(player, out Entry e);
		e.Rejected = true;
		e.RejectedKey = key;
		e.RejectedFrame = frame;
		e.Pending = false;
		Entries[player] = e;
	}

	public void Clear() => Entries.Clear();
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

	/// <summary>L key pings at the pointer (per player option builder.pointer.pingAtPointer, WP10).</summary>
	public bool PingAtPointer;

	public bool SameTargetAs(PointerState o)
	{
		return PlayerId == o.PlayerId && Active == o.Active && Arm == o.Arm && Obstacles == o.Obstacles && WalkThrough == o.WalkThrough && PingAtPointer == o.PingAtPointer && PointerMath.RoundTile(GroundX) == PointerMath.RoundTile(o.GroundX) && PointerMath.RoundTile(GroundZ) == PointerMath.RoundTile(o.GroundZ) && PointerMath.RoundTile(TopX) == PointerMath.RoundTile(o.TopX) && PointerMath.RoundTile(TopZ) == PointerMath.RoundTile(o.TopZ);
	}
}

/// <summary>
/// Compact text format for the client -> host pointer message (sent inside a vanilla
/// NameplateView.ResponseData string, see PointerTransport). Example:
/// "FBP1|3|1|5|1|0|2.5|-1.25|2.4|-1.1|1" = player 3, active, arm 5, obstacles on, walk-through off, ground, top, ping at pointer on.
/// The trailing ping flag (WP10) is optional when reading: a 10-field message means ping at pointer off (vanilla ping).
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
			.Append(F(s.TopZ))
			.Append('|')
			.Append(s.PingAtPointer ? '1' : '0');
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
		if (p.Length != 10 && p.Length != 11)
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
			TopZ = tz,
			PingAtPointer = p.Length == 11 && p[10] == "1"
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
