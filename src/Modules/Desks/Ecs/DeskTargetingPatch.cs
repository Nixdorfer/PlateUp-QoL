using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using KitchenData;
using PlateUpQoL.Desks.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Desks.Ecs;

/// <summary>
/// Replaces <c>DeskPickTarget.OnUpdate</c> while the module and the "Targeting" setting are on (desks.md §4.1):
/// same timing as vanilla (retarget every RetargetTime), but the candidates are every cabinet in the scope
/// (default: the whole restaurant), filtered by vanilla's own <c>MeetsConditions</c> and the desk kind's disabled
/// set, and taken in priority order. Desks of an unknown kind or a kind switched off keep vanilla's pick.
/// Only CDeskTarget values are written (no structural change).
/// </summary>
internal static class DeskTargetingPatch
{
	private static Func<DeskPickTarget, Entity, CDeskTarget, bool, bool> _meets;

	private static World _queriesWorld;

	private static EntityQuery _deskQuery;

	private static EntityQuery _timeQuery;

	private static bool _warned;

	public static void Apply(Harmony harmony)
	{
		MethodInfo onUpdate = AccessTools.Method(typeof(DeskPickTarget), "OnUpdate");
		MethodInfo meets = AccessTools.Method(typeof(DeskPickTarget), "MeetsConditions");
		if (onUpdate == null)
		{
			DesksModule.Warn("DeskPickTarget.OnUpdate not found: desk targeting stays vanilla");
			return;
		}
		if (meets != null)
		{
			try
			{
				_meets = AccessTools.MethodDelegate<Func<DeskPickTarget, Entity, CDeskTarget, bool, bool>>(meets);
			}
			catch (Exception ex)
			{
				DesksModule.Warn("MeetsConditions delegate failed, using a copy of its rules: " + ex.Message);
			}
		}
		harmony.Patch(onUpdate, prefix: new HarmonyMethod(typeof(DeskTargetingPatch), nameof(Prefix)));
	}

	private static bool Prefix(DeskPickTarget __instance)
	{
		if (!DesksModule.Active || !DesksSettings.Targeting || !DeskHost.Live)
		{
			return true;
		}
		try
		{
			return !Run(__instance);
		}
		catch (Exception ex)
		{
			if (!_warned)
			{
				_warned = true;
				DesksModule.Warn("targeting failed, vanilla takes over this frame: " + ex);
			}
			return true;
		}
	}

	/// <summary>Returns false when it could not run (vanilla then runs instead).</summary>
	private static bool Run(DeskPickTarget system)
	{
		World world = system.World;
		EntityManager em = system.EntityManager;
		if (_queriesWorld != world)
		{
			_queriesWorld = world;
			_deskQuery = em.CreateEntityQuery(ComponentType.ReadWrite<CDeskTarget>(), ComponentType.ReadOnly<CPosition>());
			_timeQuery = em.CreateEntityQuery(ComponentType.ReadOnly<SGameTime>());
		}
		if (_timeQuery.CalculateEntityCount() != 1)
		{
			return false;
		}
		TileManager tiles = world.GetExistingSystem<TileManager>();
		if (tiles == null)
		{
			return false;
		}
		float time = _timeQuery.GetSingleton<SGameTime>().TotalTime;
		DeskModel model = DeskHost.Model;
		using NativeArray<Entity> desks = _deskQuery.ToEntityArray(Allocator.Temp);
		// Targets held by desks that don't retarget this frame count as claimed for their kind.
		HashSet<int>[] claimed = new HashSet<int>[DeskKinds.Count];
		for (int k = 0; k < DeskKinds.Count; k++)
		{
			claimed[k] = new HashSet<int>();
		}
		foreach (Entity desk in desks)
		{
			CDeskTarget t = em.GetComponentData<CDeskTarget>(desk);
			DeskKind? kind = DeskClassifier.KindOf(em, desk, in t);
			if (kind.HasValue && !(t.NextTarget < time) && t.Target != default(Entity))
			{
				int id = DeskHost.CabIdOf(t.Target);
				if (id != 0)
				{
					claimed[(int)kind.Value].Add(id);
				}
			}
		}
		foreach (Entity desk in desks)
		{
			CDeskTarget target = em.GetComponentData<CDeskTarget>(desk);
			if (!(target.NextTarget < time))
			{
				continue;
			}
			bool needsEnchant = em.HasComponent<CDeskRequiresEnchantment>(desk);
			Vector3 pos = em.GetComponentData<CPosition>(desk).Position;
			target.Target = default(Entity);
			target.NextTarget = time + target.RetargetTime;
			DeskKind? kind = DeskClassifier.KindOf(em, desk, in target);
			if (!kind.HasValue || !DesksSettings.KindOn(kind.Value))
			{
				target.Target = VanillaPick(system, em, tiles, pos, target, needsEnchant);
			}
			else
			{
				HashSet<Entity> scope = Scope(em, tiles, pos);
				CDeskTarget conditions = target;
				int pick = TargetPicker.Pick(model.OrderOf(kind.Value), model.DisabledOf(kind.Value), delegate(int id)
				{
					return DeskHost.EntityOf.TryGetValue(id, out var cab) && (scope == null || scope.Contains(cab)) && !em.HasComponent<CHeldBy>(cab) && Meets(system, em, cab, conditions, needsEnchant);
				}, claimed[(int)kind.Value], DesksSettings.UsePriority, DesksSettings.AvoidSameCabinet, (int n) => UnityEngine.Random.Range(0, n));
				if (pick != 0)
				{
					target.Target = DeskHost.EntityOf[pick];
					claimed[(int)kind.Value].Add(pick);
				}
			}
			em.SetComponentData(desk, target);
		}
		return true;
	}

