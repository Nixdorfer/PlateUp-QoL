using System;
using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Builder.GameMode;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Takeout.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Takeout.Ecs;

/// <summary>Host-side takeout state of the current world (in memory only: orders are never saved, cancelled every night).</summary>
public static class TakeoutHost
{
	public static World World;

	/// <summary>Day the order times were planned for (-1 = none).</summary>
	public static int PlannedDay = -1;

	public static readonly List<float> Times = new List<float>();

	public static int Next;

	public static int Serial;

	/// <summary>Groups and orders of the planned day (self-test, logs).</summary>
	public static int PlannedGroups;

	public static int PlannedOrders;

	/// <summary>Counters since start (self-test, logs).</summary>
	public static int Spawned;

	public static int Delivered;

	public static int TimedOut;

	public static int LivesLost;

	public static int CoinsCharged;

	public static int Cancelled;

	public static int Paid;

	/// <summary>Patience is running this frame (0 = paused: cheat, restart popup, game paused).</summary>
	public static float Rate = 1f;

	public static void Reset(World world)
	{
		World = world;
		PlannedDay = -1;
		Times.Clear();
		Next = 0;
	}

	/// <summary>The value of an order's request, as vanilla orders the dish (group components picked like AssignMenuRequests).</summary>
	public static CItem BuildRequest(GameData data, int itemId, HashSet<int> ingredients, out Item item)
	{
		if (!data.TryGet<Item>(itemId, out item, warn_if_fail: false))
		{
			return default(CItem);
		}
		if (item is ItemGroup group && !group.AutoCollapsing)
		{
			return new CItem
			{
				ID = itemId,
				IsGroup = true,
				Category = item.ItemCategory,
				Items = data.ItemSetView.GetRandomConfiguration(itemId, ingredients)
			};
		}
		return new CItem
		{
			ID = itemId,
			Category = item.ItemCategory,
			Items = new ItemList(itemId)
		};
	}

	/// <summary>Vanilla reward of a dish (GrantMoneyForSatisfactions without the patience scale): item + ordered components + unlock boosts.</summary>
	public static void RewardParts(Item item, CItem request, NativeArray<CUnlockRewardBoost> boosts, out int itemReward, out int componentRewards, out int boostSum)
	{
		itemReward = item?.Reward ?? 0;
		componentRewards = 0;
		boostSum = 0;
		if (item is ItemGroup { Rewards: not null } group)
		{
			foreach (int c in request.Items)
			{
				foreach (ItemGroup.ItemReward r in group.Rewards)
				{
					if (r.Item != null && r.Item.ID == c)
					{
						componentRewards += r.RewardAmount;
						break;
					}
				}
			}
		}
		foreach (CUnlockRewardBoost b in boosts)
		{
			if (b.ItemID == request.ID)
			{
				boostSum += b.Amount;
			}
		}
	}
}

/// <summary>
/// Spawns the takeout orders of a day (host): at the day's first update the orders are planned (dine-in groups of the day's schedule ×
/// <c>takeout.rate</c>, times spread over the window the groups arrive in); each due time adds one order to the shelf with the fewest
/// open orders (≤ 4, one per dish id). Main dishes of the menu only, weighted like vanilla; no extras, no AlwaysOrderAdditionalItem.
/// No orders after closing time, in practice mode, or without a placed shelf (that time is skipped later).
/// </summary>
public class TakeoutOrderSpawner : DaySystem, IModSystem
{
	private EntityQuery _schedule;

	private EntityQuery _shelves;

	private EntityQuery _orders;

	private EntityQuery _menu;

	private EntityQuery _ingredients;

	private EntityQuery _boosts;

	private EntityQuery _groups;

	private System.Random _random = new System.Random();

