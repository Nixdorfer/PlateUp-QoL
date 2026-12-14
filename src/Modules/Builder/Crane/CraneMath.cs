using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PlateUpQoL.Builder.Crane;

/// <summary>
/// Pure logic of the build-mode (vanilla "advanced build mode" / crane) features: player id lists on
/// the request channel, key edges, camera pan clamping, the "ready after leaving build mode" queue,
/// the keyboard-player registry and the once-per-night automatic entry. No Unity / game types, so
/// tests/PointerMathTests covers it offline.
/// </summary>
public static class CraneMath
{
	/// <summary>Seconds a keyboard heartbeat stays valid on the host.</summary>
	public const float KeyboardTimeout = 6f;

	/// <summary>Seconds between keyboard heartbeats from each game instance.</summary>
	public const float KeyboardHeartbeat = 2f;

	/// <summary>"3,17,-5" (invariant culture). Empty for no ids.</summary>
	public static string FormatIds(IEnumerable<int> ids)
	{
		StringBuilder sb = new StringBuilder();
		foreach (int id in ids)
		{
			if (sb.Length > 0)
			{
				sb.Append(',');
			}
			sb.Append(id.ToString(CultureInfo.InvariantCulture));
		}
		return sb.ToString();
	}

	/// <summary>Parses <see cref="FormatIds"/>; skips malformed parts and duplicates (at most 16 ids).</summary>
	public static List<int> ParseIds(string payload)
	{
		List<int> ids = new List<int>();
		if (string.IsNullOrEmpty(payload))
		{
			return ids;
		}
		foreach (string part in payload.Split(','))
		{
			if (ids.Count >= 16)
			{
				break;
			}
			if (int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && !ids.Contains(id))
			{
				ids.Add(id);
			}
		}
		return ids;
	}

	/// <summary>A key counts as pressed when it is down now and was not down in the previous sample.</summary>
	public static bool PressEdge(bool wasDown, bool isDown)
	{
		return isDown && !wasDown;
	}

	/// <summary>
	/// Build-mode WASD camera pan speed (world units per second) for a camera at <paramref name="distance"/>: about one
	/// screen in 3 s (user 2026-12-14: half of the earlier 0.7 × distance, min 4).
	/// </summary>
	public static float PanSpeed(float distance)
	{
		return Math.Max(2f, distance * 0.35f);
	}

	/// <summary>
	/// New pan offset after one frame: <paramref name="axisX"/> / <paramref name="axisY"/> are the
	/// screen-right / screen-up input (unit or zero), (rx, rz) / (ux, uz) the flattened screen axes on
	/// the floor. The looked-at point (base + pan) is clamped to the box [minX, maxX] x [minZ, maxZ].
	/// </summary>
	public static (float x, float z) Pan(float baseX, float baseZ, float panX, float panZ, float axisX, float axisY, float rx, float rz, float ux, float uz, float speed, float dt, float minX, float maxX, float minZ, float maxZ)
	{
		float rl = (float)Math.Sqrt(rx * rx + rz * rz);
		float ul = (float)Math.Sqrt(ux * ux + uz * uz);
		if (rl > 1e-6f)
		{
			rx /= rl;
			rz /= rl;
		}
		if (ul > 1e-6f)
		{
			ux /= ul;
			uz /= ul;
		}
		float step = speed * dt;
		float fx = baseX + panX + (rx * axisX + ux * axisY) * step;
		float fz = baseZ + panZ + (rz * axisX + uz * axisY) * step;
		if (minX <= maxX)
		{
			fx = Math.Min(Math.Max(fx, minX), maxX);
		}
		if (minZ <= maxZ)
		{
			fz = Math.Min(Math.Max(fz, minZ), maxZ);
		}
		return (fx - baseX, fz - baseZ);
	}

	/// <summary>Right-stick dead zone for the build-mode pan (radial, of the full stick range).</summary>
	public const float StickDeadZone = 0.2f;

