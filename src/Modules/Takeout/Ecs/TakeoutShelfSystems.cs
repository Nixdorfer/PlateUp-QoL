using System;
using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using Kitchen.ShopBuilder;
using KitchenMods;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Net;
using PlateUpQoL.OrderHud;
using PlateUpQoL.Takeout.Gdo;
using PlateUpQoL.Takeout.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Takeout.Ecs;

/// <summary>
/// PickUpAndDropAppliance.PerformDrop for a held shelf (user U1): inside the restaurant it may only go on a tile next to a real outer
/// wall (no door; the garden / front entrance are not inside); it then faces that wall (corner: the first in the game's order, Up,
/// Right, Left, Down). Outside the restaurant (room 0: the selling area) the vanilla drop is kept. Blueprints and other appliances
/// are untouched.
/// </summary>
[HarmonyPatch(typeof(PickUpAndDropAppliance), "PerformDrop")]
public static class TakeoutDropPatch
{
	/// <summary>Drops refused / turned since start (self-test).</summary>
	public static int Refused { get; private set; }

	public static int Turned { get; private set; }

	[HarmonyPriority(HarmonyLib.Priority.High)]
	public static bool Prefix(PickUpAndDropAppliance __instance, ref CAttemptingInteraction interact, CItemHolder player_holder, ref bool __result)
	{
		if (!QolGate.Takeout)
		{
			return true;
		}
		try
		{
			if (!IsShelf(__instance.EntityManager, player_holder.HeldItem, out TileManager tiles) || tiles.GetTile(interact.Location).RoomID == 0)
			{
				return true;
			}
			if (TakeoutGame.ValidSides(tiles, interact.Location).Count > 0)
			{
				return true;
			}
			__result = false;
			Refused++;
			return false;
		}
		catch (Exception ex)
		{
			TakeoutModule.Warn("drop check failed, vanilla drop: " + ex.Message);
			return true;
		}
	}

	public static void Postfix(PickUpAndDropAppliance __instance, EntityContext ctx, ref CAttemptingInteraction interact, CItemHolder player_holder, bool should_act, bool __result)
	{
		if (!QolGate.Takeout || !should_act || !__result)
		{
			return;
		}
		try
		{
			Entity shelf = player_holder.HeldItem;
			if (!IsShelf(__instance.EntityManager, shelf, out TileManager tiles))
			{
				return;
			}
			Vector3 tile = interact.Location.Rounded();
			TakeoutSide? side = TakeoutRules.ChooseSide(TakeoutGame.ValidSides(tiles, tile), null);
			if (side.HasValue && tiles.GetTile(tile).RoomID != 0)
			{
				ctx.Set(shelf, new CPosition(tile, TakeoutGame.RotationOf(side.Value)));
				Turned++;
			}
		}
		catch (Exception ex)
		{
			TakeoutModule.Warn("drop facing failed: " + ex.Message);
		}
	}

	private static bool IsShelf(EntityManager em, Entity e, out TileManager tiles)
	{
		tiles = null;
		if (e == default(Entity) || !em.Exists(e) || !em.HasComponent<CTakeoutShelf>(e) || em.HasComponent<CApplianceBlueprint>(e))
		{
			return false;
		}
		tiles = em.World.GetExistingSystem<TileManager>();
		return tiles != null;
	}
}

/// <summary>
/// The placement preview of a held shelf follows the same rule (red where it may not go, turned to its wall). ManageApplianceGhosts
/// writes the ghost through the shared ECB.End buffer every frame (played back at EndSimBarrier, after this system), so the fix is
/// written into the same buffer after it and wins. The tile is the player's interaction tile of this frame, exactly as vanilla takes
/// it; a ghost vanilla removes this frame (player gone / nothing held / out of reach) is left alone.
/// </summary>
[UpdateAfter(typeof(ManageApplianceGhosts))]
public class TakeoutGhostFix : GameSystemBase, IModSystem
{
	private EntityQuery _ghosts;

	/// <summary>Previews turned / made red since start (self-test, logs).</summary>
	public static int Turned { get; private set; }

