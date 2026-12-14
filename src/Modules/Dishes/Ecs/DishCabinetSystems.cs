using System.Collections.Generic;
using Kitchen;
using Kitchen.ShopBuilder;
using KitchenMods;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Dishes.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Dishes.Ecs;

/// <summary>Shared reads of a placed cabinet / neighbour (host ECS).</summary>
internal static class DishCabinetEcs
{
	public static bool IsBlocked(EntityManager em, Entity e)
	{
		return em.HasComponent<CPreventUse>(e) || em.HasComponent<CPreventItemTransfer>(e) || em.HasComponent<CHeldAppliance>(e) || em.HasComponent<CIsOnFire>(e) || em.HasComponent<CHasFireSubEntity>(e);
	}

	public static DishCabinetState State(EntityManager em, Entity e, CItemProvider provider, CTakesDuration duration)
	{
		return new DishCabinetState
		{
			Available = provider.Available,
			Maximum = provider.Maximum,
			HoldsDirty = provider.Matches(DishCabinetGdo.PlateDirtyId),
			HoldsClean = provider.Matches(DishCabinetGdo.PlateId),
			Inactive = em.HasComponent<CIsInactive>(e),
			DurationActive = duration.Active,
			Blocked = IsBlocked(em, e)
		};
	}
}

/// <summary>
/// Before vanilla <see cref="UpdateTakesDuration"/> each frame (host): (1) keeps every idle cabinet's wash duration at
/// vanilla Dish Washer duration ÷ F1 speed (K-U4; vanilla copies Total into Remaining when a wash starts, so a running wash keeps
/// its length); (2) starts a cabinet holding 8 dirty plates by removing CIsInactive (what vanilla TriggerActivation does on a
/// press); (3) keeps the Dish Washer → cabinet upgrade link in step with the module gate. Gate closed: (3) only (link removed),
/// placed cabinets work like a vanilla Dish Washer with 8 slots (custom GDOs cannot be unloaded hot, same as B3).
/// Day and night: at night vanilla ReplaceLimitedProvidersAtNight empties the cabinet every frame, so nothing happens there.
/// </summary>
[UpdateInGroup(typeof(HighPriorityInteractionGroup))]
[UpdateBefore(typeof(UpdateTakesDuration))]
public class DishCabinetAutoStartSystem : GameSystemBase, IModSystem
{
	private EntityQuery _cabinets;

	/// <summary>Cabinets started by this system since the game started (self-test).</summary>
	public static int Started { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_cabinets = GetEntityQuery(typeof(CAppliance), typeof(CItemProvider), typeof(CTakesDuration), typeof(CPosition));
	}

