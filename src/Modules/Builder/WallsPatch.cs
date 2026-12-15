using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;

namespace PlateUpQoL.Builder;

[HarmonyPatch(typeof(LayoutBuilder), "BuildWalls")]
public static class WallsPatch
{
	/// <summary>Walls of a layout were (re)built (every player; WP15: takeout shelves hide the wall behind them again). Count + event.</summary>
	public static int Builds { get; private set; }

	public static event System.Action<LayoutBuilder> WallsBuilt;

	[global::PlateUpQoL.Core.QolGateExempt("Save-data compat: only builds walls for the wall features (19001) this module wrote; no-op on vanilla layouts. The WallsBuilt notice only tells views to look again.")]
	public static void Postfix(LayoutBuilder __instance)
	{
		foreach (Feature feature in __instance.Blueprint.Features)
		{
			if (feature.Type == (FeatureType)19001)
			{
				__instance.BuildWallBetween(feature.Tile1, feature.Tile2);
			}
		}
		Builds++;
		try
		{
			WallsBuilt?.Invoke(__instance);
		}
		catch (System.Exception ex)
		{
			UnityEngine.Debug.LogWarning("[QoL/Builder] WallsBuilt listener failed: " + ex.Message);
		}
	}
}
