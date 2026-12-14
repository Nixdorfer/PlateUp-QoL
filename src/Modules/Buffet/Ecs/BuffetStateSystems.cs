using System.Collections.Generic;
using Kitchen;
using Kitchen.ShopBuilder;
using KitchenData;
using KitchenMods;
using PlateUpQoL.Buffet.Logic;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Net;
using PlateUpQoL.Core.Settings.Registry;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Buffet.Ecs;

/// <summary>
/// R5 (host): a group that leaves while a member still holds a plate (plate taken, order never completed — patience ran out, food
/// was taken away for good) leaves that plate on its table as a dirty plate, one per such order, before vanilla SpawnTableDirt runs.
/// </summary>
[UpdateInGroup(typeof(UpdateCustomerStatesGroup))]
[UpdateBefore(typeof(GroupHandleStartLeaving))]
public class QolBuffetPlateDrop : GameSystemBase, IModSystem
{
	private EntityQuery _leaving;

	/// <summary>Dirty plates left on tables since the game started (self-test).</summary>
	public static int Dropped { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_leaving = GetEntityQuery(typeof(CGroupStartLeaving), typeof(CWaitingForItem), typeof(CAssignedTable));
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Buffet || _leaving.IsEmpty)
		{
			return;
		}
		using NativeArray<Entity> groups = _leaving.ToEntityArray(Allocator.Temp);
		foreach (Entity group in groups)
		{
			Entity table = GetComponent<CAssignedTable>(group).Table;
			if (table == Entity.Null || !EntityManager.Exists(table) || !HasBuffer<CDirtItem>(table))
			{
				continue;
			}
			List<PlatePhase> phases = new List<PlatePhase>();
			foreach (CWaitingForItem o in GetBuffer<CWaitingForItem>(group).ToNativeArray(Allocator.Temp))
			{
				phases.Add(BuffetEcs.Phase(EntityManager, o));
			}
			int n = BuffetRules.PlatesLeftBehind(phases);
			if (n <= 0)
			{
				continue;
			}
			DynamicBuffer<CDirtItem> dirt = GetBuffer<CDirtItem>(table);
			for (int i = 0; i < n; i++)
			{
				dirt.Add(new CDirtItem { ID = BuffetRules.PlateDirty });
			}
			Dropped += n;
		}
	}
}

/// <summary>
/// Module switched off (host, once per switch): plated orders whose plate the override took go back to their full item list (the
/// chef can serve them the vanilla way again) and the held plate is left on the table as a dirty plate. Customers walking to a stack
/// go back to their seat by vanilla rules (no more acceptances). Vanilla piecemeal orders (CanBeOrderedPiecemeal) are not touched.
/// </summary>
public class QolBuffetCleanup : GameSystemBase, IModSystem
{
	private EntityQuery _groups;

	private bool _wasOpen = true;

	/// <summary>Orders given back their full list since the game started (self-test).</summary>
	public static int Restored { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_groups = GetEntityQuery(typeof(CWaitingForItem), typeof(CGroupMember));
	}

	protected override void OnUpdate()
	{
		if (QolGate.Buffet)
		{
			_wasOpen = true;
			return;
		}
		if (!_wasOpen)
		{
			return;
		}
		_wasOpen = false;
		Restored += RestoreAll(EntityManager, _groups);
	}

	/// <summary>Gives every held plated order its full list back (also used by the self-test); returns how many.</summary>
	public static int RestoreAll(EntityManager em, EntityQuery groups)
	{
		int restored = 0;
		using NativeArray<Entity> all = groups.ToEntityArray(Allocator.Temp);
		foreach (Entity group in all)
		{
			CWaitingForItem[] orders = em.GetBuffer<CWaitingForItem>(group).ToNativeArray(Allocator.Temp).ToArray();
			int plates = 0;
			foreach (CWaitingForItem o in orders)
			{
				if (BuffetEcs.Phase(em, o) != PlatePhase.Holding || !em.HasComponent<COriginalOrderBeforePiecemeal>(o.Item))
				{
					continue;
				}
				if (GameData.Main != null && GameData.Main.TryGet<Item>(o.ItemID, out Item dish, warn_if_fail: false) && dish.CanBeOrderedPiecemeal)
				{
					continue;
				}
				COriginalOrderBeforePiecemeal original = em.GetComponentData<COriginalOrderBeforePiecemeal>(o.Item);
				CItem item = em.GetComponentData<CItem>(o.Item);
				item.Items = original.OriginalItems;
				em.SetComponentData(o.Item, item);
				em.RemoveComponent<COriginalOrderBeforePiecemeal>(o.Item);
				plates++;
				restored++;
			}
			if (plates > 0 && em.HasComponent<CAssignedTable>(group))
			{
				Entity table = em.GetComponentData<CAssignedTable>(group).Table;
				if (table != Entity.Null && em.Exists(table) && em.HasComponent<CDirtItem>(table))
				{
					DynamicBuffer<CDirtItem> dirt = em.GetBuffer<CDirtItem>(table);
					for (int i = 0; i < plates; i++)
					{
						dirt.Add(new CDirtItem { ID = BuffetRules.PlateDirty });
					}
				}
			}
		}
		return restored;
	}
}

