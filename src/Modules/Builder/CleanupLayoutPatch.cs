using HarmonyLib;
using Kitchen;

namespace RestaurantFreeBuild;

[HarmonyPatch(typeof(LayoutView), "OnDestroy")]
public static class CleanupLayoutPatch
{
	public static void Prefix(LayoutView __instance)
	{
		ReceiveLayoutPatch.Forget(__instance);
		LayoutGeometry.Forget(__instance.Builder);
	}
}