	/// <summary>
	/// Gamepad right stick as a build-mode pan axis (x = right, y = up on screen): zero inside the
	/// radial dead zone, then rising from 0 to 1 at full tilt, never longer than 1.
	/// </summary>
	public static (float x, float y) StickAxis(float x, float y)
	{
		float m = (float)Math.Sqrt(x * x + y * y);
		if (m <= StickDeadZone || float.IsNaN(m))
		{
			return (0f, 0f);
		}
		float k = Math.Min(1f, (m - StickDeadZone) / (1f - StickDeadZone)) / m;
		return (x * k, y * k);
	}

	/// <summary>
	/// Keyboard WASD pan (mouse-driven own crane only) plus the right stick (any gamepad: vanilla gives it
	/// no other use), never longer than 1.
	/// </summary>
	public static (float x, float y) PanInput(float keysX, float keysY, bool keys, float stickX, float stickY)
	{
		float x = (keys ? keysX : 0f) + stickX;
		float y = (keys ? keysY : 0f) + stickY;
		float m = (float)Math.Sqrt(x * x + y * y);
		return (m > 1f) ? (x / m, y / m) : (x, y);
	}

	/// <summary>
	/// Whether an own player still counts as a crane: marked in the last <see cref="CraneGraceFrames"/>
	/// frames, or its crane view is still there and paused. A crane view that is gone (destroyed or
	/// disabled: vanilla swapped it for the chef view) ends build mode at once, so leaving build mode
	/// does not wait out the grace frames.
	/// </summary>
	public static bool CraneAlive(int framesSinceMark, bool hasView, bool viewLive, bool paused)
	{
		if (hasView && !viewLive)
		{
			return false;
		}
		return framesSinceMark <= CraneGraceFrames || (hasView && paused);
	}

	/// <summary>Frames a crane mark stays valid without a new crane movement update.</summary>
	public const int CraneGraceFrames = 5;

	/// <summary>
	/// Gamepad hold (vanilla <c>ActivateCraneModeViaPing</c>): the player completed the hold but vanilla
	/// left them out of build mode (no HQ upgrade <c>CUpgradeAdvancedBuildMode</c>): enter it anyway,
	/// in the preparation phase only. A hold that took the player out of build mode stays as it is.
	/// </summary>
	public static bool GamepadHoldEnters(bool toggled, bool wasCrane, bool isCrane, bool preparation)
	{
		return toggled && preparation && !wasCrane && !isCrane;
	}

	/// <summary>What the build-mode camera pan does this frame (see <see cref="PanCarry"/>).</summary>
	public enum PanStep
	{
		/// <summary>Not in build mode: pan zero.</summary>
		Reset,
		/// <summary>Entering build mode: the pan starts at zero (building-centred view).</summary>
		Start,
		/// <summary>Build mode goes on (or comes back after the F8 editor): keep the pan.</summary>
		Keep,
		/// <summary>F8 editor open over build mode: keep the pan for later, do not apply it.</summary>
		Hold
	}

	/// <summary>
	/// Build-mode pan across the F8 editor: while the editor is open over build mode the pan is held
	/// (<paramref name="carry"/> = true) and resumes after the editor closes instead of restarting.
	/// </summary>
	public static PanStep PanCarry(bool crane, bool wasCrane, bool editing, bool craneUnderEditor, ref bool carry)
	{
		if (crane)
		{
			PanStep step = (wasCrane || carry) ? PanStep.Keep : PanStep.Start;
			carry = false;
			return step;
		}
		if (editing && (wasCrane || carry || craneUnderEditor))
		{
			carry = true;
			return PanStep.Hold;
		}
		carry = false;
		return PanStep.Reset;
	}

	/// <summary>What the host does the frame vanilla <c>StartNewDay</c> would start the day.</summary>
	public enum DayStartStep
	{
		/// <summary>Let vanilla start the day (or nothing to do: vanilla would not start it).</summary>
		Start,
		/// <summary>Players are still in build mode: take them out, hold the start this frame.</summary>
		LeaveBuildMode,
		/// <summary>Build mode is off, a crane view is still being replaced by the chef: hold one more frame.</summary>
		WaitViews
	}

	/// <summary>Upper limit of held day-start frames (then vanilla starts anyway and drops build mode itself).</summary>
	public const int MaxDayStartHold = 60;

