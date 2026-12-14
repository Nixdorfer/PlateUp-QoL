using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;

namespace PlateUpQoL.Builder;

[HarmonyPatch(typeof(LayoutBuilder), "BuildWalls")]
public static class WallsPatch
{
	[global::PlateUpQoL.Core.QolGateExempt("Save-data compat: only builds walls for the wall features (19001) this module wrote; no-op on vanilla layouts.")]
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