	protected override void Initialise()
	{
		base.Initialise();
		_schedule = GetEntityQuery(typeof(CScheduledCustomer));
		_shelves = GetEntityQuery(new EntityQueryDesc
		{
			All = new ComponentType[] { typeof(CTakeoutShelf), typeof(CAppliance), typeof(CPosition) },
			None = new ComponentType[] { typeof(CHeldBy), typeof(CHeldAppliance) }
		});
		_orders = GetEntityQuery(typeof(CTakeoutOrder));
		_menu = GetEntityQuery(new EntityQueryDesc
		{
			All = new ComponentType[] { typeof(CMenuItem) },
			None = new ComponentType[] { typeof(CDisabledMenuItem) }
		});
		_ingredients = GetEntityQuery(typeof(CAvailableIngredient));
		_boosts = GetEntityQuery(typeof(CUnlockRewardBoost));
		_groups = GetEntityQuery(typeof(CCustomerGroup));
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Takeout || Has<SPracticeMode>())
		{
			return;
		}
		if (TakeoutHost.World != World)
		{
			TakeoutHost.Reset(World);
		}
		STime time = GetOrDefault<STime>();
		int day = GetOrDefault<SDay>().Day;
		if (TakeoutHost.PlannedDay != day)
		{
			Plan(day, time.TimeOfDayUnbounded);
		}
		int guard = 0;
		while (TakeoutHost.Next < TakeoutHost.Times.Count && TakeoutHost.Times[TakeoutHost.Next] <= time.TimeOfDayUnbounded && guard++ < 4)
		{
			if (!TakeoutRules.MaySpawn(time.TimeOfDayUnbounded))
			{
				TakeoutHost.Next = TakeoutHost.Times.Count;
				break;
			}
			if (TrySpawn())
			{
				TakeoutHost.Next++;
			}
			else
			{
				// Nowhere to put it now (no shelf, all full, nothing left to order): try again a little later.
				TakeoutHost.Times[TakeoutHost.Next] = time.TimeOfDayUnbounded + TakeoutRules.RetryDelay;
				break;
			}
		}
	}

	private void Plan(int day, float now)
	{
		TakeoutHost.PlannedDay = day;
		TakeoutHost.Times.Clear();
		TakeoutHost.Next = 0;
		using NativeArray<CScheduledCustomer> schedule = _schedule.ToComponentDataArray<CScheduledCustomer>(Allocator.Temp);
		int groups = schedule.Length + _groups.CalculateEntityCount();
		float start = float.MaxValue;
		float end = float.MinValue;
		foreach (CScheduledCustomer s in schedule)
		{
			start = Mathf.Min(start, s.TimeOfDay);
			end = Mathf.Max(end, s.TimeOfDay);
		}
		if (schedule.Length == 0)
		{
			start = TakeoutRules.FallbackStart;
			end = TakeoutRules.FallbackEnd;
		}
		start = Mathf.Max(start, now);
		if (end <= start)
		{
			end = Mathf.Min(1f, start + 0.1f);
		}
		int count = TakeoutRules.PlannedOrders(groups, TakeoutSettings.RateValue, _random.NextDouble());
		TakeoutHost.Times.AddRange(TakeoutRules.PlanTimes(count, start, end, _random));
		TakeoutHost.PlannedGroups = groups;
		TakeoutHost.PlannedOrders = count;
		Debug.Log(TakeoutModule.LogPrefix + "day " + day + ": " + groups + " dine-in groups → " + count + " takeout orders (" + start.ToString("0.00") + "–" + end.ToString("0.00") + ")");
	}

	/// <summary>Adds one order now. False when no shelf can take one.</summary>
	public bool TrySpawn()
	{
		using NativeArray<Entity> shelves = _shelves.ToEntityArray(Allocator.Temp);
		using NativeArray<CPosition> positions = _shelves.ToComponentDataArray<CPosition>(Allocator.Temp);
		if (shelves.Length == 0)
		{
			return false;
		}
		using NativeArray<CTakeoutOrder> orders = _orders.ToComponentDataArray<CTakeoutOrder>(Allocator.Temp);
		using NativeArray<CMenuItem> menuItems = _menu.ToComponentDataArray<CMenuItem>(Allocator.Temp);
		List<TakeoutMenuDish> menu = new List<TakeoutMenuDish>();
		List<CMenuItem> mains = new List<CMenuItem>();
		foreach (CMenuItem m in menuItems)
		{
			if (m.Phase == MenuPhase.Main)
			{
				menu.Add(new TakeoutMenuDish(m.Item, m.Weight));
				mains.Add(m);
			}
		}
		List<int> open = new List<int>();
		List<HashSet<int>> dishes = new List<HashSet<int>>();
		List<List<int>> slots = new List<List<int>>();
		for (int i = 0; i < shelves.Length; i++)
		{
			open.Add(0);
			dishes.Add(new HashSet<int>());
			slots.Add(new List<int>());
			if (!TakeoutGame.IsServing(TileManager, positions[i]))
			{
				open[i] = TakeoutRules.SlotsPerShelf; // hidden, yard / selling area, not at an outer wall: never pick
			}
		}
		foreach (CTakeoutOrder o in orders)
		{
			int i = -1;
			for (int k = 0; k < shelves.Length; k++)
			{
				if (shelves[k] == o.Shelf)
				{
					i = k;
					break;
				}
			}
			if (i < 0)
			{
				continue;
			}
			open[i]++;
			dishes[i].Add(o.Request.ID);
			slots[i].Add(o.Slot);
		}
		int shelf = TakeoutRules.PickShelf(open, i => TakeoutRules.PickDish(menu, dishes[i], 0.5) >= 0);
		if (shelf < 0)
		{
			return false;
		}
		int pick = TakeoutRules.PickDish(menu, dishes[shelf], _random.NextDouble());
		int slot = TakeoutRules.FreeSlot(slots[shelf]);
		if (pick < 0 || slot < 0)
		{
			return false;
		}
		CMenuItem chosen = mains[pick];
		HashSet<int> ingredients = new HashSet<int>();
		using (NativeArray<CAvailableIngredient> available = _ingredients.ToComponentDataArray<CAvailableIngredient>(Allocator.Temp))
		{
			foreach (CAvailableIngredient a in available)
			{
				if (a.MenuItem == chosen.Item)
				{
					ingredients.Add(a.Ingredient);
				}
			}
		}
		CItem request = TakeoutHost.BuildRequest(Data, chosen.Item, ingredients, out Item item);
		if (item == null)
		{
			return false;
		}
		int itemReward;
		int componentRewards;
		int boostSum;
		using (NativeArray<CUnlockRewardBoost> boosts = _boosts.ToComponentDataArray<CUnlockRewardBoost>(Allocator.Temp))
		{
			TakeoutHost.RewardParts(item, request, boosts, out itemReward, out componentRewards, out boostSum);
		}
		float patience = Mathf.Max(1f, TakeoutSettings.PatienceValue);
		Entity e = EntityManager.CreateEntity();
		EntityManager.AddComponentData(e, new CTakeoutOrder
		{
			Shelf = shelves[shelf],
			Slot = slot,
			Request = request,
			BaseReward = itemReward + componentRewards + boostSum,
			CreditDish = item.CreditSourceDish != null ? item.CreditSourceDish.ID : chosen.SourceDish,
			Total = patience,
			Remaining = patience,
			Serial = ++TakeoutHost.Serial
		});
		EntityManager.AddComponent<CDoNotPersist>(e);
		TakeoutHost.Spawned++;
		return true;
	}
}