	/// <summary>
	/// K (ready) in build mode only readies up: build mode stays while the ready bar fills (and when the
	/// ready is taken back). The frame the day would really start, players still in build mode are
	/// switched to the chef first and the start waits until their views are chefs again; only then
	/// vanilla starts the day (and saves). <paramref name="held"/> = frames already held for this start.
	/// <paramref name="cameraMoving"/>: the host's own camera is still on its way from build mode to the
	/// chef (bounded by the caller in time): the start, whose save is a long frame, waits for it too, so
	/// the 100 ms change is not frozen by that frame. Only for a start that took players out of build mode.
	/// </summary>
	public static DayStartStep DayStart(bool wouldStart, int cranes, int craneViews, int held, bool cameraMoving = false)
	{
		if (!wouldStart || held >= MaxDayStartHold)
		{
			return DayStartStep.Start;
		}
		if (cranes > 0)
		{
			return DayStartStep.LeaveBuildMode;
		}
		if (craneViews > 0)
		{
			return DayStartStep.WaitViews;
		}
		return (held > 0 && cameraMoving) ? DayStartStep.WaitViews : DayStartStep.Start;
	}

	/// <summary>How long a local Tab out of build mode counts as "left" for the camera before the host confirms it (seconds).</summary>
	public const float LeavePredictSeconds = 0.5f;

	/// <summary>
	/// The camera treats build mode as left right at the local Tab press (the host's toggle and the view
	/// swap take another 30-90 ms): only when the press toggles every own crane, while an own crane is
	/// still shown, for at most <see cref="LeavePredictSeconds"/> (a refused toggle goes back to build mode).
	/// </summary>
	public static bool LeavePredicted(bool ownCrane, bool everyCraneToggled, float sincePress)
	{
		return ownCrane && everyCraneToggled && sincePress >= 0f && sincePress < LeavePredictSeconds;
	}

	/// <summary>Longest wait of a day start for the host's camera change out of build mode (seconds).</summary>
	public const float DayStartCameraHold = 0.35f;

