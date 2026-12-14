using HarmonyLib;
using Kitchen;
using PlateUpQoL.Cards.Helpers;

namespace PlateUpQoL.Cards.Patches;

[HarmonyPatch]
internal static class CreateCardSetsFromSetting_Patch
{
	[HarmonyPatch(typeof(CreateCardSetsFromSetting), "OnUpdate")]
	[HarmonyPrefix]
	public static bool OnUpdate_Prefix(ref CardsManagerStartingCardController.StartingUnlockData __state)
	{
		if (!global::PlateUpQoL.Core.QolGate.Cards)
		{
			__state = null;
			return true;
		}
		CardsManagerStartingCardController.StartingUnlockData output = CardsManagerStartingCardController.Output;
		__state = null;
		if (output != null)
		{
			if (!CardsModule.BlacklistModeEnabled)
			{
				CardsModule.LogInfo("Skipping Starting Card Check due to Vanilla Mode");
				return true;
			}
			string name = output.RestaurantSetting.Name;
			if (output.StartingUnlock == null)
			{
				CardsModule.LogInfo("No StartingUnlock for setting (" + name + ")");
				return true;
			}
			string name2 = output.StartingUnlock.Name;
			if (UnlockHelpers.GetEnabledState(output.StartingUnlock))
			{
				CardsModule.LogInfo("StartingUnlock (" + name2 + ") is enabled. Skipping.");
				return true;
			}
			CardsModule.LogInfo("Removed StartingUnlock (" + name2 + ")");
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
		if (!global::PlateUpQoL.Core.QolGate.Cards) return;
		if (__state != null)
		{
			__state.RestaurantSetting.StartingUnlock = __state.StartingUnlock;
			CardsModule.LogInfo("Replace StartingUnlock with original value (" + __state.StartingUnlock.Name + ")");
		}
	}
}
