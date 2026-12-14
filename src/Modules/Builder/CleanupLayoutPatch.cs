using HarmonyLib;
using Kitchen;

namespace PlateUpQoL.Builder;

[HarmonyPatch(typeof(LayoutView), "OnDestroy")]
public static class CleanupLayoutPatch
{
	[global::PlateUpQoL.Core.QolGateExempt("Bookkeeping only: forgets the cached geometry of a destroyed LayoutView; no game-visible effect.")]
	public static void Prefix(LayoutView __instance)
	{
		ReceiveLayoutPatch.Forget(__instance);
		LayoutGeometry.Forget(__instance.Builder);
	}
}