	public static int Reddened { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_ghosts = GetEntityQuery(typeof(CApplianceGhost), typeof(CPosition));
		RequireForUpdate(_ghosts);
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Takeout || TakeoutShelfGdo.Id == 0)
		{
			return;
		}
		using NativeArray<Entity> entities = _ghosts.ToEntityArray(Allocator.Temp);
		using NativeArray<CApplianceGhost> ghosts = _ghosts.ToComponentDataArray<CApplianceGhost>(Allocator.Temp);
		EntityCommandBuffer ecb = default(EntityCommandBuffer);
		bool haveEcb = false;
		for (int i = 0; i < entities.Length; i++)
		{
			CApplianceGhost g = ghosts[i];
			if (g.ID != TakeoutShelfGdo.Id || g.IsSale || !Follows(entities[i], g.FromPlayer, out Vector3 tile))
			{
				continue;
			}
			if (TileManager.GetTile(tile).RoomID == 0)
			{
				continue;
			}
			if (!haveEcb)
			{
				ecb = GetCommandBuffer(ECB.End);
				haveEcb = true;
			}
			TakeoutSide? side = TakeoutRules.ChooseSide(TakeoutGame.ValidSides(TileManager, tile), null);
			if (side.HasValue)
			{
				ecb.SetComponent(entities[i], new CPosition(tile, TakeoutGame.RotationOf(side.Value)));
				Turned++;
			}
			else
			{
				g.IsHappy = false;
				ecb.SetComponent(entities[i], g);
				Reddened++;
			}
		}
	}

	/// <summary>The ghost stays this frame (vanilla's own conditions) and its player holds a placed-type shelf: <paramref name="tile"/> = the tile vanilla puts it on.</summary>
	private bool Follows(Entity ghost, Entity player, out Vector3 tile)
	{
		tile = default(Vector3);
		if (!Has<CPlayer>(player) || !Require<CHasApplianceGhost>(player, out CHasApplianceGhost has) || has.Ghost != ghost)
		{
			return false;
		}
		if (!Require<CItemHolder>(player, out CItemHolder holder) || holder.HeldItem == default(Entity) || !Has<CAppliance>(holder.HeldItem) || !Has<CTakeoutShelf>(holder.HeldItem) || Has<CApplianceBlueprint>(holder.HeldItem))
		{
			return false;
		}
		if (!Require<CAttemptingInteraction>(player, out CAttemptingInteraction interact) || !Require<CPosition>(player, out CPosition pos) || !TileManager.CanReach(pos, interact.Location))
		{
			return false;
		}
		tile = new Vector3(Mathf.Round(interact.Location.x), 0f, Mathf.Round(interact.Location.z));
		return true;
	}
}

/// <summary>Act (rotate) on a placed shelf in a corner: turns it to the other outer wall. Vanilla rotation skips it (CFixedRotation).</summary>
public class TakeoutRotateShelf : ApplianceInteractionSystem, IModSystem
{
	private CPosition _position;

	private TakeoutSide _next;

	/// <summary>Turns since start (self-test).</summary>
	public static int Turns { get; private set; }

	protected override void OnUpdate()
	{
		if (!QolGate.Takeout)
		{
			return;
		}
		base.OnUpdate();
	}

	protected override bool IsPossible(ref InteractionData data)
	{
		if (!Has<CTakeoutShelf>(data.Target) || !Has<CAppliance>(data.Target) || !Require<CPosition>(data.Target, out _position))
		{
			return false;
		}
		TakeoutSide? next = TakeoutRules.NextSide(TakeoutGame.ValidSides(TileManager, _position.Position), TakeoutGame.SideOf(_position.Rotation));
		if (!next.HasValue)
		{
			return false;
		}
		_next = next.Value;
		return true;
	}

	protected override void Perform(ref InteractionData data)
	{
		SetComponent(data.Target, new CPosition(_position.Position, TakeoutGame.RotationOf(_next)));
		Turns++;
	}
}

/// <summary>
/// At night every placed shelf inside the restaurant must still stand at an outer wall (walls can change: renovation, layout tools):
/// a shelf facing a side that is no outer wall any more turns to one that is; with none left (seen twice, a second apart) it goes back
/// into a parcel at the post tiles.
/// </summary>
public class TakeoutNightValidator : NightSystem, IModSystem
{
	private EntityQuery _shelves;

	private float _next;

	private readonly Dictionary<Entity, int> _strikes = new Dictionary<Entity, int>();

	/// <summary>Turned / parcelled since start (self-test).</summary>
	public static int Turned { get; private set; }

