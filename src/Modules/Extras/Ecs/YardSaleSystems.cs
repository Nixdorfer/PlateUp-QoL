using System;
using System.Collections.Generic;
using Kitchen;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Net;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Extras.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Extras.Ecs;

/// <summary>Host helpers of the yard sale: per-kind price from the world (tracked lowest blueprint price + appliance data).</summary>
public static class YardSaleGame
{
	/// <summary>Module gate open and F1 "yard sale" on (host value).</summary>
	public static bool FeatureOn => QolGate.Extras && ExtrasSettings.YardSaleOn;

	/// <summary>
	/// The price trackers: entities with only the vanilla <c>CApplianceInfo</c> + <c>CImmovable</c> (no view), one per appliance kind,
	/// <c>Price</c> = lowest blueprint price seen. The same scheme as TrashToCash / YardSale, so their saves carry over both ways; no
	/// QoL component is saved.
	/// </summary>
	public static EntityQueryDesc TrackerQuery => new EntityQueryDesc
	{
		All = new ComponentType[] { typeof(CApplianceInfo), typeof(CImmovable) },
		None = new ComponentType[] { typeof(CLinkedView), typeof(CRequiresView), typeof(CAppliance), typeof(CPosition) }
	};

	public static Dictionary<int, int> ReadTracked(EntityQuery trackers)
	{
		Dictionary<int, int> d = new Dictionary<int, int>();
		using NativeArray<CApplianceInfo> infos = trackers.ToComponentDataArray<CApplianceInfo>(Allocator.Temp);
		foreach (CApplianceInfo info in infos)
		{
			d[info.ID] = d.TryGetValue(info.ID, out int p) ? Math.Min(p, info.Price) : info.Price;
		}
		return d;
	}

	/// <summary>The facts of one appliance entity (<paramref name="tracked"/>: kind → lowest blueprint price).</summary>
	public static YardSaleFacts Facts(EntityManager em, Entity e, Dictionary<int, int> tracked, out int kind)
	{
		kind = em.HasComponent<CAppliance>(e) ? em.GetComponentData<CAppliance>(e).ID : 0;
		YardSaleFacts f = new YardSaleFacts
		{
			MarkedForDeletion = em.HasComponent<CDestroyApplianceAtDay>(e),
			IsDecor = em.HasComponent<CApplyDecor>(e),
			IsForSale = em.HasComponent<CForSale>(e) || em.HasComponent<CApplianceBlueprint>(e),
			Excluded = em.HasComponent<CImmovable>(e) || em.HasComponent<CUnsellableAppliance>(e) || em.HasComponent<CHeldAppliance>(e)
		};
		if (f.MarkedForDeletion)
		{
			f.HideBin = em.GetComponentData<CDestroyApplianceAtDay>(e).HideBin;
		}
		if (kind != 0 && GameData.Main != null && GameData.Main.TryGet<Appliance>(kind, out Appliance gdo, warn_if_fail: false))
		{
			f.Known = true;
			f.PurchaseCost = gdo.PurchaseCost;
		}
		if (tracked != null && tracked.TryGetValue(kind, out int min))
		{
			f.TrackedMin = min;
		}
		return f;
	}
}

/// <summary>
/// Host, at night: remembers the lowest blueprint price per appliance kind (<c>CApplianceBlueprint + CForSale</c> placed in the
/// restaurant) in the vanilla-component tracker entities (<see cref="YardSaleGame.TrackerQuery"/>). A free or discounted blueprint lowers
/// the price for the whole kind (the YardSale "anti-cheat"; documented in F1). Runs while the yard sale is on.
/// </summary>
public class YardSalePriceTracker : NightSystem, IModSystem
{
	private EntityQuery _blueprints;

	private EntityQuery _trackers;

	private float _next;

