namespace RestaurantFreeBuild.Softcore;

/// <summary>
/// Pure logic of softcore mode (no Unity / game references, also compiled by tests/SoftcoreTests).
/// Vanilla: <c>CheckGameOverFromLife.RescuedByDay</c> offers "retry this day" when
/// <c>SDay.Day &lt;= 3</c>; softcore raises that limit so every day can be retried.
/// </summary>
public static class SoftcoreRules
{
	/// <summary>PreferenceSystem key of the option (host's value is authoritative).</summary>
	public const string Key = "softcoreMode";

	public const bool Default = false;

	/// <summary>The constant in vanilla <c>RescuedByDay</c>: days 1–3 can be retried.</summary>
	public const int VanillaLastRetryDay = 3;

	/// <summary>Request op (client → host) and push topic (host → everyone).</summary>
	public const string SetOp = "fb.softcore.set";

	public const string Topic = "fb.softcore";

	/// <summary>Seconds between host pushes, and how long a pushed value stays valid.</summary>
	public const float PushInterval = 2f;

	public const float HostValueTtl = 10f;

	/// <summary>A client's change waits this long for the host's confirmation before the host value wins again.</summary>
	public const float RequestTimeout = 5f;

	/// <summary>
	/// The client must be out of the host's game this long before its own value is restored
	/// (scene changes briefly drop the channel; without this the option would flip twice per change).
	/// </summary>
	public const float LeaveGrace = 5f;

	/// <summary>Replaces the constant 3 in <c>SDay.Day &lt;= 3</c>.</summary>
	public static int LastRetryDay(bool softcore) => softcore ? int.MaxValue : VanillaLastRetryDay;

	/// <summary>Whether a loss on <paramref name="day"/> offers the vanilla retry popup.</summary>
	public static bool OffersRetry(int day, bool softcore) => day <= LastRetryDay(softcore);

	public static string Encode(bool on) => on ? "on" : "off";

	/// <summary>Parses a payload; null when it is neither "on" nor "off".</summary>
	public static bool? Decode(string payload)
	{
		return payload switch
		{
			"on" => true,
			"off" => false,
			_ => null,
		};
	}

	/// <summary>
	/// Start-up: <paramref name="backup"/> is the player's own value saved while mirroring a host
	/// (the game was closed while in someone else's game). Returns the value to write back, or null.
	/// </summary>
	public static bool? StartupRestore(string backup, bool local)
	{
		bool? own = Decode(backup);
		return own.HasValue && own.Value != local ? own : null;
	}
}

/// <summary>What <see cref="SoftcoreMirror.Step"/> asks the caller to do.</summary>
public struct SoftcoreAction
{
	/// <summary>Write this value into the local option (so the menu shows the host's value).</summary>
	public bool? SetLocal;

	/// <summary>Ask the host to switch to this value.</summary>
	public bool? Request;

	/// <summary>Persist the player's own value (mirroring started; survives quitting while in a host's game).</summary>
	public bool? SaveOwn;

	/// <summary>Delete the persisted own value (mirroring ended).</summary>
	public bool ClearOwn;

	public bool IsNone => !SetLocal.HasValue && !Request.HasValue && !SaveOwn.HasValue && !ClearOwn;
}

/// <summary>
/// Client side of the host-authoritative option. While connected to someone else's game the local
/// option mirrors the host's value; toggling it sends a request to the host. When the client is no
/// longer in someone else's game (for <see cref="SoftcoreRules.LeaveGrace"/> seconds), the player's own
/// value is put back. PreferenceSystem saves every write, so the own value is also persisted
/// (<see cref="SoftcoreAction.SaveOwn"/>) and restored at start-up if the game was closed while mirroring.
/// </summary>
public sealed class SoftcoreMirror
{
	private bool Mirroring;

	private bool Own;

	/// <summary>Value this class last saw in / wrote to the local option.</summary>
	private bool Shown;

	private bool? Requested;

	private float RequestedAt;

	private float? LeftAt;

	public bool IsMirroring => Mirroring;

	/// <param name="remoteGame">Connected to a game hosted by another player.</param>
	/// <param name="host">Host's fresh value, or null when unknown (not received yet / stale).</param>
	/// <param name="local">Current value of the local option.</param>
	/// <param name="now">Time in seconds (for the request timeout).</param>
	public SoftcoreAction Step(bool remoteGame, bool? host, bool local, float now)
	{
		SoftcoreAction action = default;
		if (!remoteGame)
		{
			if (!Mirroring)
			{
				return action;
			}
			if (local != Shown)
			{
				// The player changed the option after leaving: that is their own value now.
				EndMirroring();
				action.ClearOwn = true;
				return action;
			}
			LeftAt ??= now;
			if (now - LeftAt.Value < SoftcoreRules.LeaveGrace)
			{
				return action;
			}
			EndMirroring();
			action.ClearOwn = true;
			if (local != Own)
			{
				action.SetLocal = Own;
			}
			return action;
		}
		LeftAt = null;
		if (!host.HasValue)
		{
			// Host value not known yet (or the host runs a version without softcore): change nothing.
			return action;
		}
		if (!Mirroring)
		{
			Mirroring = true;
			Own = local;
			Shown = local;
			action.SaveOwn = local;
		}
		if (local != Shown)
		{
			// The player toggled the option: that is a request to the host.
			Shown = local;
			Requested = local;
			RequestedAt = now;
			action.Request = local;
			return action;
		}
		if (Requested.HasValue)
		{
			if (host.Value == Requested.Value || now - RequestedAt > SoftcoreRules.RequestTimeout)
			{
				Requested = null;
			}
			else
			{
				return action;
			}
		}
		if (host.Value != local)
		{
			Shown = host.Value;
			action.SetLocal = host.Value;
		}
		return action;
	}

	private void EndMirroring()
	{
		Mirroring = false;
		Requested = null;
		LeftAt = null;
	}
}
