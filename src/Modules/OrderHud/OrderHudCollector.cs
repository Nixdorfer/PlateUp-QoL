using System;
using System.Collections.Generic;
using System.Globalization;
using Kitchen;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Core.Net;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.OrderHud;

/// <summary>
/// Host side of the order bar (WP13, design §2 G2): about 10 times a second, every seated group waiting for food
/// (<c>CPatience.Reason</c> WaitForFood / GetFoodDelivered, not leaving) gives one cell per dish still to make
/// (<see cref="OrderHudRules.BuildDineIn"/>: a shared dish is one cell, user U4; requested extras too), plus the cells of the registered
/// <see cref="IOrderHudSource"/>s (takeout). Sorted by seconds left and pushed on <c>orders.hud</c> to every player whenever the cells
/// change, else every 0.5 s while any exist (the clients extrapolate between pushes). Read-only on the game state: no component, no
/// save data, nothing vanilla changes. Not module-gated (namespace ungated, design §4.2 "门控 Core"): the bar is a per-player view,
/// each player hides it with F1 orderHud.enabled.
/// </summary>
public class OrderHudCollector : RestaurantSystem, IModSystem
{
	private EntityQuery _groups;

	private readonly OrderHudRateTracker _rates = new OrderHudRateTracker();

	private readonly List<OrderHudEntry> _scratch = new List<OrderHudEntry>();

	private readonly List<OrderHudRequest> _requests = new List<OrderHudRequest>();

	private List<OrderHudEntry> _lastPushed = new List<OrderHudEntry>();

	private float _nextCollect;

	private float _nextPush;

	private long _seq;

	/// <summary>The cells of the last collection (sorted; self-test / diagnostics). Host only.</summary>
	public static List<OrderHudEntry> LastEntries { get; private set; } = new List<OrderHudEntry>();

	/// <summary>Pushes sent since start (self-test).</summary>
	public static int Pushes { get; private set; }

	public static float LastPushTime { get; private set; } = -1f;

	/// <summary>Payload of the last push (self-test).</summary>
	public static string LastPayload { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_groups = GetEntityQuery(new EntityQueryDesc
		{
			All = new ComponentType[]
			{
				ComponentType.ReadOnly<CCustomerGroup>(),
				ComponentType.ReadOnly<CWaitingForItem>(),
				ComponentType.ReadOnly<CPatience>(),
				ComponentType.ReadOnly<CCustomerSettings>()
			},
			None = new ComponentType[]
			{
				ComponentType.ReadOnly<CGroupLeaving>(),
				ComponentType.ReadOnly<CGroupStartLeaving>()
			}
		});
	}

	protected override void OnUpdate()
	{
		if (!QolNet.IsAuthority)
		{
			return;
		}
		float now = UnityEngine.Time.realtimeSinceStartup;
		if (now < _nextCollect)
		{
			return;
		}
		_nextCollect = now + OrderHudRules.CollectPeriod;
		List<OrderHudEntry> entries;
		try
		{
			entries = Collect(now);
		}
		catch (Exception ex)
		{
			OrderHudModule.WarnOnce("collect", "collecting the orders failed: " + ex);
			return;
		}
		LastEntries = entries;
		bool changed = !OrderHudRules.SameStructure(_lastPushed, entries);
		if (!changed && (entries.Count == 0 || now < _nextPush))
		{
			return;
		}
		_nextPush = now + OrderHudRules.PushPeriod;
		_lastPushed = entries;
		_seq++;
		string payload = OrderHudCodec.Encode(entries, entries.Count, _seq);
		LastPayload = payload;
		LastPushTime = now;
		Pushes++;
		QolNet.Push(QolNetTopics.OrdersHud, payload);
	}