	protected override void OnUpdate()
	{
		bool open = QolGate.Dishes;
		DishCabinetGdo.SyncUpgrade(open);
		if (DishCabinetGdo.Id == 0)
		{
			return;
		}
		if (!open)
		{
			// Module off = vanilla: idle cabinets go back to the vanilla Dish Washer duration (a running wash keeps its length).
			ResetIdleTotals(includeSaved: false);
			return;
		}
		float wanted = DishCabinetRules.WashTotal(DishCabinetGdo.VanillaTotal, DishesSettings.SpeedNow);
		bool autoStart = DishesSettings.AutoStartOn;
		using NativeArray<Entity> entities = _cabinets.ToEntityArray(Allocator.Temp);
		using NativeArray<CAppliance> appliances = _cabinets.ToComponentDataArray<CAppliance>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			if (appliances[i].ID != DishCabinetGdo.Id)
			{
				continue;
			}
			Entity e = entities[i];
			CTakesDuration duration = EntityManager.GetComponentData<CTakesDuration>(e);
			if (DishCabinetRules.ShouldSyncTotal(duration.Total, wanted, duration.Active))
			{
				duration.Total = wanted;
				EntityManager.SetComponentData(e, duration);
			}
			CItemProvider provider = EntityManager.GetComponentData<CItemProvider>(e);
			if (DishCabinetRules.ShouldAutoStart(DishCabinetEcs.State(EntityManager, e, provider, duration), autoStart))
			{
				EntityManager.RemoveComponent<CIsInactive>(e);
				Started++;
			}
		}
	}

	/// <summary>
	/// The save holds the cabinet as a vanilla Dish Washer (QolGdoSaveSwap), and FullWorldSave writes CTakesDuration as is: put the
	/// vanilla duration back first so the F1 speed never outlives QoL in a save. The swap may already have run (hook order is not
	/// fixed), so a Dish Washer id with the cabinet's 8 slots counts too. With the module on, the next frame syncs the speed again.
	/// </summary>
	public override void BeforeSaving(SaveSystemType system_type)
	{
		base.BeforeSaving(system_type);
		if (DishCabinetGdo.Id != 0)
		{
			ResetIdleTotals(includeSaved: true);
		}
	}

	/// <summary>Idle cabinets (and, with <paramref name="includeSaved"/>, swapped 8-slot Dish Washers) → vanilla duration.</summary>
	internal void ResetIdleTotals(bool includeSaved)
	{
		float vanilla = DishCabinetRules.WashTotal(DishCabinetGdo.VanillaTotal, 1f);
		using NativeArray<Entity> entities = _cabinets.ToEntityArray(Allocator.Temp);
		using NativeArray<CAppliance> appliances = _cabinets.ToComponentDataArray<CAppliance>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			int id = appliances[i].ID;
			Entity e = entities[i];
			bool cabinet = id == DishCabinetGdo.Id || (includeSaved && id == DishCabinetGdo.DishWasherId && EntityManager.GetComponentData<CItemProvider>(e).Maximum == DishCabinetRules.Capacity);
			if (!cabinet)
			{
				continue;
			}
			CTakesDuration duration = EntityManager.GetComponentData<CTakesDuration>(e);
			if (DishCabinetRules.ShouldSyncTotal(duration.Total, vanilla, duration.Active))
			{
				duration.Total = vanilla;
				EntityManager.SetComponentData(e, duration);
			}
		}
	}
}

/// <summary>
/// After the item transfers of the frame (host): an idle cabinet holding clean plates moves one plate every
/// <see cref="DishCabinetRules.UnloadInterval"/> s to the first neighbouring plate stack that takes it (door side, right, left,
/// back; <see cref="DishCabinetRules.PickUnloadTarget"/>). Components are re-read every time (a player may have taken a plate this
/// frame). When the last plate leaves, vanilla ChangeProviderWhenEmpty turns the cabinet back to dirty plates. Timers are kept in
/// memory only (no save component).
/// </summary>
[UpdateInGroup(typeof(InteractionGroup))]
[UpdateAfter(typeof(ItemTransferGroup))]
public class DishCabinetAutoUnloadSystem : GameSystemBase, IModSystem
{
	private EntityQuery _cabinets;

	private readonly Dictionary<Entity, float> _next = new Dictionary<Entity, float>();

	private readonly List<DishUnloadTarget> _targets = new List<DishUnloadTarget>(4);

	private readonly List<Entity> _targetEntities = new List<Entity>(4);

	/// <summary>Plates moved since the game started (self-test).</summary>
	public static int Moved { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_cabinets = GetEntityQuery(typeof(CAppliance), typeof(CItemProvider), typeof(CTakesDuration), typeof(CPosition));
	}