	public static int Parcelled { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_shelves = GetEntityQuery(new EntityQueryDesc
		{
			All = new ComponentType[] { typeof(CTakeoutShelf), typeof(CAppliance), typeof(CPosition) },
			None = new ComponentType[] { typeof(CHeldBy), typeof(CHeldAppliance), typeof(CApplianceBlueprint) }
		});
		RequireForUpdate(_shelves);
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Takeout || UnityEngine.Time.realtimeSinceStartup < _next)
		{
			return;
		}
		_next = UnityEngine.Time.realtimeSinceStartup + 1f;
		CheckAll();
	}

	/// <summary>One pass (the self-test calls it directly).</summary>
	public void CheckAll(bool immediate = false)
	{
		using NativeArray<Entity> shelves = _shelves.ToEntityArray(Allocator.Temp);
		using NativeArray<CPosition> positions = _shelves.ToComponentDataArray<CPosition>(Allocator.Temp);
		HashSet<Entity> seen = new HashSet<Entity>();
		for (int i = 0; i < shelves.Length; i++)
		{
			Entity e = shelves[i];
			CPosition pos = positions[i];
			if (pos.Position.y < -100f || TileManager.GetTile(pos.Position).RoomID == 0)
			{
				continue;
			}
			seen.Add(e);
			List<TakeoutSide> valid = TakeoutGame.ValidSides(TileManager, pos.Position);
			TakeoutSide current = TakeoutGame.SideOf(pos.Rotation);
			TakeoutSide? side = TakeoutRules.ChooseSide(valid, current);
			if (side.HasValue)
			{
				_strikes.Remove(e);
				if (side.Value != current)
				{
					EntityManager.SetComponentData(e, new CPosition(pos.Position, TakeoutGame.RotationOf(side.Value)));
					Turned++;
				}
				continue;
			}
			_strikes.TryGetValue(e, out int strikes);
			strikes++;
			if (strikes < 2 && !immediate)
			{
				_strikes[e] = strikes;
				continue;
			}
			_strikes.Remove(e);
			Parcel(e);
		}
		List<Entity> gone = new List<Entity>();
		foreach (Entity e in _strikes.Keys)
		{
			if (!seen.Contains(e))
			{
				gone.Add(e);
			}
		}
		foreach (Entity e in gone)
		{
			_strikes.Remove(e);
		}
	}

	private void Parcel(Entity shelf)
	{
		int id = EntityManager.GetComponentData<CAppliance>(shelf).ID;
		Vector3 tile = GetFallbackTile();
		foreach (Vector3 t in GetPostTiles())
		{
			if (TileManager.GetPrimaryOccupant(t) == default(Entity))
			{
				tile = t;
				break;
			}
		}
		EntityManager.DestroyEntity(shelf);
		PostHelpers.CreateApplianceParcel(EntityManager, tile, id);
		Parcelled++;
		TakeoutModule.Warn("a takeout shelf lost its outer wall: back in a parcel at " + tile);
	}
}

/// <summary>
/// Shop (host): module on = the vanilla Leftovers Bag Station is not offered (user U7, placed ones stay); module off = the shelf is not
/// offered. Keeps the shelf's price at <c>takeout.price</c>.
/// </summary>
public class TakeoutShopFilter : ShopBuilderFilter, IModSystem
{
	private EntityQuery _options;

	/// <summary>Options removed since start (self-test): bag stations / shelves.</summary>
	public static int RemovedBagStations { get; private set; }

	public static int RemovedShelves { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_options = GetEntityQuery(typeof(CShopBuilderOption));
	}

	protected override void Filter()
	{
		bool on = QolGate.Takeout;
		if (on)
		{
			TakeoutShelfGdo.ApplyPrice();
		}
		int remove = on ? TakeoutGame.LeftoversBagStationId : TakeoutShelfGdo.Id;
		if (remove == 0)
		{
			return;
		}
		using NativeArray<Entity> entities = _options.ToEntityArray(Allocator.Temp);
		using NativeArray<CShopBuilderOption> options = _options.ToComponentDataArray<CShopBuilderOption>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			CShopBuilderOption o = options[i];
			if (o.Appliance != remove || o.IsRemoved)
			{
				continue;
			}
			o.IsRemoved = true;
			EntityManager.SetComponentData(entities[i], o);
			if (on)
			{
				RemovedBagStations++;
			}
			else
			{
				RemovedShelves++;
			}
		}
	}
}

/// <summary>Keeps the shelf GDO's price at <c>takeout.price</c> (checked twice a second; letters take the price when they are made).</summary>
public class TakeoutPriceSystem : GameSystemBase, IModSystem
{
	private float _next;

	protected override void OnUpdate()
	{
		if (!QolGate.Takeout || UnityEngine.Time.realtimeSinceStartup < _next)
		{
			return;
		}
		_next = UnityEngine.Time.realtimeSinceStartup + 0.5f;
		TakeoutShelfGdo.ApplyPrice();
	}
}

