using System.Collections.Generic;
using HarmonyLib;
using Kitchen;
using UnityEngine;

namespace PlateUpQoL.Builder;

[HarmonyPatch(typeof(LayoutBuilder), "Build")]
public static class TrackGeometryPatch
{
	[global::PlateUpQoL.Core.QolGateExempt("Bookkeeping only: notes which children vanilla Build created (needed if the module is switched on later); no game-visible effect.")]
	public static void Prefix(LayoutBuilder __instance, out HashSet<int> __state)
	{
		__state = new HashSet<int>();
		foreach (Transform item in __instance.Parent)
		{
			__state.Add(item.gameObject.GetInstanceID());
		}
	}

	[global::PlateUpQoL.Core.QolGateExempt("Bookkeeping only: records the geometry vanilla Build created; no game-visible effect.")]
	public static void Postfix(LayoutBuilder __instance, HashSet<int> __state)
	{
		LayoutGeometry.Record(__instance, __state);
	}
}