/// <summary>
/// R6 (host): vanilla buffets give the tables around them <c>SeatWithoutClear</c>, so new customers sit at dirty tables and the
/// dirty plates of a buffet day pile up. With F1 "clear tables before seating" the flag is computed again right after vanilla
/// ApplyTableModifiers from every active table modifier except the buffets' (decorations add theirs afterwards, untouched). Nothing is
/// written to the buffet entities (the modifier is recomputed every frame, so module off = vanilla at once).
/// </summary>
[UpdateInGroup(typeof(ApplyEffectsGroup))]
[UpdateAfter(typeof(ApplyTableModifiers))]
[UpdateBefore(typeof(ApplyDecorationModifiers))]
public class QolBuffetClearTable : GameSystemBase, IModSystem
{
	private EntityQuery _tables;

	/// <summary>Table sets whose SeatWithoutClear this system cleared since the game started (self-test).</summary>
	public static int Cleared { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_tables = GetEntityQuery(typeof(CTableSet), typeof(CTableSetModifier), typeof(CTableSetParts));
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Buffet || !BuffetSettings.RequireClearTableOn || _tables.IsEmpty)
		{
			return;
		}
		using NativeArray<Entity> tables = _tables.ToEntityArray(Allocator.Temp);
		foreach (Entity table in tables)
		{
			CTableSetModifier modifier = GetComponent<CTableSetModifier>(table);
			if (!modifier.OrderingModifiers.SeatWithoutClear)
			{
				continue;
			}
			bool fromBuffet;
			bool keep = SeatWithoutClearWithoutBuffets(table, out fromBuffet);
			if (keep || !fromBuffet)
			{
				continue;
			}
			modifier.OrderingModifiers.SeatWithoutClear = false;
			SetComponent(table, modifier);
			Cleared++;
		}
	}

	/// <summary>The flag from the table modifiers of everything affecting the set except buffet counters (same walk as vanilla).</summary>
	private bool SeatWithoutClearWithoutBuffets(Entity table, out bool fromBuffet)
	{
		fromBuffet = false;
		bool flag = false;
		HashSet<Entity> affecting = new HashSet<Entity>();
		DynamicBuffer<CTableSetParts> parts = GetBuffer<CTableSetParts>(table);
		Entity first = parts.Length > 0 ? parts[0].Entity : Entity.Null;
		for (int i = 0; i < parts.Length; i++)
		{
			Entity part = parts[i].Entity;
			if (part == Entity.Null || !EntityManager.Exists(part) || !Has<CAffectedBy.Marker>(part) || !HasBuffer<CAffectedBy>(part))
			{
				continue;
			}
			DynamicBuffer<CAffectedBy> by = GetBuffer<CAffectedBy>(part);
			for (int j = 0; j < by.Length; j++)
			{
				affecting.Add(by[j].Entity);
			}
		}
		foreach (Entity e in affecting)
		{
			if (e == Entity.Null || !EntityManager.Exists(e) || (e != first && Has<CEffectRangeTableSet>(e)))
			{
				continue;
			}
			bool active = Require(e, out CAppliesEffect applies) && applies.IsActive;
			if (!active || !Has<CTableModifier>(e))
			{
				continue;
			}
			bool seat = GetComponent<CTableModifier>(e).OrderingModifiers.SeatWithoutClear;
			if (Has<CProvidesBuffet>(e))
			{
				fromBuffet |= seat;
				continue;
			}
			flag |= seat;
		}
		return flag;
	}
}

/// <summary>
/// <c>buffet.platterMax</c> (host): every Buffet Platter holds the F1 number of portions (3–8); module off = vanilla 3. Before a save
/// the vanilla 3 is written back, so the number never outlives QoL in a save file; the next frame applies the setting again.
/// </summary>
public class QolBuffetPlatterCapacity : GameSystemBase, IModSystem
{
	private EntityQuery _platters;

	private float _next;

	protected override void Initialise()
	{
		base.Initialise();
		_platters = GetEntityQuery(typeof(CAppliance), typeof(CItemProvider), typeof(CProvidesBuffet));
	}

	protected override void OnUpdate()
	{
		bool open = QolGate.Buffet;
		if (_platters.IsEmpty || UnityEngine.Time.realtimeSinceStartup < _next)
		{
			return;
		}
		_next = UnityEngine.Time.realtimeSinceStartup + 0.25f;
		Apply(BuffetRules.PlatterMaximum(open, BuffetSettings.PlatterMaxNow));
	}

	/// <summary>Writes <paramref name="maximum"/> into every platter that differs; returns how many changed.</summary>
	internal int Apply(int maximum)
	{
		int changed = 0;
		using NativeArray<Entity> entities = _platters.ToEntityArray(Allocator.Temp);
		foreach (Entity e in entities)
		{
			if (GetComponent<CAppliance>(e).ID != BuffetRules.BuffetPlatter)
			{
				continue;
			}
			CItemProvider provider = GetComponent<CItemProvider>(e);
			if (provider.Maximum == maximum)
			{
				continue;
			}
			provider.Maximum = maximum;
			SetComponent(e, provider);
			changed++;
		}
		return changed;
	}

