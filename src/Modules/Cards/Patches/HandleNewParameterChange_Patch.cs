using System;
using System.Reflection;
using HarmonyLib;
using Kitchen;
using KitchenData;

namespace PlateUpQoL.Cards.Patches;

[HarmonyPatch]
internal static class HandleNewParameterChange_Patch
{
	public static MethodBase TargetMethod()
	{
		return AccessTools.FirstMethod(AccessTools.FirstInner(typeof(HandleNewParameterChange), (Type t) => t.Name.Contains("c__DisplayClass_OnUpdate_LambdaJob0")), (MethodInfo method) => method.Name.Contains("OriginalLambdaBody"));
	}

	[HarmonyPrefix]
	private static void OriginalLambdaBody_Prefix(CNewParameterChange change)
	{
		if (!global::PlateUpQoL.Core.QolGate.Cards) return;
		CardsModule.LogInfo("HandleNewParameterChange Patch");
		if (GameData.Main.TryGet<UnlockCard>(change.ID, out var output) && output.Effects.Count > change.Index && output.Effects[change.Index] is ParameterEffect parameterEffect)
		{
			CardsModule.LogInfo("Handling Parameter Effect for " + output.Name + ":");
			if (parameterEffect.Parameters.MinimumGroupSize != 0)
			{
				CardsModule.LogInfo($"\tMinimum Group Size = {parameterEffect.Parameters.MinimumGroupSize}");
			}
			if (parameterEffect.Parameters.MaximumGroupSize != 0)
			{
				CardsModule.LogInfo($"\tMaximum Group Size = {parameterEffect.Parameters.MaximumGroupSize}");
			}
		}
	}
}