	protected override void Initialise()
	{
		base.Initialise();
		_blueprints = GetEntityQuery(new EntityQueryDesc
		{
			All = new ComponentType[] { typeof(CApplianceBlueprint), typeof(CForSale), typeof(CLinkedView) }
		});
		_trackers = GetEntityQuery(YardSaleGame.TrackerQuery);
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Extras || !YardSaleGame.FeatureOn || _blueprints.IsEmpty)
		{
			return;
		}
		if (UnityEngine.Time.realtimeSinceStartup < _next)
		{
			return;
		}
		_next = UnityEngine.Time.realtimeSinceStartup + 0.5f;
		Track(EntityManager, _blueprints, _trackers);
	}

	/// <summary>One pass (also called by the self-test): lowers / creates the tracker of every blueprint kind.</summary>
	public static int Track(EntityManager em, EntityQuery blueprints, EntityQuery trackers)
	{
		Dictionary<int, int> seen = new Dictionary<int, int>();
		using (NativeArray<CApplianceBlueprint> bps = blueprints.ToComponentDataArray<CApplianceBlueprint>(Allocator.Temp))
		using (NativeArray<CForSale> sales = blueprints.ToComponentDataArray<CForSale>(Allocator.Temp))
		{
			for (int i = 0; i < bps.Length; i++)
			{
				int kind = bps[i].Appliance;
				if (kind == 0)
				{
					continue;
				}
				seen[kind] = YardSaleRules.Track(seen.TryGetValue(kind, out int p) ? p : (int?)null, sales[i].Price);
			}
		}
		if (seen.Count == 0)
		{
			return 0;
		}
		Dictionary<int, Entity> byKind = new Dictionary<int, Entity>();
		using (NativeArray<Entity> ents = trackers.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity t in ents)
			{
				int id = em.GetComponentData<CApplianceInfo>(t).ID;
				if (!byKind.ContainsKey(id))
				{
					byKind[id] = t;
				}
			}
		}
		int changed = 0;
		foreach (KeyValuePair<int, int> kv in seen)
		{
			if (byKind.TryGetValue(kv.Key, out Entity t))
			{
				CApplianceInfo info = em.GetComponentData<CApplianceInfo>(t);
				int lower = YardSaleRules.Track(info.Price, kv.Value);
				if (lower != info.Price)
				{
					info.Price = lower;
					em.SetComponentData(t, info);
					changed++;
				}
				continue;
			}
			Entity n = em.CreateEntity(typeof(CApplianceInfo), typeof(CImmovable));
			em.SetComponentData(n, new CApplianceInfo
			{
				ID = kv.Key,
				Mode = CApplianceInfo.ApplianceInfoMode.Shop,
				Price = Math.Max(0, kv.Value)
			});
			changed++;
		}
		return changed;
	}
}

/// <summary>
/// Host, at night: the per-kind sale price of every appliance vanilla has marked for deletion, broadcast as <c>ys.prices</c> when it
/// changes and every few seconds (late joiners). Each player draws the tags from it (<see cref="View.YardSaleTags"/>); an empty table
/// while the yard sale is off.
/// </summary>
public class YardSalePriceBroadcast : NightSystem, IModSystem
{
	private EntityQuery _marked;

	private EntityQuery _trackers;

	private string _last;

	private float _nextRepeat;

	private float _nextScan;

	/// <summary>The latest table the host computed (self-test).</summary>
	public static string LastTable;

