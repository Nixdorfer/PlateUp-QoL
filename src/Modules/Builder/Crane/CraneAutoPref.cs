using System.Collections.Generic;
using PlateUpQoL.Builder.Pointer;
using UnityEngine;

namespace PlateUpQoL.Builder.Crane;

/// <summary>
/// "Start preparation in build mode" per player (user 2026-12-14; was the host's value for everyone). Each game
/// instance reports its own F1 value (builder.buildMode.autoEnter) for each local player to the host on the request
/// channel (op <see cref="AutoEnterPref.Op"/>, fire-and-forget, on change and once a second, like the item swap
/// preference); the host and single player write it straight into the table. <see cref="CraneModeSystem"/> asks
/// <see cref="Decide"/> once per player and preparation phase.
/// </summary>
public static class CraneAutoPref
{
	/// <summary>Self-test override of this instance's own value (null = the setting).</summary>
	public static bool? TestLocal;

	/// <summary>Host: player id -> that player's value.</summary>
	private static readonly Dictionary<int, bool> Players = new Dictionary<int, bool>();

	/// <summary>Host: when the host first saw a player in a preparation phase (unknown value: wait a little).</summary>
	private static readonly Dictionary<int, float> FirstSeen = new Dictionary<int, float>();

	/// <summary>Client: last value sent per local player and when.</summary>
	private static readonly Dictionary<int, (bool on, float time)> Sent = new Dictionary<int, (bool, float)>();

	private static bool _registered;

	/// <summary>This game instance's own value.</summary>
	public static bool LocalEnabled => TestLocal ?? (global::PlateUpQoL.Core.Settings.Registry.BuilderSettings.BuildModeAutoEnter?.Value ?? AutoEnterPref.Default);

	public static void RegisterHandler()
	{
		if (_registered)
		{
			return;
		}
		_registered = true;
		NetChannel.RegisterHandler(AutoEnterPref.Op, delegate(NetRequest request)
		{
			Receive(request.Payload, request.Sender);
		});
	}

	/// <summary>Host: a client's value. The sender must own the player id (same rule as its pointer state).</summary>
	public static void Receive(string payload, string sender)
	{
		if (AutoEnterPref.TryParse(payload, out int id, out bool on) && PointerNet.Claim(id, sender, Time.realtimeSinceStartup))
		{
			Players[id] = on;
		}
	}

	/// <summary>Every frame, for each local player of this instance (with the pointer state publish).</summary>
	public static void PublishLocal(int playerId)
	{
		bool on = LocalEnabled;
		if (PointerNet.IsSimulating)
		{
			Players[playerId] = on;
			return;
		}
		float now = Time.realtimeSinceStartup;
		if (Sent.TryGetValue(playerId, out var last) && last.on == on && now - last.time < AutoEnterPref.RepeatSeconds && now >= last.time)
		{
			return;
		}
		if (NetChannel.Notify(AutoEnterPref.Op, AutoEnterPref.Format(playerId, on), "auto" + playerId.ToString(System.Globalization.CultureInfo.InvariantCulture)))
		{
			Sent[playerId] = (on, now);
		}
	}

	/// <summary>Host: true = put this player into build mode now, false = not this phase, null = its value has not arrived yet.</summary>
	public static bool? Decide(int playerId)
	{
		float now = Time.realtimeSinceStartup;
		if (!FirstSeen.TryGetValue(playerId, out float first))
		{
			FirstSeen[playerId] = first = now;
		}
		bool known = Players.TryGetValue(playerId, out bool value);
		return AutoEnterPref.Decide(known, value, now - first);
	}

	/// <summary>Host: the value the host has for a player (null = never heard; self-test).</summary>
	public static bool? Known(int playerId) => Players.TryGetValue(playerId, out bool on) ? on : (bool?)null;
}
