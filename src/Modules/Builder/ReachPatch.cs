using HarmonyLib;
using Kitchen;
using Kitchen.Layouts;
using Kitchen.Layouts.Features;

namespace PlateUpQoL.Builder;

[HarmonyPatch(typeof(LayoutExtensions), "CanDirectReach")]
public static class ReachPatch
{
	[global::PlateUpQoL.Core.QolGateExempt("Save-data compat: only answers for the wall/opening feature types (19001/19002) this module wrote; no-op on vanilla layouts.")]
	public static bool Prefix(LayoutBlueprint __0, LayoutPosition __1, LayoutPosition __2, ref bool __result)
	{
		Feature feature = Editing.Find(__0, __1, __2);
		if (feature != null && (feature.Type == (FeatureType)19001 || feature.Type == (FeatureType)19002))
		{
			__result = feature.Type == (FeatureType)19002;
			return false;
		}
		return true;
	}
}