	/// <summary>Pure checks of this file; returns the names of failed checks (offline tests and the in-game self-test).</summary>
	public static List<string> SelfCheck()
	{
		List<string> fails = new List<string>();
		void Check(string name, bool ok)
		{
			if (!ok)
			{
				fails.Add(name);
			}
		}
		Check("ids round trip", FormatIds(new[] { 3, -17, 42 }) == "3,-17,42" && string.Join("|", ParseIds("3,-17,42")) == "3|-17|42");
		Check("ids skip junk and duplicates", string.Join("|", ParseIds(" 5, x,5,,7 ")) == "5|7" && ParseIds(null).Count == 0 && ParseIds("").Count == 0);
		Check("press edge", PressEdge(false, true) && !PressEdge(true, true) && !PressEdge(false, false) && !PressEdge(true, false));
		Check("pan speed grows with distance, half of the old speed", PanSpeed(1f) == 2f && PanSpeed(20f) > PanSpeed(10f) && Math.Abs(PanSpeed(20f) - 7f) < 1e-4f);
		Check("auto-enter pref: format / parse round trip", AutoEnterPref.TryParse(AutoEnterPref.Format(3, false), out int apId, out bool apOn) && apId == 3 && !apOn && AutoEnterPref.TryParse(AutoEnterPref.Format(-2, true), out apId, out apOn) && apId == -2 && apOn);
		Check("auto-enter pref: bad payloads refused", !AutoEnterPref.TryParse("FBA1|x|1", out _, out _) && !AutoEnterPref.TryParse("FBS1|3|1", out _, out _) && !AutoEnterPref.TryParse("FBA1|3|2", out _, out _) && !AutoEnterPref.TryParse(null, out _, out _));
		Check("auto-enter pref: known value wins, unknown waits then defaults on", AutoEnterPref.Decide(true, false, 0f) == false && AutoEnterPref.Decide(true, true, 0f) == true && AutoEnterPref.Decide(false, false, 1f) == null && AutoEnterPref.Decide(false, false, AutoEnterPref.UnknownGrace) == true);
		// Screen right = +x, screen up = +z, 10 units/s for 0.5 s.
		var p = Pan(0f, 0f, 0f, 0f, 1f, 0f, 2f, 0f, 0f, 3f, 10f, 0.5f, -100f, 100f, -100f, 100f);
		Check("pan right", Math.Abs(p.x - 5f) < 1e-4f && Math.Abs(p.z) < 1e-4f);
		p = Pan(1f, 1f, 0f, 0f, 0f, 1f, 1f, 0f, 0f, 1f, 10f, 0.5f, -100f, 100f, -100f, 100f);
		Check("pan up", Math.Abs(p.x) < 1e-4f && Math.Abs(p.z - 5f) < 1e-4f);
		p = Pan(0f, 0f, 0f, 0f, -1f, 0f, 1f, 0f, 0f, 1f, 1000f, 1f, -3f, 4f, -2f, 6f);
		Check("pan clamped to lot", Math.Abs(p.x + 3f) < 1e-4f && Math.Abs(p.z) < 1e-4f);
		p = Pan(10f, 10f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 1f, 5f, 1f, -3f, 4f, -2f, 6f);
		Check("pan pulls an outside focus back to the lot", Math.Abs(p.x + 6f) < 1e-4f && Math.Abs(p.z + 4f) < 1e-4f);
		p = Pan(0f, 0f, 2f, 1f, 0f, 0f, 1f, 0f, 0f, 1f, 5f, 1f, 1f, 0f, 1f, 0f);
		Check("pan unbounded without a lot", Math.Abs(p.x - 2f) < 1e-4f && Math.Abs(p.z - 1f) < 1e-4f);
		ConsentQueue q = new ConsentQueue();
		Check("queue: press in build-mode warning waits", q.Step(true, false, new[] { 7 }).Count == 0 && q.Contains(7));
		Check("queue: still waiting while the warning stays", q.Step(true, false, new int[0]).Count == 0 && q.Contains(7));
		List<int> ready = q.Step(false, true, new int[0]);
		Check("queue: readied once when the warning is gone", ready.Count == 1 && ready[0] == 7 && q.Count == 0 && q.Step(false, true, new int[0]).Count == 0);
		q.Step(true, false, new[] { 1 });
		q.Step(true, false, new[] { 1 });
		Check("queue: second press cancels", q.Count == 0 && q.Step(false, true, new int[0]).Count == 0);
		q.Step(true, false, new[] { 2, 3 });
		Check("queue: other warning clears", q.Step(false, false, new int[0]).Count == 0 && q.Count == 0);
		Check("queue: press in ready phase left to vanilla", q.Step(false, true, new[] { 4 }).Count == 0 && q.Count == 0);
		KeyboardRegistry kb = new KeyboardRegistry();
		kb.Mark(5, 10f);
		Check("keyboard registry", kb.IsKeyboard(5, 10f) && kb.IsKeyboard(5, 10f + KeyboardTimeout) && !kb.IsKeyboard(5, 10.1f + KeyboardTimeout) && !kb.IsKeyboard(6, 10f));
		kb.Mark(9, 11f);
		Check("keyboard registry active list", string.Join("|", kb.Active(11f)) == "5|9" && string.Join("|", kb.Active(10.1f + KeyboardTimeout)) == "9");
		KeyboardRegistry remote = new KeyboardRegistry();
		remote.Mark(1, 0f);
		remote.Replace(new[] { 2, 3 }, 1f);
		Check("keyboard registry replace", !remote.IsKeyboard(1, 1f) && remote.IsKeyboard(2, 1f) && remote.IsKeyboard(3, 1f));
		AutoEntry auto = new AutoEntry();
		Check("auto entry once per night", auto.ShouldEnter(1, true) && !auto.ShouldEnter(1, true) && auto.ShouldEnter(2, true) && !auto.ShouldEnter(3, false));
		auto.Reset();
		Check("auto entry again next night", auto.ShouldEnter(1, true));
		AutoEntry nights = new AutoEntry();
		Check("auto entry per day number", nights.ShouldEnter(1, true, 4) && !nights.ShouldEnter(1, true, 4) && nights.ShouldEnter(1, true, 5) && !nights.ShouldEnter(1, true, 5));
		// Reloading the same night (restaurant left and entered again) resets via Reset().
		nights.Reset();
		Check("auto entry after reload of the same night", nights.ShouldEnter(1, true, 5));
		// Ready after build mode: vanilla's "can't be ready" rules still win.
		List<int> allowed = ConsentQueue.Allowed(new[] { 1, 2, 3, 4 }, new HashSet<int> { 2 }, id => id == 3);
		Check("ready filter: holding / captured / unconsenting players stay not ready", string.Join("|", allowed) == "1|4");
		Check("ready filter: no rules", string.Join("|", ConsentQueue.Allowed(new[] { 5 }, null, null)) == "5");
		Check("gamepad hold enters without the HQ upgrade", GamepadHoldEnters(true, false, false, true));
		Check("gamepad hold: vanilla already entered", !GamepadHoldEnters(true, false, true, true));
		Check("gamepad hold: leaving stays left", !GamepadHoldEnters(true, true, false, true));
		Check("gamepad hold: not without hold / outside preparation", !GamepadHoldEnters(false, false, false, true) && !GamepadHoldEnters(true, false, false, false));
		bool carry = false;
		Check("pan carry: start", PanCarry(true, false, false, false, ref carry) == PanStep.Start && !carry);
		Check("pan carry: keep", PanCarry(true, true, false, false, ref carry) == PanStep.Keep);
		Check("pan carry: hold in editor", PanCarry(false, true, true, true, ref carry) == PanStep.Hold && carry && PanCarry(false, false, true, true, ref carry) == PanStep.Hold);
		Check("pan carry: resumes after editor", PanCarry(true, false, false, false, ref carry) == PanStep.Keep && !carry);
		Check("pan carry: reset outside build mode", PanCarry(false, true, false, false, ref carry) == PanStep.Reset && !carry);
		carry = true;
		Check("pan carry: build mode ended under the editor", PanCarry(false, false, false, false, ref carry) == PanStep.Reset && !carry && PanCarry(true, false, false, false, ref carry) == PanStep.Start);
		Check("pan carry: editor opened without build mode", PanCarry(false, false, true, false, ref carry) == PanStep.Reset && !carry);
		Check("day start: nothing to hold when vanilla would not start", DayStart(false, 2, 2, 0) == DayStartStep.Start);
		Check("day start: build mode left first", DayStart(true, 1, 1, 0) == DayStartStep.LeaveBuildMode);
		Check("day start: waits for the chef views", DayStart(true, 0, 1, 1) == DayStartStep.WaitViews);
		Check("day start: starts once everyone is a chef", DayStart(true, 0, 0, 2) == DayStartStep.Start);
		Check("day start: never held forever", DayStart(true, 1, 1, MaxDayStartHold) == DayStartStep.Start && DayStart(true, 0, 1, MaxDayStartHold) == DayStartStep.Start && DayStart(true, 0, 0, MaxDayStartHold, true) == DayStartStep.Start);
		Check("day start: waits for the host camera after leaving build mode", DayStart(true, 0, 0, 2, true) == DayStartStep.WaitViews && DayStart(true, 0, 0, 2, false) == DayStartStep.Start);
		Check("leave predicted: Tab toggling every own crane", LeavePredicted(true, true, 0f) && LeavePredicted(true, true, LeavePredictSeconds - 0.01f));
		Check("leave predicted: not after the window / without a crane / with a crane left out", !LeavePredicted(true, true, LeavePredictSeconds) && !LeavePredicted(false, true, 0f) && !LeavePredicted(true, false, 0f) && !LeavePredicted(true, true, -1f));
		Check("day start: no camera wait without players taken out of build mode", DayStart(true, 0, 0, 0, true) == DayStartStep.Start);
		(float sx, float sy) = StickAxis(0.15f, 0.1f);
		Check("stick: dead zone", sx == 0f && sy == 0f);
		(sx, sy) = StickAxis(1f, 0f);
		Check("stick: full tilt = 1", Math.Abs(sx - 1f) < 1e-4f && Math.Abs(sy) < 1e-6f);
		(sx, sy) = StickAxis(0f, -0.6f);
		Check("stick: half way after the dead zone", Math.Abs(sx) < 1e-6f && Math.Abs(sy + 0.5f) < 1e-4f);
		(sx, sy) = StickAxis(0.9f, 0.9f);
		Check("stick: diagonal never longer than 1", Math.Abs(Math.Sqrt(sx * sx + sy * sy) - 1f) < 1e-4f);
		(sx, sy) = PanInput(1f, 0f, false, 0f, 0f);
		Check("pan input: keys ignored for a crane not driven by the mouse", sx == 0f && sy == 0f);
		(sx, sy) = PanInput(1f, 0f, true, 0f, 0f);
		Check("pan input: keys for the mouse crane", sx == 1f && sy == 0f);
		(sx, sy) = PanInput(0f, 0f, false, -0.5f, 0.25f);
		Check("pan input: stick for any crane", sx == -0.5f && sy == 0.25f);
		(sx, sy) = PanInput(1f, 0f, true, 1f, 0f);
		Check("pan input: keys + stick clamped to 1", Math.Abs(sx - 1f) < 1e-4f && sy == 0f);
		Check("crane alive: marked this frame", CraneAlive(0, true, true, false) && CraneAlive(CraneGraceFrames, false, false, false));
		Check("crane alive: view swapped for the chef ends it at once", !CraneAlive(0, true, false, false) && !CraneAlive(1, true, false, true));
		Check("crane alive: grace frames then over", !CraneAlive(CraneGraceFrames + 1, true, true, false) && !CraneAlive(CraneGraceFrames + 1, false, false, true));
		Check("crane alive: paused crane view stays", CraneAlive(500, true, true, true));
		return fails;
	}
}

