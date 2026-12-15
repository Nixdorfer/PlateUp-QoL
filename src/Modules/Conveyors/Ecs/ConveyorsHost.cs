using System;
using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Conveyors.Gdo;
using PlateUpQoL.Conveyors.Logic;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Interact;
using PlateUpQoL.Core.Net;
using Unity.Entities;
using Unity.Mathematics;

namespace PlateUpQoL.Conveyors.Ecs;

/// <summary>
/// Host side of the conveyor windows (design §2 B, conveyors.md §3.1):
/// <list type="bullet">
/// <item>the ping handler "conv" (WP10 router): an L press on a smart grabber (<c>GrabSpecificType</c>) or a corner grabber
/// (<c>CConveyPushRotatable</c>, so also the smart corner) takes the ping (the vanilla info card does not open for it) and sends
/// the conveyor's state + the run's relevant items to the pinging player; gamepad players keep the vanilla ping (no mouse);</item>
/// <item><c>conv.set</c>: a player's filter / direction change, checked against the tile's occupant and written into the vanilla
/// components (<c>CConveyPushItems.SpecificType / SpecificComponents</c>, <c>CPosition.Rotation</c> + <c>CConveyPushRotatable.Target</c>).
/// The vanilla view sync shows it to everyone; the vanilla save keeps it.</item>
/// </list>
/// </summary>
public static class ConveyorsHost
{
	public const string PingKind = "conv";

	/// <summary>Below the self-test handlers of other suites (1000).</summary>
	public const int PingPriority = 100;

	/// <summary>Last apply result on this host (self-test / log).</summary>
	public static string LastApply = "";

	public static int Applied { get; private set; }

	public static void Register()
	{
		QolPingRouter.Register(ModuleIds.Conveyors, PingKind, PingPriority, Matches, Open);
		QolNet.RegisterHandler(ModuleIds.Conveyors, QolNetTopics.ConvSet, HandleSet);
	}

	/// <summary>True for a grabber the windows handle: smart (filter) or corner (direction).</summary>
	public static bool IsHandled(EntityContext ctx, Entity e)
	{
		if (e == Entity.Null || !ctx.Require(e, out CConveyPushItems push))
		{
			return false;
		}
		return push.GrabSpecificType || ctx.Has<CConveyPushRotatable>(e);
	}

	private static bool Matches(EntityContext ctx, Entity target, IntVector3 tile)
	{
		// The windows need the mouse: a local gamepad player keeps the vanilla ping (design Q2).
		return !QolPingRouter.LastViaGamepad && IsHandled(ctx, target);
	}

	private static string Open(EntityContext ctx, Entity player, Entity target, IntVector3 tile)
	{
		EntityManager? em = ConveyorsHostSystem.Instance?.EntityManager;
		return ConveyorWire.FormatState(StateOf(ctx, em, target));
	}

	/// <summary>The state the window opens with. <paramref name="em"/> null = no relevant list (the client lists every item).</summary>
	public static ConveyorState StateOf(EntityContext ctx, EntityManager? em, Entity e)
	{
		ConveyorState s = new ConveyorState();
		if (ctx.Require(e, out CAppliance app))
		{
			s.Appliance = app.ID;
		}
		CConveyPushItems push = ctx.Get<CConveyPushItems>(e);
		s.Smart = push.GrabSpecificType;
		s.Filter = push.SpecificType;
		s.FilterComps = push.SpecificType != 0 && push.SpecificComponents.Count > 0 ? push.SpecificComponents.AsArray() : new int[0];
		if (ctx.Require(e, out CConveyPushRotatable rot))
		{
			s.Rotatable = true;
			s.Target = (int)rot.Target;
		}
		if (ctx.Require(e, out CPosition pos))
		{
			float3 fwd = math.mul(pos.Rotation, new float3(0f, 0f, 1f));
			s.Facing = CornerMath.FacingFromForward(fwd.x, fwd.z);
		}
		if (s.Smart)
		{
			if (em.HasValue)
			{
				try
				{
					s.Relevant = ConveyorCatalog.Relevant(em.Value);
				}
				catch (Exception ex)
				{
					ConveyorsModule.Warn("relevant items failed: " + ex.Message);
					s.Truncated = true;
				}
			}
			else
			{
				s.Truncated = true;
			}
			if (s.Relevant.Count == 0)
			{
				s.Truncated = true;
			}
		}
		return s;
	}

	private static void HandleSet(QolNetRequest req)
	{
		if (!ConveyorWire.TryParseSet(req.Payload, out ConveyorSet set, out string error))
		{
			req.Reply(ok: false, null, error);
			return;
		}
		ConveyorsHostSystem host = ConveyorsHostSystem.Instance;
		if (host == null)
		{
			req.Reply(ok: false, null, "no game");
			return;
		}
		string err = Apply(host.EntityManager, host.HostTiles, set);
		if (err != null)
		{
			req.Reply(ok: false, null, err);
			return;
		}
		req.Reply(ok: true, "");
	}