	public override void BeforeSaving(SaveSystemType system_type)
	{
		base.BeforeSaving(system_type);
		Apply(BuffetRules.VanillaPlatterMax);
		_next = 0f;
	}
}

/// <summary>
/// R8 <c>buffet.alwaysInShop</c> (host): the Buffet Counter becomes purchasable in every season (vanilla: only the Christmas buffet
/// card hands it out); the heated counter and the platter stay its upgrades. Module off or setting off = the game data values the
/// game built, and the shop options are rebuilt either way.
/// </summary>
public class QolBuffetShopPool : GameSystemBase, IModSystem
{
	protected override void OnUpdate()
	{
		bool want = QolGate.Buffet && BuffetSettings.AlwaysInShopOn;
		if (BuffetShop.Sync(want))
		{
			using EntityQuery q = EntityManager.CreateEntityQuery(typeof(CreateShopOptions.SRequestRebuild));
			if (q.IsEmpty)
			{
				EntityManager.CreateEntity(typeof(CreateShopOptions.SRequestRebuild));
			}
		}
	}
}

/// <summary>The Buffet Counter's shop flags: the game's values and whether the override applied its own (static: game data is global).</summary>
public static class BuffetShop
{
	private static bool _applied;

	private static bool _origPurchasable;

	private static Season _origSeason;

	public static bool Applied => _applied;

	/// <summary>Game data rebuilt: the new objects carry the game's values again.</summary>
	public static void Reset()
	{
		_applied = false;
	}

	/// <summary>Applies / restores the flags; true when something changed (the shop must be rebuilt).</summary>
	public static bool Sync(bool want)
	{
		if (want == _applied || GameData.Main == null || !GameData.Main.TryGet<Appliance>(BuffetRules.BuffetCounter, out Appliance buffet, warn_if_fail: false))
		{
			return false;
		}
		if (want)
		{
			_origPurchasable = buffet.IsPurchasable;
			_origSeason = buffet.RestrictedToSeason;
			buffet.IsPurchasable = true;
			buffet.RestrictedToSeason = Season.Normal;
		}
		else
		{
			buffet.IsPurchasable = _origPurchasable;
			buffet.RestrictedToSeason = _origSeason;
		}
		_applied = want;
		return true;
	}
}

/// <summary>
/// R7 (host): pushes <c>buffet.plates</c> = the view ids of customers holding a plate, when the set changes and every second
/// (late joiners); module off pushes the empty set once. Every player draws the plates (<see cref="View.BuffetPlateView"/>).
/// </summary>
public class QolBuffetPlatesBroadcast : GameSystemBase, IModSystem
{
	private EntityQuery _groups;

	private string _last = "";

	private float _next;

	/// <summary>Pushes sent since the game started (self-test).</summary>
	public static int Pushes { get; private set; }

	/// <summary>The last payload pushed (self-test).</summary>
	public static string LastPayload { get; private set; } = "";

	protected override void Initialise()
	{
		base.Initialise();
		_groups = GetEntityQuery(typeof(CWaitingForItem), typeof(CGroupMember));
	}

	protected override void OnUpdate()
	{
		if (!QolNet.IsAuthority)
		{
			return;
		}
		string payload = QolGate.Buffet ? BuffetRules.EncodePlates(Holders(EntityManager, _groups)) : BuffetRules.EncodePlates(null);
		float now = UnityEngine.Time.realtimeSinceStartup;
		bool empty = payload == BuffetRules.EncodePlates(null);
		if (payload == _last && (empty || now < _next))
		{
			return;
		}
		_next = now + BuffetRules.PlatesPushPeriod;
		_last = payload;
		LastPayload = payload;
		Pushes++;
		QolNet.Push(QolNetTopics.BuffetPlates, payload);
	}

	/// <summary>View ids of the customers whose plated order holds its plate.</summary>
	public static List<int> Holders(EntityManager em, EntityQuery groups)
	{
		List<int> ids = new List<int>();
		using NativeArray<Entity> all = groups.ToEntityArray(Allocator.Temp);
		foreach (Entity group in all)
		{
			CWaitingForItem[] orders = em.GetBuffer<CWaitingForItem>(group).ToNativeArray(Allocator.Temp).ToArray();
			CGroupMember[] members = em.GetBuffer<CGroupMember>(group).ToNativeArray(Allocator.Temp).ToArray();
			foreach (CWaitingForItem o in orders)
			{
				if (o.Satisfied || o.MemberIndex < 0 || o.MemberIndex >= members.Length || BuffetEcs.Phase(em, o) != PlatePhase.Holding)
				{
					continue;
				}
				Entity customer = members[o.MemberIndex].Customer;
				if (customer != Entity.Null && em.Exists(customer) && em.HasComponent<CLinkedView>(customer))
				{
					ids.Add(em.GetComponentData<CLinkedView>(customer).Identifier.Identifier);
				}
			}
		}
		return ids;
	}
}