	/// <summary>All current cells, most urgent first.</summary>
	internal List<OrderHudEntry> Collect(float now)
	{
		List<OrderHudEntry> all = new List<OrderHudEntry>();
		_rates.BeginRound();
		using (NativeArray<Entity> groups = _groups.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity g in groups)
			{
				CollectGroup(g, now, all);
			}
		}
		_rates.EndRound();
		using (EntityContext ctx = new EntityContext(EntityManager))
		{
			_scratch.Clear();
			OrderHudSources.CollectInto(ctx, _scratch);
			all.AddRange(_scratch);
		}
		OrderHudRules.Sort(all);
		return all;
	}

	internal static bool WaitingForFood(PatienceReason reason) => reason == PatienceReason.WaitForFood || reason == PatienceReason.GetFoodDelivered;

	private void CollectGroup(Entity g, float now, List<OrderHudEntry> into)
	{
		CPatience p = EntityManager.GetComponentData<CPatience>(g);
		if (!WaitingForFood(p.Reason))
		{
			return;
		}
		CCustomerSettings settings = EntityManager.GetComponentData<CCustomerSettings>(g);
		Seconds(p, settings, out float remain, out float total);
		string key = Key(g);
		float rate = _rates.Update(key, remain, now, p.LastUpdateRate, p.Active);
		DynamicBuffer<CWaitingForItem> buffer = EntityManager.GetBuffer<CWaitingForItem>(g);
		ReadRequests(EntityManager, buffer, _requests);
		int minimumShare = settings.Ordering.MinimumShare;
		into.AddRange(OrderHudRules.BuildDineIn(key, _requests, id => SharersOf(id, minimumShare), remain, total, rate));
	}

	/// <summary>Remaining / full patience in seconds (vanilla CCustomerSettings.RemainingSeconds); inactive patience = a full bar.</summary>
	internal static void Seconds(CPatience p, CCustomerSettings settings, out float remain, out float total)
	{
		float per = settings.Patience[p.Reason];
		if (float.IsNaN(per) || float.IsInfinity(per) || per <= 0f)
		{
			per = 1f;
		}
		if (!p.Active)
		{
			remain = per;
			total = per;
			return;
		}
		total = Math.Max(0.01f, p.StartTime * per);
		remain = Math.Max(0f, p.RemainingTime * per);
	}

	/// <summary>Vanilla AcceptIntoOrderSatisfaction: max(Item.MaxOrderSharers, Ordering.MinimumShare).</summary>
	internal static int SharersOf(int itemId, int minimumShare)
	{
		int max = 0;
		if (GameData.Main != null && GameData.Main.TryGet<Item>(itemId, out Item item, warn_if_fail: false))
		{
			max = item.MaxOrderSharers;
		}
		return Math.Max(max, minimumShare);
	}

	internal static void ReadRequests(EntityManager em, DynamicBuffer<CWaitingForItem> buffer, List<OrderHudRequest> into)
	{
		into.Clear();
		for (int i = 0; i < buffer.Length; i++)
		{
			CWaitingForItem w = buffer[i];
			int id = w.ItemID;
			int[] comps = OrderHudEntry.NoComponents;
			int originalId = 0;
			int[] originalComps = null;
			if (w.Item != Entity.Null && em.Exists(w.Item) && em.HasComponent<CItem>(w.Item))
			{
				CItem item = em.GetComponentData<CItem>(w.Item);
				if (item.ID != 0)
				{
					id = item.ID;
				}
				comps = Components(item.Items);
				if (em.HasComponent<COriginalOrderBeforePiecemeal>(w.Item))
				{
					// Partly served piecemeal dish: vanilla SatisfySimilarOrders shares on the original order (the icon keeps the current state).
					COriginalOrderBeforePiecemeal original = em.GetComponentData<COriginalOrderBeforePiecemeal>(w.Item);
					originalId = original.ItemID != 0 ? original.ItemID : id;
					originalComps = Components(original.OriginalItems);
				}
			}
			into.Add(new OrderHudRequest
			{
				Key = Key(w.Item),
				Member = w.MemberIndex,
				ItemId = id,
				Components = comps,
				OriginalItemId = originalId,
				OriginalComponents = originalComps,
				Satisfied = w.Satisfied,
				Extra = w.Extra,
				ExtraRequested = w.ExtraRequested,
				ExtraSatisfied = w.ExtraSatisfied
			});
		}
	}

	/// <summary>The component ids of an item as vanilla keeps them (CItem.Items: the icon variant and, unless partly served, the equivalence key).</summary>
	internal static int[] Components(ItemList items)
	{
		if (items.Count == 0)
		{
			return OrderHudEntry.NoComponents;
		}
		int[] all = new int[items.Count];
		for (int i = 0; i < items.Count; i++)
		{
			all[i] = items[i];
		}
		return all;
	}

	internal static string Key(Entity e) => e.Index.ToString(CultureInfo.InvariantCulture) + "v" + e.Version.ToString(CultureInfo.InvariantCulture);
}
