using System.Collections.Generic;
using RestaurantFreeBuild.Pointer;
using UnityEngine;

namespace RestaurantFreeBuild.ItemSwap;

/// <summary>
/// The swap's single enable flag, per player. Each game instance reads its own value (for now a
/// PreferenceSystem toggle on FreeBuild's "Pointer &amp; interaction" options page, key
/// <see cref="ItemSwapRules.OptionKey"/>, default on) and reports it for each of its local players to the
/// host, which runs the swap: the host and single player write it straight into the table, clients send
/// <see cref="ItemSwapRules.FormatPref"/> on the request channel (op <see cref="ItemSwapRules.PrefOp"/>,
/// fire-and-forget, on change and once a second). A player the host has not heard from gets the default.
/// Porting: replace <see cref="LocalEnabled"/>'s source with the new settings menu, nothing else reads it.
/// </summary>
public static class ItemSwapSettings
{
	/// <summary>Self-test override of every player's value (null = the per-player values).</summary>
	public static bool? TestEnabled;

	/// <summary>Self-test override of this instance's own option (null = the stored option).</summary>
	public static bool? TestLocal;

	/// <summary>This game instance's own option value.</summary>
	public static bool LocalEnabled => TestLocal ?? Options.PointerOptions.GetOption(ItemSwapRules.OptionKey, ItemSwapRules.DefaultOn);

	/// <summary>Host: player id -> that player's own value.</summary>
	private static readonly Dictionary<int, bool> Players = new Dictionary<int, bool>();

	/// <summary>Client: last value sent per local player and when.</summary>
	private static readonly Dictionary<int, (bool on, float time)> Sent = new Dictionary<int, (bool, float)>();

	private static bool HandlerRegistered;

	/// <summary>Host: does the swap apply to this player's chef?</summary>
	public static bool EnabledFor(int playerId)
	{
		if (TestEnabled.HasValue)
		{
			return TestEnabled.Value;
		}
		bool known = Players.TryGetValue(playerId, out bool sent);
		return ItemSwapRules.EffectivePref(known, sent);
	}

	/// <summary>Registers the host-side handler on the shared request channel (every player, at load).</summary>
	public static void RegisterHandler()
	{
		if (HandlerRegistered)
		{
			return;
		}
		HandlerRegistered = true;
		NetChannel.RegisterHandler(ItemSwapRules.PrefOp, delegate(NetRequest request)
		{
			Receive(request.Payload, request.Sender);
		});
	}

	/// <summary>Host: a client's value arrived. The sender must own the player id (same rule as its pointer state).</summary>
	public static void Receive(string payload, string sender)
	{
		if (ItemSwapRules.TryParsePref(payload, out int id, out bool on) && PointerNet.Claim(id, sender, Time.realtimeSinceStartup))
		{
			Players[id] = on;
		}
	}

	/// <summary>Every frame, for each local player of this instance (called with the pointer state publish).</summary>
	public static void PublishLocal(int playerId)
	{
		bool on = LocalEnabled;
		if (PointerNet.IsSimulating)
		{
			Players[playerId] = on;
			return;
		}
		float now = Time.realtimeSinceStartup;
		if (Sent.TryGetValue(playerId, out var last) && last.on == on && now - last.time < ItemSwapRules.PrefRepeatSeconds && now >= last.time)
		{
			return;
		}
		if (NetChannel.Notify(ItemSwapRules.PrefOp, ItemSwapRules.FormatPref(playerId, on), "swap" + playerId.ToString(System.Globalization.CultureInfo.InvariantCulture)))
		{
			Sent[playerId] = (on, now);
		}
	}

	/// <summary>Self-test: the value the host currently has for a player (null = never heard).</summary>
	public static bool? Known(int playerId) => Players.TryGetValue(playerId, out bool on) ? on : (bool?)null;
}