	/// <summary>Cabinet entities the scope allows (null = all of them).</summary>
	private static HashSet<Entity> Scope(EntityManager em, TileManager tiles, Vector3 deskPos)
	{
		switch (DesksSettings.Scope)
		{
		case DeskScope.Adjacent:
		{
			HashSet<Entity> set = new HashSet<Entity>();
			int room = tiles.GetRoom(deskPos);
			foreach (LayoutPosition offset in LayoutHelpers.AllNearby)
			{
				Vector3 p = deskPos + (Vector3)offset;
				if (tiles.GetRoom(p) == room)
				{
					Entity occupant = tiles.GetOccupant(p);
					if (occupant != default(Entity))
					{
						set.Add(occupant);
					}
				}
			}
			return set;
		}
		case DeskScope.Room:
		{
			HashSet<Entity> set = new HashSet<Entity>();
			int room = tiles.GetRoom(deskPos);
			foreach (KeyValuePair<int, Entity> pair in DeskHost.EntityOf)
			{
				if (em.Exists(pair.Value) && em.HasComponent<CPosition>(pair.Value) && tiles.GetRoom(em.GetComponentData<CPosition>(pair.Value).Position) == room)
				{
					set.Add(pair.Value);
				}
			}
			return set;
		}
		default:
			return null;
		}
	}

	/// <summary>Vanilla's pick, copied: a random start among the 8 neighbours, same room, first that meets the conditions.</summary>
	private static Entity VanillaPick(DeskPickTarget system, EntityManager em, TileManager tiles, Vector3 pos, CDeskTarget target, bool needsEnchant)
	{
		int count = LayoutHelpers.AllNearby.Count;
		int start = UnityEngine.Random.Range(0, count);
		int room = tiles.GetRoom(pos);
		for (int i = 0; i < count; i++)
		{
			LayoutPosition offset = LayoutHelpers.AllNearby[(i + start) % count];
			Vector3 p = pos + (Vector3)offset;
			Entity occupant = tiles.GetOccupant(p);
			if (room == tiles.GetRoom(p) && Meets(system, em, occupant, target, needsEnchant))
			{
				return occupant;
			}
		}
		return default(Entity);
	}

	private static bool Meets(DeskPickTarget system, EntityManager em, Entity cab, CDeskTarget conditions, bool needsEnchant)
	{
		if (cab == default(Entity) || !em.Exists(cab))
		{
			return false;
		}
		if (_meets != null)
		{
			return _meets(system, cab, conditions, needsEnchant);
		}
		// Fallback: the same rules as vanilla DeskPickTarget.MeetsConditions (1.6).
		if (!em.HasComponent<CBlueprintStore>(cab))
		{
			return false;
		}
		CBlueprintStore store = em.GetComponentData<CBlueprintStore>(cab);
		if (!store.InUse)
		{
			return false;
		}
		Appliance appliance = DeskClassifier.Appliance(store.ApplianceID);
		if (needsEnchant && (store.HasBeenUpgraded || appliance == null || !appliance.HasEnchantments))
		{
			return false;
		}
		if (conditions.RequireMakeFree && (store.Price <= 1 || store.HasBeenMadeFree))
		{
			return false;
		}
		if (conditions.RequireCopyable && (store.HasBeenCopied || em.HasComponent<CBlueprintStoreOriginalIsCopy>(cab)))
		{
			return false;
		}
		if (conditions.RequireUpgrade && (store.HasBeenUpgraded || appliance == null || !appliance.HasUpgrades))
		{
			return false;
		}
		// What UpgradeChoicePatch's MeetsConditions postfix adds to vanilla's rules.
		return !(DesksSettings.UpgradeChoice && UpgradeChoicePatch.Reserved(cab, conditions, needsEnchant));
	}
}
