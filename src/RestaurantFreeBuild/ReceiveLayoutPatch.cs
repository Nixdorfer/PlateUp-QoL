using System;
using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using UnityEngine;

namespace RestaurantFreeBuild;

[HarmonyPatch(typeof(LayoutView), "UpdateData", new Type[] { typeof(LayoutView.InitialViewData) })]
public static class ReceiveLayoutPatch
{
	private static readonly Dictionary<LayoutView, GameObject> Geometry = new Dictionary<LayoutView, GameObject>();

	public static bool Prefix(LayoutView __instance, LayoutView.InitialViewData __0)
	{
		if (!__instance.IsInitialised || __instance.Builder == null)
		{
			return true;
		}
		LayoutBlueprint floorplan = __0.Floorplan;
		if (floorplan == null || LayoutNetwork.SamePlan(__instance.Builder.Blueprint, floorplan))
		{
			return false;
		}
		try
		{
			if (!LayoutViews.SamePositions(__instance.Builder.Blueprint, floorplan))
			{
				throw new InvalidOperationException("Received layout does not match the current restaurant");
			}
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

	public static void Forget(LayoutView view)
	{
		Geometry.Remove(view);
	}
}
