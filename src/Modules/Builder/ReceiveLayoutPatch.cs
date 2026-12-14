using System;
using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using UnityEngine;

namespace PlateUpQoL.Builder;

[HarmonyPatch(typeof(LayoutView), "UpdateData", new Type[] { typeof(LayoutView.InitialViewData) })]
public static class ReceiveLayoutPatch
{
	private static readonly Dictionary<LayoutView, GameObject> Geometry = new Dictionary<LayoutView, GameObject>();

	public static bool Prefix(LayoutView __instance, LayoutView.InitialViewData __0)
	{
		if (!__instance.IsInitialised || __instance.Builder == null)
		{
			// First build (loading a restaurant): make the navigation floor cover an enlarged lot
			// before the game bakes the navmesh.
			if (!__instance.IsInitialised && __0.Floorplan != null && LayoutGeometry.IsRestaurant(__instance))
			{
				try
				{
					LayoutGeometry.FitNavSurface(__instance, __0.Floorplan);
				}
				catch (Exception ex)
				{
					Debug.LogWarning("[FreeBuild] Navigation floor fit failed: " + ex.Message);
				}
			}
			return true;
		}
		// Module off: vanilla handles later layout updates. (The first-build navigation fit above stays on: it only matters
		// for a lot this module enlarged, which vanilla's navmesh would not cover.)
		if (!global::PlateUpQoL.Core.QolGate.Builder) return true;
		LayoutBlueprint floorplan = __0.Floorplan;
		if (floorplan == null || LayoutNetwork.SamePlan(__instance.Builder.Blueprint, floorplan))
		{
			return false;
		}
		try
		{
			// Shape changes (indoor/outdoor tiles, lot size, entrance) are allowed: the host validated them.
			Editing.Validate(floorplan);
			Geometry.TryGetValue(__instance, out var value);
			LayoutGeometry.Rebuild(new LayoutBlueprint(floorplan), __instance, ref value);
			Geometry[__instance] = value;
			__instance.UpdateNavmesh();
			RoomPartition.RefreshDecor(__instance);
			Debug.Log("[FreeBuild] Received layout applied; client geometry and navigation rebuilt");
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Network layout update failed: " + ex);
		}
		return false;
	}

	/// <summary>Runs after every other mod's patches: drops our geometry if another mod replaced the builder.</summary>
	[HarmonyPriority(HarmonyLib.Priority.Last)]
	[global::PlateUpQoL.Core.QolGateExempt("Bookkeeping only: drops this module's own geometry when another mod replaced the builder; never touches vanilla objects.")]
	public static void Postfix(LayoutView __instance)
	{
		try
		{
			LayoutGeometry.DropIfReplaced(__instance);
		}
		catch (Exception ex)
		{
			Debug.LogError("[FreeBuild] Foreign rebuild cleanup failed: " + ex);
		}
	}

	public static void Forget(LayoutView view)
	{
		Geometry.Remove(view);
	}
}