	/// <summary>
	/// Writes a change into the conveyor on (X, Z). Null = done, else a reason ("gone", "not-smart", "not-corner", "bad-item",
	/// "bad-direction"). Filter 0 clears (needs the view fix, <see cref="ConveyItemsViewClearPatch"/>). A direction change resets the
	/// grab / push progress (as vanilla ResetConveyorsAtNight), so nothing jumps mid-move.
	/// </summary>
	public static string Apply(EntityManager em, TileManager tiles, ConveyorSet set)
	{
		Entity e = tiles != null ? tiles.GetOccupant(new IntVector3(set.X, 0, set.Z)) : Entity.Null;
		if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<CConveyPushItems>(e))
		{
			return Done("gone", set);
		}
		CConveyPushItems push = em.GetComponentData<CConveyPushItems>(e);
		if (set.HasFilter)
		{
			if (!push.GrabSpecificType)
			{
				return Done("not-smart", set);
			}
			if (set.Filter != 0)
			{
				GameData data = GameData.Main;
				if (data == null || !data.TryGet<Item>(set.Filter, out Item _, warn_if_fail: false))
				{
					return Done("bad-item", set);
				}
				foreach (int c in set.FilterComps)
				{
					if (!data.TryGet<Item>(c, out Item _, warn_if_fail: false))
					{
						return Done("bad-item", set);
					}
				}
			}
		}
		int facing = 0;
		int target = CornerMath.OrientUp;
		if (set.HasDirection && (!em.HasComponent<CConveyPushRotatable>(e) || !CornerMath.TryFromInOut(set.Input, set.Output, out facing, out target)))
		{
			return Done(em.HasComponent<CConveyPushRotatable>(e) ? "bad-direction" : "not-corner", set);
		}
		if (set.HasFilter)
		{
			push.SpecificType = set.Filter;
			push.SpecificComponents = set.Filter == 0 ? default(ItemList) : new ItemList(new List<int>(set.FilterComps));
		}
		if (set.HasDirection)
		{
			CPosition pos = em.GetComponentData<CPosition>(e);
			pos.Rotation = quaternion.RotateY(CornerMath.YawRadians(facing));
			em.SetComponentData(e, pos);
			em.SetComponentData(e, new CConveyPushRotatable { Target = (Orientation)target });
			push.Progress = 0f;
			push.State = CConveyPushItems.ConveyState.None;
		}
		em.SetComponentData(e, push);
		Applied++;
		return Done(null, set);
	}

	private static string Done(string error, ConveyorSet set)
	{
		LastApply = (error ?? "ok") + " " + ConveyorWire.FormatSet(set);
		return error;
	}
}

/// <summary>
/// Host system of the conveyors module: gives the ping / request handlers the world (<see cref="Instance"/>), and keeps the smart
/// corner grabber in the shop and in the vanilla upgrade lists only while the module is on (off = vanilla shop; placed ones keep
/// working like any appliance). Hot: a gate change asks the vanilla shop builder to rebuild its options.
/// </summary>
public class ConveyorsHostSystem : GenericSystemBase, IModSystem
{
	public static ConveyorsHostSystem Instance { get; private set; }

	private bool? _shopOn;

	/// <summary>Shop rebuild requests sent after a gate change (self-test: the hot path really ran).</summary>
	public static int ShopRebuilds { get; private set; }

	internal TileManager HostTiles => TileManager;

	protected override void Initialise()
	{
		base.Initialise();
		Instance = this;
	}

	protected override void OnDestroy()
	{
		if (Instance == this)
		{
			Instance = null;
		}
		base.OnDestroy();
	}

	protected override void OnUpdate()
	{
		Instance = this;
		bool on = QolGate.Conveyors;
		if (_shopOn == on)
		{
			return;
		}
		if (SmartCornerShop.Apply(on))
		{
			Set<Kitchen.ShopBuilder.CreateShopOptions.SRequestRebuild>();
			ShopRebuilds++;
		}
		_shopOn = on;
	}
}

/// <summary>Shop presence of the smart corner grabber (purchasable + upgrade links), switched with the module gate.</summary>
public static class SmartCornerShop
{
	/// <summary>Applies the state; true when game data changed.</summary>
	public static bool Apply(bool on)
	{
		GameData data = GameData.Main;
		if (data == null || !data.TryGet<Appliance>(SmartCornerAppliance.FixedId, out Appliance mine, warn_if_fail: false))
		{
			return false;
		}
		bool changed = mine.IsPurchasable != on;
		mine.IsPurchasable = on;
		foreach (int id in new[] { SmartCornerAppliance.GrabberSmart, SmartCornerAppliance.GrabberRotatable })
		{
			if (!data.TryGet<Appliance>(id, out Appliance other, warn_if_fail: false))
			{
				continue;
			}
			if (other.Upgrades == null)
			{
				other.Upgrades = new List<Appliance>();
			}
			bool has = other.Upgrades.Contains(mine);
			if (on && !has)
			{
				other.Upgrades.Add(mine);
				changed = true;
			}
			else if (!on && has)
			{
				other.Upgrades.Remove(mine);
				changed = true;
			}
			if (mine.Upgrades == null)
			{
				mine.Upgrades = new List<Appliance>();
			}
			if (!mine.Upgrades.Contains(other))
			{
				mine.Upgrades.Add(other);
			}
		}
		return changed;
	}
}
