using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;

namespace RestaurantFreeBuild;

[HarmonyPatch(typeof(LayoutBuilder), "BuildWalls")]
public static class WallsPatch
{
	public static void Postfix(LayoutBuilder __instance)
	{
		foreach (Feature feature in __instance.Blueprint.Features)
		{
			if (feature.Type == (FeatureType)19001)
			{
				__instance.BuildWallBetween(feature.Tile1, feature.Tile2);
			}
		}
	}
}