/// <summary>
/// "K in build mode = leave build mode, then ready up". Vanilla ignores the ready key while any player
/// is in build mode (the start-day warning "players in build mode" outranks "players not ready" and
/// clears every ready tick), so the press that takes a player out of build mode would be lost. Each
/// start-day warning view keeps one queue: a ready press seen while the build-mode warning is shown is
/// remembered (a second press forgets it again, like the vanilla toggle); as soon as the warning is
/// back to "not ready" / "ready" the remembered players are marked ready, exactly once. Any other
/// warning (popup, post, table size, …) clears the queue, as vanilla clears every ready tick then.
/// Driven only by the view data, so every game instance's copy of the view decides the same.
/// </summary>
public sealed class ConsentQueue
{
	private readonly List<int> Pending = new List<int>();

	public int Count => Pending.Count;

	public bool Contains(int playerId) => Pending.Contains(playerId);

	/// <param name="craneWarning">The view shows the "players in build mode" warning.</param>
	/// <param name="readyPhase">The view shows "not ready" / "ready" (vanilla handles ready presses itself).</param>
	/// <param name="pressed">Players whose ready key was pressed in this update.</param>
	/// <returns>Players to mark ready now (empty most of the time).</returns>
	public List<int> Step(bool craneWarning, bool readyPhase, IEnumerable<int> pressed)
	{
		List<int> result = new List<int>();
		if (craneWarning)
		{
			foreach (int id in pressed)
			{
				if (!Pending.Remove(id))
				{
					Pending.Add(id);
				}
			}
			return result;
		}
		if (readyPhase)
		{
			result.AddRange(Pending);
		}
		Pending.Clear();
		return result;
	}