	protected override void OnUpdate()
	{
		if (!QolGate.Dishes || DishCabinetGdo.Id == 0 || !DishesSettings.AutoUnloadOn)
		{
			_next.Clear();
			return;
		}
		float now = Time.TotalTime;
		using NativeArray<Entity> entities = _cabinets.ToEntityArray(Allocator.Temp);
		using NativeArray<CAppliance> appliances = _cabinets.ToComponentDataArray<CAppliance>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			if (appliances[i].ID != DishCabinetGdo.Id)
			{
				continue;
			}
			Entity e = entities[i];
			CItemProvider provider = EntityManager.GetComponentData<CItemProvider>(e);
			CTakesDuration duration = EntityManager.GetComponentData<CTakesDuration>(e);
			if (!DishCabinetRules.CanUnload(DishCabinetEcs.State(EntityManager, e, provider, duration), settingOn: true))
			{
				_next.Remove(e);
				continue;
			}
			if (!_next.TryGetValue(e, out float due))
			{
				_next[e] = now + DishCabinetRules.UnloadInterval;
				continue;
			}
			if (now < due)
			{
				continue;
			}
			_next[e] = now + DishCabinetRules.UnloadInterval;
			Entity target = PickTarget(e);
			if (target == Entity.Null)
			{
				continue;
			}
			CItemProvider into = EntityManager.GetComponentData<CItemProvider>(target);
			into.Available++;
			EntityManager.SetComponentData(target, into);
			provider.Available--;
			EntityManager.SetComponentData(e, provider);
			Moved++;
		}
		if (_next.Count > 64)
		{
			List<Entity> gone = new List<Entity>();
			foreach (Entity k in _next.Keys)
			{
				if (!EntityManager.Exists(k))
				{
					gone.Add(k);
				}
			}
			foreach (Entity k in gone)
			{
				_next.Remove(k);
			}
		}
	}

	private Entity PickTarget(Entity cabinet)
	{
		CPosition pos = EntityManager.GetComponentData<CPosition>(cabinet);
		Vector3 forward = pos.Forward(1f);
		DishTileStep[] order = DishCabinetRules.NeighbourOrder(DishCabinetRules.DoorStep(forward.x, forward.z));
		IntVector3 from = new IntVector3(pos.Position);
		_targets.Clear();
		_targetEntities.Clear();
		foreach (DishTileStep step in order)
		{
			IntVector3 at = new IntVector3(from.x + step.X, from.y, from.z + step.Z);
			Entity n = TileManager.GetOccupant(at);
			DishUnloadTarget t = default(DishUnloadTarget);
			if (n != Entity.Null && n != cabinet && EntityManager.Exists(n) && EntityManager.HasComponent<CItemProvider>(n))
			{
				CItemProvider p = EntityManager.GetComponentData<CItemProvider>(n);
				t.Exists = true;
				t.ProvidesPlate = p.Matches(DishCabinetGdo.PlateId);
				t.PreventReturns = p.PreventReturns;
				t.DirectInsertionOnly = p.DirectInsertionOnly;
				t.Available = p.Available;
				t.Maximum = p.Maximum;
				t.Blocked = DishCabinetEcs.IsBlocked(EntityManager, n);
				t.IsWasher = EntityManager.HasComponent<CChangeProviderWhenEmpty>(n) || EntityManager.HasComponent<CChangeProviderAfterDuration>(n);
				t.Reachable = TileManager.CanReach(from, at);
			}
			_targets.Add(t);
			_targetEntities.Add(n);
		}
		int pick = DishCabinetRules.PickUnloadTarget(_targets);
		return pick < 0 ? Entity.Null : _targetEntities[pick];
	}
}

/// <summary>
/// Shop filter (design §4.3 "Picker 商店过滤": each module filters its own appliance): with the module off the cabinet is removed
/// from the shop pool (blueprints, desks); placed cabinets stay. With the module on nothing is touched (vanilla filters decide).
/// </summary>
public class DishCabinetShopFilter : ShopBuilderFilter, IModSystem
{
	private EntityQuery _options;

	/// <summary>Options removed by this filter since the game started (self-test).</summary>
	public static int Removed { get; private set; }

	protected override void Initialise()
	{
		base.Initialise();
		_options = GetEntityQuery(typeof(CShopBuilderOption));
	}

	protected override void Filter()
	{
		if (QolGate.Dishes || DishCabinetGdo.Id == 0)
		{
			return;
		}
		using NativeArray<Entity> entities = _options.ToEntityArray(Allocator.Temp);
		using NativeArray<CShopBuilderOption> options = _options.ToComponentDataArray<CShopBuilderOption>(Allocator.Temp);
		for (int i = 0; i < entities.Length; i++)
		{
			CShopBuilderOption o = options[i];
			if (o.Appliance != DishCabinetGdo.Id || o.IsRemoved)
			{
				continue;
			}
			o.IsRemoved = true;
			EntityManager.SetComponentData(entities[i], o);
			Removed++;
		}
	}
}