/// <summary>
/// Host: publishes the open orders on <c>takeout.state</c> (riders and bubbles of every player; on change, else twice a second while
/// any order is open) and keeps the order bar cells (<see cref="TakeoutHudSource"/>).
/// </summary>
public class TakeoutStatePublisher : GameSystemBase, IModSystem
{
	private EntityQuery _orders;

	private string _lastKey = "";

	private float _nextPush;

	private long _seq;

	/// <summary>Pushes since start (self-test).</summary>
	public static int Pushes { get; private set; }

	/// <summary>Order bar cells of the open orders (rebuilt every update on the host).</summary>
	public static readonly List<OrderHudEntry> HudEntries = new List<OrderHudEntry>();

	protected override void Initialise()
	{
		base.Initialise();
		_orders = GetEntityQuery(typeof(CTakeoutOrder));
	}

	protected override void OnUpdate()
	{
		if (!QolNet.IsAuthority)
		{
			return;
		}
		bool on = QolGate.Takeout;
		TakeoutSnapshot snap = on ? Build() : new TakeoutSnapshot();
		string key = Key(snap);
		float now = UnityEngine.Time.realtimeSinceStartup;
		if (key == _lastKey && (snap.OrderCount == 0 || now < _nextPush))
		{
			return;
		}
		_lastKey = key;
		_nextPush = now + 0.5f;
		snap.Seq = ++_seq;
		QolNet.Push(QolNetTopics.TakeoutState, TakeoutStateCodec.Encode(snap));
		Pushes++;
	}

	/// <summary>The snapshot of the open orders now (also fills <see cref="HudEntries"/>).</summary>
	public TakeoutSnapshot Build()
	{
		TakeoutSnapshot snap = new TakeoutSnapshot();
		HudEntries.Clear();
		if (_orders.IsEmptyIgnoreFilter)
		{
			return snap;
		}
		using NativeArray<CTakeoutOrder> orders = _orders.ToComponentDataArray<CTakeoutOrder>(Allocator.Temp);
		float rate = Has<SIsDayTime>() ? TakeoutHost.Rate : 0f;
		foreach (CTakeoutOrder o in orders)
		{
			if (!Require<CPosition>(o.Shelf, out CPosition pos))
			{
				continue;
			}
			(int x, int z) = TakeoutGame.TileOf(pos.Position);
			TakeoutShelfState shelf = snap.Find(x, z);
			if (shelf == null)
			{
				shelf = new TakeoutShelfState { X = x, Z = z };
				snap.Shelves.Add(shelf);
			}
			int[] comps = Components(o.Request);
			string id = TakeoutGame.OrderId(o.Serial);
			shelf.Orders.Add(new TakeoutOrderState { Id = id, Slot = o.Slot, ItemId = o.Request.ID, Components = comps, RemainSec = o.Remaining, TotalSec = o.Total, Rate = rate });
			HudEntries.Add(new OrderHudEntry { Id = id, ItemId = o.Request.ID, Components = comps, RemainSec = o.Remaining, TotalSec = o.Total, Rate = rate, Kind = OrderHudKind.Takeout });
		}
		return snap;
	}

	private static int[] Components(CItem request)
	{
		if (!request.IsGroup || request.Items.Count <= 1)
		{
			return new int[0];
		}
		int[] comps = new int[request.Items.Count];
		for (int i = 0; i < comps.Length; i++)
		{
			comps[i] = request.Items[i];
		}
		return comps;
	}

	/// <summary>What the players see changing: orders and their slots (seconds are extrapolated between pushes).</summary>
	private static string Key(TakeoutSnapshot snap)
	{
		System.Text.StringBuilder sb = new System.Text.StringBuilder();
		foreach (TakeoutShelfState s in snap.Shelves)
		{
			sb.Append(s.X).Append(',').Append(s.Z).Append(':');
			foreach (TakeoutOrderState o in s.Orders)
			{
				sb.Append(o.Id).Append('@').Append(o.Slot).Append(o.Rate > 0f ? '+' : '-').Append(';');
			}
		}
		return sb.ToString();
	}
}

/// <summary>Order bar cells of the takeout orders (registered for the takeout module: left out while it is off).</summary>
public sealed class TakeoutHudSource : IOrderHudSource
{
	public static readonly TakeoutHudSource Instance = new TakeoutHudSource();

	public IEnumerable<OrderHudEntry> Collect(EntityContext ctx)
	{
		List<OrderHudEntry> copy = new List<OrderHudEntry>(TakeoutStatePublisher.HudEntries.Count);
		foreach (OrderHudEntry e in TakeoutStatePublisher.HudEntries)
		{
			copy.Add(e.Clone());
		}
		return copy;
	}
}
