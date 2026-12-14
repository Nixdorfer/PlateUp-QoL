using System;
using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using PlateUpQoL.Core;
using PlateUpQoL.Core.Settings.Registry;
using PlateUpQoL.Tables.Logic;
using Unity.Entities;
using UnityEngine;

namespace PlateUpQoL.Tables.Ecs;

/// <summary>
/// AssembleTableSets.JoinTableSets(set1, set2): refuse to join two sets of different axes. Every set holds one axis (induction:
/// only same-axis sets join, <see cref="TablesAxisSplit"/> splits rotated ones), so comparing the first parts is enough.
/// </summary>
[HarmonyPatch(typeof(AssembleTableSets), "JoinTableSets")]
public static class TablesJoinPatch
{
	/// <summary>Joins refused since start (self-test, diagnostics).</summary>
	public static int Refused { get; private set; }

	[HarmonyPriority(HarmonyLib.Priority.High)]
	public static bool Prefix(AssembleTableSets __instance, Entity set1, Entity set2)
	{
		if (!QolGate.Tables || !TablesSettings.SameAxisOn || set1 == set2)
		{
			return true;
		}
		try
		{
			EntityManager em = __instance.EntityManager;
			TableAxis? a = FirstAxis(em, set1);
			TableAxis? b = FirstAxis(em, set2);
			if (a.HasValue && b.HasValue && !TablesAxisRules.MayJoin(a.Value, b.Value, ruleOn: true))
			{
				Refused++;
				return false;
			}
		}
		catch (Exception ex)
		{
			TablesModule.Warn("join check failed, joining like vanilla: " + ex.Message);
		}
		return true;
	}

	private static TableAxis? FirstAxis(EntityManager em, Entity set)
	{
		if (!em.Exists(set) || !em.HasComponent<CTableSetParts>(set))
		{
			return null;
		}
		DynamicBuffer<CTableSetParts> parts = em.GetBuffer<CTableSetParts>(set);
		for (int i = 0; i < parts.Length; i++)
		{
			TableAxis? axis = TablesGame.AxisOf(em, parts[i].Entity);
			if (axis.HasValue)
			{
				return axis;
			}
		}
		return null;
	}
}

/// <summary>
/// PickUpAndDropAppliance.PerformDrop: the game turns a dropped appliance "back to the wall" (first other-room neighbour in
/// Up, Right, Left, Down order), identity in the middle of a room. For a joinable table (no PreventSitting side) that splits a
/// row along a side wall from the rest, so the facing becomes: the facing of a touching table that could join it (same
/// appliance, same room, not individual, same waiting kind; first in the game's order), else the facing it had before it was
/// picked up (<see cref="TablesFacingMemory"/>), else identity. Other appliances, blueprints and individual / bar tables keep
/// the vanilla rotation.
/// </summary>
[HarmonyPatch(typeof(PickUpAndDropAppliance), "PerformDrop")]
public static class TablesDropPatch
{
	/// <summary>Last override (self-test, diagnostics): table, chosen facing, source.</summary>
	public static (Entity Table, TableFacing Facing, DropFacingSource Source) Last { get; private set; }

	public static int Overrides { get; private set; }

	public static void Postfix(PickUpAndDropAppliance __instance, EntityContext ctx, ref CAttemptingInteraction interact, CItemHolder player_holder, bool should_act, bool __result)
	{
		if (!QolGate.Tables || !should_act || !__result || !TablesSettings.SameAxisOn)
		{
			return;
		}
		try
		{
			Apply(__instance.World, __instance.EntityManager, ctx, player_holder.HeldItem, interact.Location);
		}
		catch (Exception ex)
		{
			TablesModule.Warn("drop facing failed, vanilla rotation kept: " + ex.Message);
		}
	}

	private static void Apply(World world, EntityManager em, EntityContext ctx, Entity table, Vector3 location)
	{
		if (table == default(Entity) || !TablesGame.KeepsAxisOnDrop(em, table) || em.HasComponent<CApplianceBlueprint>(table) || !em.HasComponent<CAppliance>(table))
		{
			return;
		}
		TileManager tiles = world.GetExistingSystem<TileManager>();
		if (tiles == null)
		{
			return;
		}
		Vector3 tile = location.Rounded();
		TableFacing facing = TablesAxisRules.ChooseDropFacing(NeighbourFacings(em, tiles, table, tile), TablesFacingMemory.Remembered(table), out DropFacingSource source);
		ctx.Set(table, new CPosition(tile, TablesGame.RotationOf(facing)));
		TablesFacingMemory.Remember(table, facing);
		Last = (table, facing, source);
		Overrides++;
	}

	/// <summary>Per <see cref="TablesAxisRules.PreferredOrder"/>: the facing of the touching table that could join the dropped one, or null.</summary>
	internal static List<TableFacing?> NeighbourFacings(EntityManager em, TileManager tiles, Entity table, Vector3 tile)
	{
		List<TableFacing?> list = new List<TableFacing?>(4);
		int room = tiles.GetRoom(tile);
		int id = em.GetComponentData<CAppliance>(table).ID;
		bool waiting = em.GetComponentData<CApplianceTable>(table).IsWaitingTable;
		foreach (TableFacing dir in TablesAxisRules.PreferredOrder)
		{
			(int dx, int dz) = TablesAxisRules.Offset(dir);
			Vector3 n = tile + new Vector3(dx, 0f, dz);
			TableFacing? found = null;
			if (tiles.GetRoom(n) == room)
			{
				Entity other = tiles.GetOccupant(n);
				if (other != default(Entity) && other != table && TablesGame.IsJoinableTable(em, other) && em.HasComponent<CAppliance>(other) && em.GetComponentData<CAppliance>(other).ID == id && em.GetComponentData<CApplianceTable>(other).IsWaitingTable == waiting && em.HasComponent<CPosition>(other) && !em.HasComponent<CHeldBy>(other))
				{
					found = TablesGame.FacingOf(em.GetComponentData<CPosition>(other).Rotation);
				}
			}
			list.Add(found);
		}
		return list;
	}
}
