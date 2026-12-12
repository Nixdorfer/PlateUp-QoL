using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using UnityEngine;

namespace RestaurantFreeBuild;

[HarmonyPatch(typeof(LayoutBuilder), "Build")]
public static class TrackGeometryPatch
{
	public static void Prefix(LayoutBuilder __instance, out HashSet<int> __state)
	{
		__state = new HashSet<int>();
		foreach (Transform item in __instance.Parent)
		{
			__state.Add(item.gameObject.GetInstanceID());
		}
	}

	public static void Postfix(LayoutBuilder __instance, HashSet<int> __state)
	{
		LayoutGeometry.Record(__instance, __state);
	}
}