/// <summary>
/// Rider patience (host, daytime): counts down like a customer's (paused by the no-patience cheat and the restart-day popup). Timeout:
/// long run charges the long-run penalty on the order's price (WP07), every other mode loses a life (softcore's day limit treats it like a
/// customer's). After closing time the open orders wait until the last dine-in group left, then they are cancelled without a penalty.
/// </summary>
public class TakeoutPatienceSystem : DaySystem, IModSystem
{
	private EntityQuery _orders;

	private EntityQuery _groups;

	protected override void Initialise()
	{
		base.Initialise();
		_orders = GetEntityQuery(typeof(CTakeoutOrder));
		_groups = GetEntityQuery(typeof(CCustomerGroup));
		RequireForUpdate(_orders);
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Takeout)
		{
			return;
		}
		STime time = GetOrDefault<STime>();
		using NativeArray<Entity> entities = _orders.ToEntityArray(Allocator.Temp);
		using NativeArray<CTakeoutOrder> orders = _orders.ToComponentDataArray<CTakeoutOrder>(Allocator.Temp);
		if (TakeoutRules.ShouldCancelAll(time.TimeOfDayUnbounded, _groups.CalculateEntityCount()))
		{
			TakeoutHost.Cancelled += entities.Length;
			EntityManager.DestroyEntity(entities);
			return;
		}
		bool paused = Has<SCheatNoPatienceDecrease>() || Has<RestartDayPopup.SPopup>();
		float dt = paused ? 0f : Time.DeltaTime;
		TakeoutHost.Rate = dt > 0f ? 1f : 0f;
		for (int i = 0; i < entities.Length; i++)
		{
			CTakeoutOrder o = orders[i];
			if (!TakeoutGame.IsServing(EntityManager, TileManager, o.Shelf))
			{
				// Gone, or no longer at an outer wall: the rider leaves without a penalty.
				TakeoutHost.Cancelled++;
				EntityManager.DestroyEntity(entities[i]);
				continue;
			}
			o.Remaining = TakeoutRules.Tick(o.Remaining, dt);
			if (!TakeoutRules.TimedOut(o.Remaining))
			{
				EntityManager.SetComponentData(entities[i], o);
				continue;
			}
			TimeOut(o);
			EntityManager.DestroyEntity(entities[i]);
		}
	}

	private void TimeOut(CTakeoutOrder o)
	{
		TakeoutHost.TimedOut++;
		bool longRun = QolGate.Builder && GameModeRules.Current == GameModeKind.LongRun;
		if (TakeoutRules.Timeout(longRun) == TakeoutTimeoutOutcome.LongRunCharge)
		{
			Vector3 pos = EntityManager.HasComponent<CPosition>(o.Shelf) ? (Vector3)EntityManager.GetComponentData<CPosition>(o.Shelf).Position : Vector3.zero;
			TakeoutHost.CoinsCharged += LongRunPenalty.Charge(o.BaseReward, pos);
			return;
		}
		EntityManager.AddComponent<CLoseLifeEvent>(EntityManager.CreateEntity());
		TakeoutHost.LivesLost++;
	}
}

