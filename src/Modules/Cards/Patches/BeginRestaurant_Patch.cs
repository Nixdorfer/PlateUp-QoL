using HarmonyLib;
using Kitchen;

namespace KitchenCardsManager.Patches;

[HarmonyPatch]
internal static class BeginRestaurant_Patch
{
	[HarmonyPatch(typeof(BeginRestaurant), "OnUpdate")]
	[HarmonyPostfix]
	private static void OnUpdate_Postfix()
	{
		BeginRestaurantPatchController.ApplyAutoAddCards();
	}
}