	/// <summary>
	/// Vanilla's "can't be ready" rules applied to the players readied after leaving build mode:
	/// <paramref name="clearReady"/> = the view's <c>ClearReadyState</c> (players holding an appliance),
	/// <paramref name="blocked"/> = input captured / unconsenting / in a local menu.
	/// </summary>
	public static List<int> Allowed(IEnumerable<int> ready, ICollection<int> clearReady, Func<int, bool> blocked)
	{
		List<int> result = new List<int>();
		foreach (int id in ready)
		{
			if ((clearReady != null && clearReady.Contains(id)) || (blocked != null && blocked(id)))
			{
				continue;
			}
			result.Add(id);
		}
		return result;
	}
}

/// <summary>Host: which player ids are played with keyboard + mouse (heartbeats from every game instance).</summary>
public sealed class KeyboardRegistry
{
	private readonly Dictionary<int, float> Seen = new Dictionary<int, float>();

	public void Mark(int playerId, float now)
	{
		Seen[playerId] = now;
	}

	public bool IsKeyboard(int playerId, float now)
	{
		return Seen.TryGetValue(playerId, out float t) && now - t <= CraneMath.KeyboardTimeout && now >= t - 1f;
	}

	/// <summary>Ids seen within the timeout, sorted.</summary>
	public List<int> Active(float now)
	{
		List<int> ids = new List<int>();
		foreach (KeyValuePair<int, float> kv in Seen)
		{
			if (IsKeyboard(kv.Key, now))
			{
				ids.Add(kv.Key);
			}
		}
		ids.Sort();
		return ids;
	}

