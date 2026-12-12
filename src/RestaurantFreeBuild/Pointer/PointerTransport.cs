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
/// straight into <see cref="PointerRegistry"/>; clients send it through a request channel.
/// MERGE NOTE: when main's generic client->host request router lands, replace
/// <see cref="PointerNet.ClientTransport"/> with an adapter that sends <see cref="PointerWire.Format"/>
/// through that router and calls <see cref="PointerNet.Receive"/> on the host; the carrier channel
/// below can then be deleted.
/// </summary>
public interface IPointerTransport
{
	void Publish(PointerState state);
}

public static class PointerNet
{
	public static IPointerTransport HostTransport = new LocalPointerTransport();

	public static IPointerTransport ClientTransport = new CarrierPointerTransport();

	/// <summary>Stable id for the carrier view type (high bit range so it cannot collide with vanilla ViewType values).</summary>
	public static readonly ViewType ChannelViewType = (ViewType)StableId("RestaurantFreeBuild.Pointer.Channel.v1");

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

	/// <summary>Host side: a pointer message arrived (from any transport).</summary>
	public static void Receive(string payload)
	{
		if (PointerWire.TryParse(payload, out var state))
		{
			PointerRegistry.Set(state, Time.realtimeSinceStartup);
		}
	}

	private static int StableId(string s)
	{
		uint h = 2166136261u;
		foreach (char c in s)
		{
			h ^= c;
			h *= 16777619;
		}
		return (int)(h | 0x40000000u) & int.MaxValue;
	}
}

public sealed class LocalPointerTransport : IPointerTransport
{
	public void Publish(PointerState state)
	{
		PointerRegistry.Set(state, Time.realtimeSinceStartup);
	}
}

/// <summary>Client: rate-limited (20 Hz on change, 2 Hz heartbeat) sends through the carrier view.</summary>
public sealed class CarrierPointerTransport : IPointerTransport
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
		if (PointerChannelView.Enqueue(state.PlayerId, PointerWire.Format(state)))
		{
			LastSent[state.PlayerId] = (state, now);
		}
	}
}

/// <summary>HandleType marker: routes the carrier's responses to <see cref="PointerRequestHandler"/>.</summary>
public sealed class PointerRequestChannel
{
}

public struct SPointerChannel : IComponentData, IModComponent
{
}

/// <summary>Host: makes sure the singleton carrier entity (and thus a view on every player) exists.</summary>
[AlwaysUpdateSystem]
public class EnsurePointerChannel : GenericSystemBase, IModSystem
{
	private EntityQuery Channel;

	protected override void Initialise()
	{
		base.Initialise();
		Channel = GetEntityQuery(typeof(SPointerChannel));
	}

	protected override void OnUpdate()
	{
		if (!PointerNet.Simulates(base.World) || !Channel.IsEmptyIgnoreFilter)
		{
			return;
		}
		Entity entity = base.EntityManager.CreateEntity(typeof(SPointerChannel), typeof(CDoNotPersist), typeof(CPersistThroughSceneChanges));
		base.EntityManager.AddComponentData(entity, new CRequiresView
		{
			Type = PointerNet.ChannelViewType,
			ViewMode = ViewMode.World
		});
		base.EntityManager.AddComponentData(entity, new CPosition(Vector3.zero));
	}
}

/// <summary>Everyone: prefab for the carrier view type.</summary>
public static class PointerChannelPrefabPatch
{
	private static GameObject Prefab;

	public static bool Prefix(ViewType __0, ref GameObject __result)
	{
		if (__0 != PointerNet.ChannelViewType)
		{
			return true;
		}
		if (Prefab == null)
		{
			Prefab = new GameObject("FreeBuild PointerChannel (template)");
			Prefab.AddComponent<PointerChannelView>();
			UnityEngine.Object.DontDestroyOnLoad(Prefab);
		}
		__result = Prefab;
		return false;
	}
}

/// <summary>
/// The carrier view. Requests travel as vanilla <see cref="NameplateView.ResponseData"/> (a type the
/// game's AOT serializer knows) but are routed by <see cref="ResponseType"/> to our own handler,
/// so the vanilla restaurant-rename handler is not touched.
/// </summary>
public class PointerChannelView : ResponsiveObjectView<AchievementDistributionView.ViewData, NameplateView.ResponseData>
{
	public static PointerChannelView Current;

	private static readonly Dictionary<int, string> Pending = new Dictionary<int, string>();

	private static readonly Queue<int> Order = new Queue<int>();

	public override Type ResponseType => typeof(PointerRequestChannel);

	public static bool Enqueue(int playerId, string payload)
	{
		if (Current == null)
		{
			return false;
		}
		if (!Pending.ContainsKey(playerId))
		{
			if (Order.Count > 16)
			{
				return false;
			}
			Order.Enqueue(playerId);
		}
		Pending[playerId] = payload;
		return true;
	}

	public override void Initialise()
	{
		base.Initialise();
		Current = this;
	}

	protected override void OnDestroy()
	{
		if (Current == this)
		{
			Current = null;
		}
		base.OnDestroy();
	}

	public override bool HasStateUpdate(out IResponseData state)
	{
		state = null;
		if (Current != this)
		{
			return false;
		}
		while (Order.Count > 0)
		{
			int id = Order.Dequeue();
			if (Pending.TryGetValue(id, out var payload))
			{
				Pending.Remove(id);
				state = new NameplateView.ResponseData
				{
					NewName = payload
				};
				return true;
			}
		}
		return false;
	}

	protected override void UpdateData(AchievementDistributionView.ViewData data)
	{
	}
}

/// <summary>
/// Host: receives pointer messages. Implements IHandleStateUpdates directly (not
/// ResponsiveViewSystemBase) so it does not replace the vanilla NameplateView handler.
/// Player id is trusted (co-op): each player sends their own chef's id.
/// </summary>
public class PointerRequestHandler : GenericSystemBase, IModSystem, IHandleStateUpdates
{
	public Type HandleType => typeof(PointerRequestChannel);

	public void HandleStateUpdate(ViewIdentifier view_source, IResponseData status)
	{
		if (status is NameplateView.ResponseData response && !string.IsNullOrEmpty(response.NewName))
		{
			PointerNet.Receive(response.NewName);
		}
	}

	protected override void OnUpdate()
	{
	}
}