/// <summary>
/// Removes every open order at night, outside a restaurant day and while the module is off (no penalty; riders leave). Orders never
/// outlive a day and are never saved (CDoNotPersist).
/// </summary>
public class TakeoutOrderCleanup : GameSystemBase, IModSystem
{
	private EntityQuery _orders;

	protected override void Initialise()
	{
		base.Initialise();
		_orders = GetEntityQuery(typeof(CTakeoutOrder));
		RequireForUpdate(_orders);
	}

	protected override void OnUpdate()
	{
		bool on = QolGate.Takeout;
		if (on && Has<SIsDayTime>())
		{
			return;
		}
		TakeoutHost.Cancelled += _orders.CalculateEntityCount();
		EntityManager.DestroyEntity(_orders);
	}
}

/// <summary>
/// Delivery (host): a dish dropped on (or pushed into) a shelf is accepted when it satisfies one of that shelf's open orders (vanilla
/// OrderingHelpers.IsRequestSatisfied; the most urgent one first). The dish is gone (the plate comes back like the bin returns it),
/// the order is paid at once (vanilla reward, pay-by-patience scaling, money popup, day summary) and its rider leaves.
/// </summary>
public class AcceptIntoTakeout : TransferAcceptSystem, IModSystem
{
	private EntityQuery _proposals;

	private EntityQuery _orders;

	private readonly HashSet<Entity> _taken = new HashSet<Entity>();

	private TileManager Tiles => World.GetExistingSystem<TileManager>();

