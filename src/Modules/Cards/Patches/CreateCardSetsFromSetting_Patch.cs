using HarmonyLib;
using Kitchen;
using KitchenCardsManager.Helpers;

namespace KitchenCardsManager.Patches;

[HarmonyPatch]
internal static class CreateCardSetsFromSetting_Patch
{
	[HarmonyPatch(typeof(CreateCardSetsFromSetting), "OnUpdate")]
	[HarmonyPrefix]
	public static bool OnUpdate_Prefix(ref CardsManagerStartingCardController.StartingUnlockData __state)
	{
		CardsManagerStartingCardController.StartingUnlockData output = CardsManagerStartingCardController.Output;
		__state = null;
		if (output != null)
		{
			if (!Main.BlacklistModeEnabled)
			{
				Main.LogInfo("Skipping Starting Card Check due to Vanilla Mode");
				return true;
			}
			string name = output.RestaurantSetting.Name;
			if (output.StartingUnlock == null)
			{
				Main.LogInfo("No StartingUnlock for setting (" + name + ")");
				return true;
			}
			string name2 = output.StartingUnlock.Name;
			if (UnlockHelpers.GetEnabledState(output.StartingUnlock))
			{
				Main.LogInfo("StartingUnlock (" + name2 + ") is enabled. Skipping.");
				return true;
			}
			Main.LogInfo("Removed StartingUnlock (" + name2 + ")");
			output.RestaurantSetting.StartingUnlock = null;
			__state = output;
			return true;
		}
		return false;
	}

	[HarmonyPatch(typeof(CreateCardSetsFromSetting), "OnUpdate")]
	[HarmonyPostfix]
	public static void OnUpdate_Postfix(ref CardsManagerStartingCardController.StartingUnlockData __state)
	{
		if (__state != null)
		{
			__state.RestaurantSetting.StartingUnlock = __state.StartingUnlock;
			Main.LogInfo("Replace StartingUnlock with original value (" + __state.StartingUnlock.Name + ")");
		}
	}
}
