using System;
using System.Collections.Generic;
using HarmonyLib;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;

namespace PlateUpQoL.Builder;

[HarmonyPatch(typeof(LayoutBlueprint), "GetFeatures", new Type[]
{
	typeof(LayoutPosition),
	typeof(FeatureType)
})]
public static class FloorFeatureFilter
{
	[global::PlateUpQoL.Core.QolGateExempt("Save-data compat: only removes the floor-marker features this module wrote into a layout; no-op on vanilla layouts.")]
	public static void Postfix(ref List<Feature> __result)
	{
		__result.RemoveAll(Floors.Marker);
	}
}
