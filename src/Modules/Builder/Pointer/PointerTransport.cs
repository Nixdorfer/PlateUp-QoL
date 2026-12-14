using System;
using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using KitchenMods;
using Unity.Entities;
using UnityEngine;

namespace RestaurantFreeBuild.Pointer;

/// <summary>
/// How a player's pointer state reaches the simulating host. The host and single player write
/// straight into <see cref="PointerRegistry"/>; clients send <see cref="PointerWire.Format"/> as a
/// fire-and-forget <see cref="NetChannel.Notify"/> on op <see cref="PointerNet.Op"/> (the shared
/// FreeBuild request channel); the host's handler calls <see cref="PointerNet.Receive"/>.
/// </summary>
public interface IPointerTransport
{
	void Publish(PointerState state);
}

public static class PointerNet
{
	public static IPointerTransport HostTransport = new LocalPointerTransport();

	public static IPointerTransport ClientTransport = new ChannelPointerTransport();

	/// <summary>Request-channel op carrying pointer state (client → host, no reply).</summary>
	public const string Op = "ptr.state";

	private static bool HandlerRegistered;

	/// <summary>Registers the host-side handler on the shared request channel (every player, at load).</summary>
	public static void RegisterHandler()
	{
		if (HandlerRegistered)
		{
			return;
		}
		HandlerRegistered = true;
		NetChannel.RegisterHandler(Op, delegate(NetRequest request)
		{
			Receive(request.Payload, request.Sender);
		});
	}

	public static World GameWorld
	{
		get
		{
			GameCreator creator = Session.GameCreator;
			World world = creator != null ? creator.CurrentWorld : null;
			if (world == null || !world.IsCreated)
			{
				world = World.DefaultGameObjectInjectionWorld;
			}
			return world != null && world.IsCreated ? world : null;
		}
	}

	/// <summary>True on the host and in single player: only those worlds run the simulation (PlayerManager).</summary>
	public static bool IsSimulating => Simulates(GameWorld);

	public static bool Simulates(World world)
	{
		return world != null && world.IsCreated && world.GetExistingSystem<PlayerManager>() != null;
	}

	public static void Publish(PointerState state)
	{
		(IsSimulating ? HostTransport : ClientTransport).Publish(state);
	}

	/// <summary>Seconds of silence after which another sender may take over a player id.</summary>
	public const float OwnerTimeout = 30f;

	private static readonly Dictionary<int, (string sender, float time)> Owners = new Dictionary<int, (string, float)>();

	/// <summary>
	/// Trust on first use: the first channel sender (or the host itself) that reports a player id
	/// owns it until it is silent for <see cref="OwnerTimeout"/>. Stops one game instance from
	/// overwriting another player's pointer/arm settings by mistake. Sender ids are self-reported,
	/// so this is not a defence against a modified client (see ARCHITECTURE.md, trust model).
	/// </summary>
	public static bool Claim(int playerId, string sender, float now)
	{
		if (sender == null)
		{
			return true;
		}
		if (Owners.TryGetValue(playerId, out var owner) && owner.sender != sender && now - owner.time < OwnerTimeout)
		{
			return false;
		}
		Owners[playerId] = (sender, now);
		return true;
	}

	/// <summary>Host side: a pointer message arrived (from any transport).</summary>
	public static void Receive(string payload, string sender = null)
	{
		float now = Time.realtimeSinceStartup;
		if (PointerWire.TryParse(payload, out var state) && Claim(state.PlayerId, sender, now))
		{
			PointerRegistry.Set(state, now);
		}
	}
}

public sealed class LocalPointerTransport : IPointerTransport
{
	public void Publish(PointerState state)
	{
		float now = Time.realtimeSinceStartup;
		PointerNet.Claim(state.PlayerId, NetChannel.LocalSender, now);
		PointerRegistry.Set(state, now);
	}
}

/// <summary>
/// Client: rate-limited (20 Hz on change, 2 Hz heartbeat) notifications on the shared request
/// channel, coalesced per player so only the newest state waits for the next network tick.
/// </summary>
public sealed class ChannelPointerTransport : IPointerTransport
{
	private readonly Dictionary<int, (PointerState state, float time)> LastSent = new Dictionary<int, (PointerState, float)>();

	public void Publish(PointerState state)
	{
		float now = Time.realtimeSinceStartup;
		if (LastSent.TryGetValue(state.PlayerId, out var last))
		{
			bool changed = !state.SameTargetAs(last.state);
			if ((!changed || now - last.time < 0.05f) && now - last.time < 0.5f)
			{
				return;
			}
		}
		if (NetChannel.Notify(PointerNet.Op, PointerWire.Format(state), state.PlayerId.ToString(System.Globalization.CultureInfo.InvariantCulture)))
		{
			LastSent[state.PlayerId] = (state, now);
		}
	}
}