	protected override void Initialise()
	{
		base.Initialise();
		_marked = GetEntityQuery(new EntityQueryDesc
		{
			All = new ComponentType[] { typeof(CAppliance), typeof(CDestroyApplianceAtDay) }
		});
		_trackers = GetEntityQuery(YardSaleGame.TrackerQuery);
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Extras)
		{
			return;
		}
		float now = UnityEngine.Time.realtimeSinceStartup;
		if (now < _nextScan)
		{
			return;
		}
		_nextScan = now + 0.25f;
		string table = YardSaleRules.FormatTable(ExtrasSettings.Percent, YardSaleGame.FeatureOn ? Prices(EntityManager, _marked, _trackers, ExtrasSettings.Percent) : new Dictionary<int, int>());
		if (table == _last && now < _nextRepeat)
		{
			return;
		}
		_last = table;
		LastTable = table;
		_nextRepeat = now + YardSaleRules.RepeatSeconds;
		QolNet.Push(QolNetTopics.YsPrices, table);
	}

	/// <summary>kind → price of the marked appliances that would be sold (price &gt; 0).</summary>
	public static Dictionary<int, int> Prices(EntityManager em, EntityQuery marked, EntityQuery trackers, int percent)
	{
		Dictionary<int, int> tracked = YardSaleGame.ReadTracked(trackers);
		Dictionary<int, int> prices = new Dictionary<int, int>();
		using NativeArray<Entity> ents = marked.ToEntityArray(Allocator.Temp);
		foreach (Entity e in ents)
		{
			YardSaleFacts f = YardSaleGame.Facts(em, e, tracked, out int kind);
			int price = YardSaleRules.SellPrice(in f, percent);
			if (price > 0)
			{
				prices[kind] = price;
			}
		}
		return prices;
	}
}

/// <summary>
/// Host, first update of the day, right before vanilla <c>DestroyAppliancesAtDay</c> deletes everything left outside: pays the sale
/// price of each sellable one into <c>SMoney</c> and records one money event (identifier = the Bin appliance, shown as "Yard sale" by
/// <see cref="View.YardSaleRowPatch"/>). Vanilla still deletes them. Module gate or F1 off = vanilla (deleted for nothing).
/// </summary>
[UpdateBefore(typeof(DestroyAppliancesAtDay))]
public class YardSaleSellSystem : StartOfDaySystem, IModSystem
{
	public struct Sale
	{
		public int Day;

		public int Count;

		public int Sum;

		public int Marked;
	}

	/// <summary>The last sale (self-test / diagnostics).</summary>
	public static Sale Last;

	private EntityQuery _marked;

	private EntityQuery _trackers;

	private EntityQuery _money;

	protected override void Initialise()
	{
		base.Initialise();
		_marked = GetEntityQuery(new EntityQueryDesc
		{
			All = new ComponentType[] { typeof(CAppliance), typeof(CDestroyApplianceAtDay) }
		});
		_trackers = GetEntityQuery(YardSaleGame.TrackerQuery);
		_money = GetEntityQuery(typeof(SMoney));
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Extras || !YardSaleGame.FeatureOn || _marked.IsEmpty || _money.CalculateEntityCount() != 1)
		{
			return;
		}
		try
		{
			Sell();
		}
		catch (Exception ex)
		{
			Debug.LogError(ExtrasModule.LogPrefix + "yard sale failed: " + ex);
		}
	}

	private void Sell()
	{
		int percent = ExtrasSettings.Percent;
		Dictionary<int, int> tracked = YardSaleGame.ReadTracked(_trackers);
		List<int> prices = new List<int>();
		int marked = 0;
		using (NativeArray<Entity> ents = _marked.ToEntityArray(Allocator.Temp))
		{
			foreach (Entity e in ents)
			{
				marked++;
				YardSaleFacts f = YardSaleGame.Facts(EntityManager, e, tracked, out _);
				int price = YardSaleRules.SellPrice(in f, percent);
				if (price > 0)
				{
					prices.Add(price);
				}
			}
		}
		int sum = YardSaleRules.Sum(prices);
		int day = HasSingleton<SDay>() ? GetSingleton<SDay>().Day : -1;
		Last = new Sale { Day = day, Count = prices.Count, Sum = sum, Marked = marked };
		if (sum <= 0)
		{
			return;
		}
		SMoney money = _money.GetSingleton<SMoney>();
		long after = (long)money.Amount + sum;
		_money.SetSingleton((SMoney)(int)Math.Min(int.MaxValue, after));
		MoneyTracker.AddEvent(new EntityContext(EntityManager), YardSaleRules.MoneyRowId, sum);
		ExtrasModule.Log("yard sale day " + day + ": " + prices.Count + " of " + marked + " appliance(s) sold for " + sum + " (" + percent + "%)");
	}
}