	/// <summary>The set becomes exactly <paramref name="ids"/>, seen now (a host push on a client).</summary>
	public void Replace(IEnumerable<int> ids, float now)
	{
		Seen.Clear();
		foreach (int id in ids)
		{
			Seen[id] = now;
		}
	}

	public void Clear()
	{
		Seen.Clear();
	}
}

/// <summary>
/// Host: every player enters build mode once per preparation phase (also players who join later that
/// night). Bound to the day number (<c>SDay</c>) and reset whenever the restaurant is left or entered
/// again (e.g. a save reloaded at night), so a new or reloaded night always starts in build mode.
/// </summary>
/// <summary>
/// Per-player "start preparation in build mode" (user 2026-12-14): each game instance reports its own setting for each
/// of its local players to the host ("FBA1|3|0" = player 3 does not want it), which decides per player.
/// </summary>
public static class AutoEnterPref
{
	public const string Op = "crane.auto";

	public const string Tag = "FBA1";

	/// <summary>Seconds between repeats of an unchanged value (a host still learns it after a lost message).</summary>
	public const float RepeatSeconds = 1f;

	/// <summary>A player the host has not heard from is decided after this many seconds (then the default: on).</summary>
	public const float UnknownGrace = 3f;

	public const bool Default = true;

	public static string Format(int playerId, bool on)
	{
		return Tag + "|" + playerId.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + (on ? "1" : "0");
	}

	public static bool TryParse(string text, out int playerId, out bool on)
	{
		playerId = 0;
		on = Default;
		if (string.IsNullOrEmpty(text) || text.Length > 40)
		{
			return false;
		}
		string[] p = text.Split('|');
		if (p.Length != 3 || p[0] != Tag || (p[2] != "0" && p[2] != "1") || !int.TryParse(p[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out playerId))
		{
			playerId = 0;
			return false;
		}
		on = p[2] == "1";
		return true;
	}

	/// <summary>Host: enter build mode for this player now (true), not this phase (false), or wait for its value (null).</summary>
	public static bool? Decide(bool known, bool value, float secondsSinceFirstSeen)
	{
		if (known)
		{
			return value;
		}
		return secondsSinceFirstSeen >= UnknownGrace ? Default : (bool?)null;
	}
}

public sealed class AutoEntry
{
	private readonly HashSet<int> Done = new HashSet<int>();

	private int Night = int.MinValue;

	public int Count => Done.Count;

	/// <summary>True exactly once per player and preparation phase (<paramref name="night"/> = day number).</summary>
	public bool ShouldEnter(int playerId, bool preparation, int night = 0)
	{
		if (!preparation)
		{
			return false;
		}
		if (night != Night)
		{
			Done.Clear();
			Night = night;
		}
		return Done.Add(playerId);
	}

	/// <summary>True while <see cref="ShouldEnter"/> would still answer true for this player and phase (no side effect).</summary>
	public bool Pending(int playerId, bool preparation, int night = 0)
	{
		return preparation && !(night == Night && Done.Contains(playerId));
	}

	/// <summary>Called whenever the preparation phase is over (day, outside the restaurant, restaurant entered again).</summary>
	public void Reset()
	{
		Done.Clear();
		Night = int.MinValue;
	}
}
