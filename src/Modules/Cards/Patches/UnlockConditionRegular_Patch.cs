using HarmonyLib;
using KitchenData;

namespace PlateUpQoL.Cards.Patches;

[HarmonyPatch]
internal static class UnlockConditionRegular_Patch
{
	[HarmonyPatch(typeof(UnlockConditionRegular), "ShouldProvide")]
	[HarmonyPrefix]
	private static bool ShouldProvide_Prefix(ref int __state, ref int ___DayInterval)
	{
		if (!global::PlateUpQoL.Core.QolGate.Cards)
		{
			__state = -1;
			return true;
		}
		int num = CardsModule.PrefManager.Get<int>("CardDayInterval");
		__state = -1;
		if (num < 0)
		{
			return true;
		}
		if (num == 0)
		{
			return false;
		}
		__state = ___DayInterval;
		___DayInterval = num;
		return true;
	}

	[HarmonyPatch(typeof(UnlockConditionRegular), "ShouldProvide")]
	[HarmonyPostfix]
	private static void ShouldProvide_Postfix(ref int __state, ref int ___DayInterval)
	{
		if (!global::PlateUpQoL.Core.QolGate.Cards) return;
		if (__state != -1)
		{
			___DayInterval = __state;
		}
	}
}
