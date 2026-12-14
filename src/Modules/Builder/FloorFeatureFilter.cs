using System;
using System.Collections.Generic;
using HarmonyLib;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;

namespace RestaurantFreeBuild;

[HarmonyPatch(typeof(LayoutBlueprint), "GetFeatures", new Type[]
{
	typeof(LayoutPosition),
	typeof(FeatureType)
})]
public static class FloorFeatureFilter
{
	public static void Postfix(ref List<Feature> __result)
	{
		__result.RemoveAll(Floors.Marker);
	}
}