	protected override void Initialise()
	{
		base.Initialise();
		_proposals = GetEntityQuery(typeof(CItemTransferProposal));
		_orders = GetEntityQuery(typeof(CTakeoutOrder));
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Takeout || _orders.IsEmptyIgnoreFilter || _proposals.IsEmptyIgnoreFilter)
		{
			return;
		}
		// Mod accept systems are not in vanilla ResolveTransfers' table (collected before mods exist): add it, else no delivery resolves.
		global::PlateUpQoL.Core.QolTransferRegistry.Ensure(this);
		EntityContext ctx = new EntityContext(EntityManager);
		using NativeArray<Entity> proposals = _proposals.ToEntityArray(Allocator.Temp);
		using NativeArray<CItemTransferProposal> data = _proposals.ToComponentDataArray<CItemTransferProposal>(Allocator.Temp);
		using NativeArray<Entity> orderEntities = _orders.ToEntityArray(Allocator.Temp);
		using NativeArray<CTakeoutOrder> orders = _orders.ToComponentDataArray<CTakeoutOrder>(Allocator.Temp);
		_taken.Clear();
		for (int i = 0; i < proposals.Length; i++)
		{
			CItemTransferProposal p = data[i];
			if (p.Status == ItemTransferStatus.Pruned || !Has<CTakeoutShelf>(p.Destination) || Has<CSplittableItem>(p.Item) || !TakeoutGame.IsServing(EntityManager, Tiles, p.Destination))
			{
				continue;
			}
			if (!Data.TryGet<Item>(p.ItemData.ID, out Item delivered, warn_if_fail: false))
			{
				continue;
			}
			if (delivered.DisposesTo != null && (p.Flags & TransferFlags.NoReturns) != 0)
			{
				continue;
			}
			int best = -1;
			for (int j = 0; j < orders.Length; j++)
			{
				CTakeoutOrder o = orders[j];
				if (o.Shelf != p.Destination || _taken.Contains(orderEntities[j]) || !Data.TryGet<Item>(o.Request.ID, out Item _, warn_if_fail: false))
				{
					continue;
				}
				if (!OrderingHelpers.IsRequestSatisfied(o.Request, p.ItemData, out int _))
				{
					continue;
				}
				if (best < 0 || o.Remaining < orders[best].Remaining)
				{
					best = j;
				}
			}
			if (best < 0)
			{
				continue;
			}
			_taken.Add(orderEntities[best]);
			Entity acceptance = Accept(ctx, proposals[i], TransferFlags.SpecialInteraction);
			ctx.Set(acceptance, new CTakeoutAcceptance { Order = orderEntities[best] });
		}
	}

	public override void AcceptTransfer(Entity proposal, Entity acceptance, EntityContext ctx, out Entity return_item)
	{
		return_item = default(Entity);
		if (!Require<CItemTransferProposal>(proposal, out CItemTransferProposal p) || !Require<CTakeoutAcceptance>(acceptance, out CTakeoutAcceptance a))
		{
			return;
		}
		if (!Require<CTakeoutOrder>(a.Order, out CTakeoutOrder order))
		{
			// The order timed out in this very frame: hand the dish back.
			return_item = p.Item;
			return;
		}
		Data.TryGet<Item>(p.ItemData.ID, out Item delivered, warn_if_fail: false);
		int reward = TakeoutRules.Reward(order.BaseReward, 0, 0, GetOrCreate<SGlobalStatusList>().Has(RestaurantStatus.PayBasedOnPatience), order.Remaining, order.Total);
		Vector3 pos = Require<CPosition>(p.Destination, out CPosition shelfPos) ? (Vector3)shelfPos.Position : Vector3.zero;
		if (delivered?.DisposesTo != null)
		{
			return_item = ctx.CreateItem(delivered.DisposesTo.ID);
		}
		ctx.Destroy(p.Item);
		ctx.Destroy(a.Order);
		Pay(ctx, reward, order.CreditDish, pos);
		TakeoutHost.Delivered++;
	}

	private void Pay(EntityContext ctx, int amount, int creditDish, Vector3 pos)
	{
		if (amount <= 0)
		{
			return;
		}
		SMoney money = GetOrDefault<SMoney>();
		money.Amount += amount;
		Set(money);
		MoneyTracker.AddEvent(ctx, creditDish, amount);
		Entity popup = ctx.CreateEntity();
		ctx.Set(popup, new CMoneyPopup { Change = amount });
		ctx.Set(popup, new CPosition(pos));
		ctx.Set(popup, new CLifetime(1f));
		ctx.Set(popup, new CRequiresView { Type = ViewType.MoneyPopup });
		TakeoutHost.Paid += amount;
	}
}

/// <summary>
/// While the module is on, a shelf takes nothing but deliveries: every other acceptance with a shelf as destination (vanilla
/// AcceptIntoHolder, merges, ...) is pruned before vanilla marks proposals accepted. Taking an item off a shelf (a leftover from a time
/// with the module off) still works. Module off: the shelf is a plain counter again.
/// </summary>
[UpdateInGroup(typeof(ItemTransferAccept), OrderLast = true)]
[UpdateBefore(typeof(MarkAcceptedTransfers))]
public class TakeoutPruneOthers : GenericSystemBase, IModSystem
{
	private EntityQuery _accepts;

	private EntityQuery _shelves;

	private SystemReference _mine;

	/// <summary>Acceptances pruned since start (self-test).</summary>
	public static int Pruned { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_accepts = GetEntityQuery(typeof(CItemTransferAccept));
		_shelves = GetEntityQuery(typeof(CTakeoutShelf));
		_mine = typeof(AcceptIntoTakeout);
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Takeout || _shelves.IsEmptyIgnoreFilter || _accepts.IsEmptyIgnoreFilter)
		{
			return;
		}
		using NativeArray<Entity> entities = _accepts.ToEntityArray(Allocator.Temp);
		using NativeArray<CItemTransferAccept> accepts = _accepts.ToComponentDataArray<CItemTransferAccept>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			CItemTransferAccept a = accepts[i];
			if (a.Status != ItemAcceptStatus.Accepted || a.ResolutionSystem.Equals(_mine) || !Require<CItemTransferProposal>(a.Proposal, out CItemTransferProposal p) || !Has<CTakeoutShelf>(p.Destination))
			{
				continue;
			}
			a.Status = ItemAcceptStatus.Pruned;
			a.PrunedBy = this;
			EntityManager.SetComponentData(entities[i], a);
			Pruned++;
		}
	}
}
