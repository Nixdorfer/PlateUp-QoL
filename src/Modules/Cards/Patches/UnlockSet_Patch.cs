using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using PlateUpQoL.Cards.Helpers;
using KitchenData;

namespace PlateUpQoL.Cards.Patches;

[HarmonyPatch]
internal class UnlockSet_Patch
{
	[HarmonyTargetMethods]
	private static IEnumerable<MethodBase> UnlockSet_TargetMethods()
	{
		IEnumerable<MethodBase> enumerable = (from method in (from type in AppDomain.CurrentDomain.GetAssemblies().SelectMany(AccessTools.GetTypesFromAssembly)
				where typeof(IUnlockSet).IsAssignableFrom(type) && !type.IsAbstract && type != typeof(IUnlockSet)
				select type).SelectMany((Type type) => type.GetMethods())
			where method.ReturnType == typeof(IEnumerable<Unlock>) && method.Name.StartsWith("GetCardSet")
			select method).Cast<MethodBase>();
		CardsModule.LogInfo($"Number of methods in UnlockSet_Patch: {enumerable.Count()}");
		foreach (MethodBase item in enumerable)
		{
			CardsModule.LogInfo(item.DeclaringType.FullName + "." + item.Name);
		}
		return enumerable;
	}

	[HarmonyPostfix]
	private static void UnlockSet_GetCardSet_Postfix(ref IEnumerable<Unlock> __result, UnlockRequest request)
	{
		if (!global::PlateUpQoL.Core.QolGate.Cards) return;
		RunGetCardSet(ref __result, request);
	}

	private static void RunGetCardSet(ref IEnumerable<Unlock> __result, UnlockRequest request)
	{
		if (CardsModule.BlacklistModeEnabled)
		{
			FilterWithBlacklist(ref __result);
		}
		FilterWithEnabledCardGroups(ref __result);
	}

	private static void FilterWithBlacklist(ref IEnumerable<Unlock> __result)
	{
		__result = __result.Where((Unlock unlock) => UnlockHelpers.GetEnabledState(unlock));
	}

	private static void FilterWithEnabledCardGroups(ref IEnumerable<Unlock> __result)
	{
		string text = CardsModule.PrefManager.Get<string>("CardGroupsEnabled");
		if (!(text == "VANILLA"))
		{
			if (!(text == "MODDED"))
			{
				_ = text == "ALL";
			}
			else
			{
				__result = __result.Intersect(UnlockHelpers.GetAllModdedUnlocksEnumerable());
			}
		}
		else
		{
			__result = __result.Intersect(UnlockHelpers.GetAllUnmoddedUnlocksEnumerable());
		}
	}
}
